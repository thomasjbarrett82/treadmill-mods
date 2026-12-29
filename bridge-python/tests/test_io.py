import asyncio
import json
import socket
import time
import tomllib
from pathlib import Path

import pytest

from gtrun_bridge.__main__ import drive
from gtrun_bridge.config import KeysConfig, PadConfig, parse
from gtrun_bridge.core import Sample, SpeedTracker
from gtrun_bridge.outputs import KeysOutput, PadOutput, SocketOutput
from gtrun_bridge.sources import READS, ReadOnlyTreadmill, SimSource, TreadmillSource


class FakeKeys:
    def __init__(self):
        self.down, self.presses = set(), 0

    def keyDown(self, key):
        self.down.add(key)
        self.presses += 1

    def keyUp(self, key):
        self.down.discard(key)


class FakePad:
    def __init__(self):
        self.y, self.buttons, self.sent = 0, set(), None

    def left_joystick_float(self, x_value_float, y_value_float):
        self.y = y_value_float

    def press_button(self, button):
        self.buttons.add(button)

    def release_button(self, button):
        self.buttons.discard(button)

    def reset(self):
        self.y, self.buttons = 0, set()

    def update(self):
        self.sent = (self.y, set(self.buttons))


class FakeGame:
    """GTA's keyboard rules as seen in the game: tap Shift toggles walk/jog, hold sprints,
    and every start from standing is a jog."""

    HOLD_S = 0.25
    MOVING_S = 0.25  # Shift does nothing until the character is moving

    def __init__(self):
        self.now, self.down, self.presses, self.jogging, self.since = 0.0, set(), 0, True, 0.0

    def sleep(self, seconds):
        self.now += seconds

    def keyDown(self, key):
        self.presses += 1
        if key not in self.down:
            if key == "w":
                self.w_since = self.now
            else:
                self.since = self.now
        self.down.add(key)

    def keyUp(self, key):
        if key == "shiftleft" and key in self.down and self.now - self.since < self.HOLD_S:
            if "w" in self.down and self.since - self.w_since >= self.MOVING_S:
                self.jogging = not self.jogging
        if key == "w":
            self.jogging = True
        self.down.discard(key)

    @property
    def pace(self):
        if "w" not in self.down:
            return "stopped"
        if "shiftleft" in self.down and self.now - self.since >= self.HOLD_S:
            return "sprint"
        return "jog" if self.jogging else "walk"


def play(mph_steps, seconds=10):
    """Drive the keys through belt speeds; return the game's pace at the end of each."""
    game = FakeGame()
    keys, tracker = KeysOutput(KeysConfig(), game, lambda: game.now, game.sleep), SpeedTracker(1, 2)
    paces = []
    for mph in mph_steps:
        seen = []
        for _ in range(int(seconds * 20)):
            game.now += 0.05
            # The treadmill reports km/h to two decimals.
            tracker.update(Sample(game.now, round(mph * 1.609344, 2), 2))
            keys.apply(tracker.speed(game.now))
            seen.append(game.pace)
        assert len(set(seen[-60:])) == 1, "pace flickers"
        paces.append(game.pace)
    return paces


def test_paces_match_the_users_definition():
    assert play([1, 2, 4.0, 4.1, 4.0, 7.9, 8.0, 7.9, 9, 4.0]) == [
        "walk", "walk", "walk", "jog", "walk", "jog", "sprint", "jog", "sprint", "walk"
    ]  # fmt: skip


def test_right_pace_after_stopping_from_any_pace():
    assert play([2, 0, 2, 0, 5, 0, 3, 9, 0, 6]) == [
        "walk", "stopped", "walk", "stopped", "jog", "stopped", "walk", "sprint", "stopped", "jog"
    ]  # fmt: skip


def test_every_walk_start_settles_into_a_walk():
    for warmup in (0, 2, 5, 9):  # from the first start, or after stopping from any pace
        game = FakeGame()
        keys = KeysOutput(KeysConfig(), game, lambda: game.now, game.sleep)
        for mph in [warmup] * 100 + [0] * 5:
            game.now += 0.05
            keys.apply(mph * 0.44704)
        assert game.down == set()
        started = game.now
        while game.pace != "walk":
            game.now += 0.05
            keys.apply(0.9)
            assert game.now - started < 0.6
        for _ in range(100):
            game.now += 0.05
            keys.apply(0.9)
            assert game.pace == "walk"


