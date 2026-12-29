"""The incline is the only thing the bridge can move, so these tests try to make it misbehave."""

import asyncio
import json
import logging
import socket
import time

import pytest

import gtrun_bridge.__main__ as main_module
from gtrun_bridge.__main__ import HidingFormatter
from gtrun_bridge.config import InclineConfig, parse
from gtrun_bridge.core import Sample, SpeedTracker
from gtrun_bridge.outputs import SocketOutput
from gtrun_bridge.sources import InclineTreadmill, ReadOnlyTreadmill, TreadmillSource

CODE = "00112233"
LIMITS = InclineConfig(enabled=True, activation_code=CODE, max_pct=6)


class FakeClient:
    """Stands in for ifit's client and records every write."""

    def __init__(self, mode=2, fail=False):
        self.mode, self.fail, self.writes, self.closed = mode, fail, [], False
        self.incline = 0
        self.equipment_information = type("Info", (), {"values": {"MinIncline": 0, "MaxIncline": 12}})()

    async def connect(self):
        pass

    async def disconnect(self):
        self.closed = True

    async def read_characteristics(self, reads):
        await asyncio.sleep(0.005)
        return {"Kph": 3.2, "Mode": self.mode, "Distance": 1, "CurrentIncline": self.incline}

    async def set_incline(self, pct):
        assert not self.closed
        self.writes.append(pct)
        if self.fail:
            raise TimeoutError
        self.incline = pct

    def __getattr__(self, name):
        raise AssertionError(f"the bridge touched client.{name}")


def treadmill(client, cls=InclineTreadmill):
    made = cls("AA:BB:CC:DD:EE:FF", 3, LIMITS) if cls is InclineTreadmill else cls("AA:BB", 3)
    made._client = client
    return made


def running(client, cls=InclineTreadmill, gap=0.0, reset_pct=0.0):
    source = TreadmillSource(lambda: treadmill(client, cls), lambda s: None, 0, reset_pct)
    source.INCLINE_GAP_S = source.RESET_GAP_S = gap
    source.start()
    return source


def wait_for(condition, seconds=3):
    deadline = time.monotonic() + seconds
    while not condition() and time.monotonic() < deadline:
        time.sleep(0.005)
    return condition()


def test_off_by_default_and_needs_a_code():
    assert parse({}).incline.enabled is False
    for bad in (
        {"enabled": True},
        {"enabled": True, "activation_code": "xyz"},
        {"enabled": "no"},
        {"max_pct": 40},
        {"min_pct": -3},
        {"reset_pct": 11},
    ):
        with pytest.raises(ValueError):
            parse({"incline": bad})
    assert CODE not in repr(LIMITS)


@pytest.mark.parametrize(("asked", "sent"), [(3, 3), (99, 6), (-5, 0)])
def test_writes_are_clamped(asked, sent):
    client = FakeClient()
    assert asyncio.run(treadmill(client).set_incline(asked)) == sent
    assert client.writes == [sent]


def test_device_limits_and_nonsense():
    client = FakeClient()
    client.equipment_information.values["MaxIncline"] = 4
    asyncio.run(treadmill(client).set_incline(6))
    assert client.writes == [4]
    for bad in (float("nan"), float("inf")):
        with pytest.raises(ValueError):
            asyncio.run(treadmill(client).set_incline(bad))
    assert client.writes == [4]


def test_only_the_incline_characteristic_reaches_the_real_client():
    made = InclineTreadmill("AA:BB:CC:DD:EE:FF", 3, LIMITS)
    seen = []

    async def record(values):
        seen.append(values)

    made._client.write_characteristics = record
    asyncio.run(made.set_incline(2.5))
    assert seen == [{"Incline": 2.5}]
    assert made._client.activation_code == CODE
    public = {name for name in dir(made) if not name.startswith("_")}
    assert public == {"connect", "read", "disconnect", "set_incline"}


def test_stopping_puts_the_incline_back_before_disconnecting():
    client = FakeClient()
    source = running(client)
    source.request_incline(1.5)
    assert wait_for(lambda: client.writes == [1.5])
    source.stop()
    assert client.writes == [1.5, 0.0] and client.closed


def test_stopping_leaves_the_incline_alone_if_we_never_changed_it():
    client = FakeClient()
    source = running(client)
    time.sleep(0.05)
    source.reset_incline()
    time.sleep(0.05)
    source.stop()
    assert client.writes == []


def test_never_raises_while_the_belt_is_stopped():
    client = FakeClient(mode=3)
    source = running(client)
    source.request_incline(4)
    time.sleep(0.1)
    source.stop()
    assert client.writes == []


def test_read_only_treadmill_ignores_requests():
    client = FakeClient()
    source = running(client, ReadOnlyTreadmill)
    source.request_incline(4)
    time.sleep(0.1)
    source.stop()
    assert client.writes == []


def test_writes_are_spaced_out_even_when_they_fail():
    client = FakeClient(fail=True)
    source = running(client, gap=0.2)
    for _ in range(25):
        source.request_incline(4)
        time.sleep(0.02)
    assert 2 <= len(client.writes) <= 4
    source.stop()
    assert client.writes[-1] == 0.0  # it may have moved, so put it back


def test_raises_a_little_at_a_time_but_lowers_at_once():
    client = FakeClient()
    source = running(client)
    for expected in ([2], [2, 4], [2, 4, 5]):
        source.request_incline(5)
        assert wait_for(lambda expected=expected: client.writes == expected)
    source.request_incline(1)
    assert wait_for(lambda: client.writes[-1] == 1)
    source.stop()


def test_a_request_is_forgotten_when_it_cannot_be_carried_out():
    client = FakeClient(mode=3)
    source = running(client)
    source.request_incline(2)
    assert wait_for(lambda: source._wanted is None)
    client.mode = 2  # the belt starts again
    time.sleep(0.1)
    assert client.writes == []
    source.REQUEST_LIFE_S = 0.1
    source._wanted = (2.0, time.monotonic() - 1)  # held up by a lost connection
    time.sleep(0.1)
    source.stop()
    assert client.writes == []


def test_reset_works_with_the_belt_stopped_and_goes_to_reset_pct():
    client = FakeClient()
    source = running(client, reset_pct=1.0)
    source.request_incline(2)
    assert wait_for(lambda: client.writes == [2])
    client.mode = 3
    source.reset_incline()
    assert wait_for(lambda: client.writes == [2, 1.0])
    source.stop()
    assert client.writes == [2, 1.0]


def test_a_reset_never_raises():
    client = FakeClient()
    source = running(client, reset_pct=3.0)
    source.request_incline(1)
    assert wait_for(lambda: client.writes == [1])
    source.reset_incline()
    time.sleep(0.05)
    source.stop()
    assert client.writes == [1]


def test_warns_when_quitting_while_out_of_contact(caplog):
    client = FakeClient()
    source = running(client)
    source.request_incline(2)
    assert wait_for(lambda: client.writes == [2])
    client.fail = True
    source.stop()
    assert "may still be raised" in caplog.text


def test_a_rejected_activation_code_is_never_shown():
    record = logging.LogRecord("ifit", logging.ERROR, "", 0, "ENABLE, payload: '%s'", ("AaBb01",), None)
    formatter = HidingFormatter("%(message)s")
    formatter.secret = "aabb01"
    assert formatter.format(record) == "ENABLE, payload: '<hidden>'"