def test_held_keys_are_reasserted():
    api, now = FakeKeys(), [0.0]
    keys = KeysOutput(KeysConfig(), api, lambda: now[0])
    keys.apply(2.5)  # a jog, so no Shift tap
    keys.apply(2.5)
    assert api.down == {"w"} and api.presses == 1
    now[0] = 0.6
    keys.apply(2.5)
    assert api.presses == 2


def test_pad_holds_a_to_jog_and_taps_it_to_sprint():
    pad, now = FakePad(), [0.0]
    output = PadOutput(PadConfig(), pad, "A", lambda: now[0])

    def buttons(mph):
        seen = []
        for _ in range(20):
            now[0] += 0.05
            output.apply(mph * 0.44704)
            seen.append("A" in pad.sent[1])
        return set(seen)

    assert buttons(4.0) == {False}
    assert buttons(4.1) == {True}
    assert buttons(8.0) == {True, False} and pad.sent[0] == 1.0
    output.apply(0)
    assert pad.sent == (0, set())
    output.apply(5)
    output.close()
    assert pad.sent == (0, set())


def test_socket_sends_readings_and_a_final_stale_line():
    tracker, now = SpeedTracker(0, 2), [0.0]
    output = SocketOutput(0, tracker, lambda: now[0])
    with socket.create_connection(("127.0.0.1", output.port), 2) as game:
        lines = game.makefile()
        while output.apply(0) == "waiting for game":
            time.sleep(0.01)
        now[0] += 1
        output.apply(0)
        first = json.loads(lines.readline())
        assert first["stale"] and first["distance_m"] is None
        tracker.update(Sample(now[0], 3.6, 2, 54, 1.5))
        now[0] += 0.2
        output.apply(1.0)
        *_, moving = [json.loads(lines.readline()) for _ in range(1)]
        while moving["stale"]:
            moving = json.loads(lines.readline())
        assert (moving["speed_mps"], moving["distance_m"], moving["incline_pct"]) == (1.0, 54, 1.5)
        output.close()
        output.close()  # harmless twice
        last = json.loads(lines.readlines()[-1])
        assert last["stale"] and last["speed_mps"] == 0


def test_socket_survives_the_game_leaving():
    output = SocketOutput(0, SpeedTracker(0, 2), lambda: time.monotonic() * 100)
    game = socket.create_connection(("127.0.0.1", output.port), 2)
    while output.apply(0) == "waiting for game":
        time.sleep(0.01)
    game.close()
    deadline = time.monotonic() + 3
    while output.apply(0) == "game connected" and time.monotonic() < deadline:
        time.sleep(0.01)
    assert output.apply(0) == "waiting for game"
    with pytest.raises(RuntimeError, match="in use"):
        SocketOutput(output.port, SpeedTracker(0, 2))
    output.close()


class World:
    """Fake clock that runs a script of events while drive() sleeps."""

    status = "test"

    def __init__(self, tracker, feed_until, end):
        self.now, self.tracker, self.feed_until, self.end = 0.0, tracker, feed_until, end

    def sleep(self, dt):
        self.now += dt
        if self.now < self.feed_until:
            self.tracker.update(Sample(self.now, 5, 2))

    def panic(self):
        return self.now >= self.end


def test_lost_treadmill_releases_keys_within_two_seconds():
    tracker, api, released = SpeedTracker(1, 2), FakeKeys(), []
    world = World(tracker, feed_until=5, end=10)
    keys = KeysOutput(KeysConfig(), api, lambda: world.now)

    def sleep(dt):
        assert world.now < 0.2 or world.now > 5 or api.down
        if world.now > 5 and not api.down and not released:
            released.append(world.now)
        world.sleep(dt)

    assert drive(tracker, keys, world, world.panic, lambda: world.now, sleep) == "panic key"
    assert 6.8 < released[0] < 7.1