def test_main_hides_the_code(tmp_path, monkeypatch, capsys):
    """The real ifit client, with a treadmill that answers nonsense."""
    from ifit.client._client import LOGGER

    async def connect(self):
        LOGGER.error("Failed to parse response for command ENABLE, payload: '%s'", CODE)
        raise ValueError(f"rejected {CODE}")

    path = tmp_path / "c.toml"
    path.write_text(
        f'address = "AA:BB:CC:DD:EE:FF"\nport = 0\n[incline]\nenabled = true\nactivation_code = "{CODE}"\n'
        .replace("port = 0", f"port = {free_port()}")
    )
    monkeypatch.setattr(ReadOnlyTreadmill, "connect", connect)
    start = time.monotonic()
    monkeypatch.setattr(main_module, "panic_pressed", lambda code: time.monotonic() - start > 0.6)
    monkeypatch.setattr("sys.argv", ["gtrun_bridge", "--config", str(path)])
    monkeypatch.setattr(logging.getLogger(), "handlers", [])
    main_module.main()
    shown = "".join(capsys.readouterr())
    assert "<hidden>" in shown and CODE not in shown


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


class FakeSource:
    def __init__(self):
        self.calls = []

    def request_incline(self, pct):
        self.calls.append(pct)

    def reset_incline(self):
        self.calls.append("reset")


def serve(source):
    now = [0.0]
    output = SocketOutput(0, SpeedTracker(0, 2), lambda: now[0], source, LIMITS)
    game = socket.create_connection(("127.0.0.1", output.port), 2)
    assert wait_for(lambda: output.apply(0) == "game connected")
    return output, game, now


def pump(output, seconds=0.1):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        output.apply(0)
        time.sleep(0.005)


def test_only_incline_commands_are_accepted():
    bad = [
        b"garbage", b"[]", b"3", b"null", b'{"cmd":"set_speed","pct":3}', b'{"cmd":"set_incline"}',
        b'{"cmd":"set_incline","pct":"3"}', b'{"cmd":"set_incline","pct":true}',
        b'{"cmd":"set_incline","pct":NaN}', b'{"cmd":"set_incline","pct":Infinity}',
        b'{"cmd":"set_incline","pct":1' + b"0" * 400 + b"}", b"\xff\xfe", b"[" * 3000,
        b'{"cmd":"set_incline","Kph":5}', b'{"cmd":"Mode","pct":2}',
        b"POST / HTTP/1.1\r\nHost: 127.0.0.1\r\n\r",
    ]  # fmt: skip
    for line in bad:
        source = FakeSource()
        output, game, _ = serve(source)
        game.sendall(line + b'\n{"cmd":"set_incline","pct":6}\n')
        pump(output, 0.03)
        assert source.calls == [] and output._clients == [], line
        output.close()
        game.close()

    source = FakeSource()
    output, game, _ = serve(source)
    game.sendall(b'{"cmd":"set_incl')
    pump(output, 0.03)
    game.sendall(b'ine","pct":2.5}\n{"cmd":"set_incline","pct":50}\n{"cmd":"set_incline","pct":null}\n')
    pump(output)
    assert source.calls == [2.5, 6, "reset"]
    output.close()
    game.close()


def test_resets_ten_seconds_after_the_game_disappears():
    source = FakeSource()
    output, game, now = serve(source)
    game.sendall(b'{"cmd":"set_incline","pct":3}\n')
    pump(output)
    game.close()
    pump(output)
    other = socket.create_connection(("127.0.0.1", output.port), 2)  # reloaded, or another program
    now[0] = 9
    pump(output)
    assert source.calls == [3]
    now[0] = 11
    pump(output)
    now[0] = 30
    pump(output)
    assert source.calls == [3, "reset"]
    output.close()
    other.close()


def test_without_incline_control_nothing_is_read_and_the_game_is_told():
    output = SocketOutput(0, SpeedTracker(0, 2))
    game = socket.create_connection(("127.0.0.1", output.port), 2)
    assert wait_for(lambda: output.apply(0) == "game connected")
    game.sendall(b'{"cmd":"set_incline","pct":3}\n')
    pump(output, 0.2)
    assert json.loads(game.makefile().readline())["can_incline"] is False
    assert output._received == {}
    output.close()
    game.close()