@pytest.mark.parametrize("error", [KeyboardInterrupt, OSError])
def test_input_is_released_on_any_exit(error):
    tracker, api = SpeedTracker(0, 2), FakeKeys()
    tracker.update(Sample(0, 12, 2))

    def boom(_):
        assert api.down
        raise error

    args = (tracker, KeysOutput(KeysConfig(), api), World(tracker, 0, 9), lambda: False, lambda: 0)
    if error is KeyboardInterrupt:
        assert drive(*args, boom) == "Ctrl+C"
    else:
        with pytest.raises(OSError):
            drive(*args, boom)
    assert api.down == set()


class FakeTreadmill:
    """Follows a script: a number is a speed, "error" fails, "hang" never answers."""

    made = []

    def __init__(self, script):
        self.script, self.closed = list(script), False
        self.made.append(self)

    async def connect(self):
        if self.script == ["refuse"]:
            raise OSError("no device")

    async def read(self):
        step = self.script.pop(0) if self.script else "hang"
        if step == "hang":
            await asyncio.sleep(999)
        if step == "error":
            raise OSError("read failed")
        return Sample(time.monotonic(), step, 2)

    async def disconnect(self):
        self.closed = True


def test_source_retries_reconnects_and_always_disconnects():
    FakeTreadmill.made = []
    scripts = iter([["refuse"], [1, "error", 2, "error", "error", 99], [3, "hang"]])
    got = []
    source = TreadmillSource(lambda: FakeTreadmill(next(scripts)), got.append, 0)
    source.start()
    deadline = time.monotonic() + 5
    while len(got) < 3 and time.monotonic() < deadline:
        time.sleep(0.01)
    source.stop()  # while a read hangs
    assert [s.kph for s in got] == [1, 2, 3]
    assert len(FakeTreadmill.made) == 3 and all(t.closed for t in FakeTreadmill.made)
    assert not source._thread.is_alive()


def test_real_client_is_opened_without_an_activation_code():
    treadmill = ReadOnlyTreadmill("AA:BB:CC:DD:EE:FF", 3)
    assert treadmill._client.activation_code is None
    public = {name for name in dir(treadmill) if not name.startswith("_")}
    assert public == {"connect", "read", "disconnect"}


def test_disconnect_falls_back_when_the_client_fails():
    class Inner:
        closed = False

        async def disconnect(self):
            self.closed = True

    class Client:
        _client = Inner()

        async def disconnect(self):
            raise OSError("stop_notify failed")

    treadmill = ReadOnlyTreadmill("AA:BB:CC:DD:EE:FF", 3)
    treadmill._client = Client()
    asyncio.run(treadmill.disconnect())
    assert Client._client.closed


def test_read_uses_target_speed():
    class Client:
        async def read_characteristics(self, reads):
            assert reads == READS
            return {"Kph": 3.21, "Mode": 2, "Distance": 54, "CurrentIncline": 1.0}

    treadmill = ReadOnlyTreadmill("AA:BB:CC:DD:EE:FF", 3)
    treadmill._client = Client()
    sample = asyncio.run(treadmill.read())
    assert (sample.kph, sample.mode, sample.distance_m) == (3.21, 2, 54)


def test_sim_covers_ramp_pause_and_lost_contact():
    assert SimSource.at(30) == (pytest.approx(14.5), 2)
    assert SimSource.at(61) == (0.0, 3)
    assert SimSource.at(66) == (3.6, 2)
    assert SimSource.at(71) is None


def test_sim_reports_distance(monkeypatch):
    monkeypatch.setattr(SimSource, "at", classmethod(lambda cls, t: (36.0, 2)))  # 10 m/s
    got = []
    source = SimSource(got.append)
    source.start()
    time.sleep(1.1)
    source.stop()
    assert 5 <= got[-1].distance_m <= 11


def test_example_config_is_valid():
    text = (Path(__file__).parent.parent / "config.example.toml").read_text(encoding="utf-8")
    assert parse(tomllib.loads(text)).pad == PadConfig()
