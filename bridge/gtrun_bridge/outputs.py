"""Ways to move the avatar. apply(0) must always leave nothing held."""

from __future__ import annotations

import json
import logging
import socket
import time

from .config import KeysConfig, PadConfig
from .core import PaceLatch, SpeedTracker, stick_for

TAP_S = 0.1


def tap_down(now: float) -> bool:
    """Whether a repeatedly tapped button is down right now (5 taps a second)."""
    return int(now / TAP_S) % 2 == 0


def pace_name(speed: float, jog: bool, sprint: bool) -> str:
    return "sprint" if sprint else "jog" if jog else "walk" if speed > 0 else "stopped"


EVENTS = logging.getLogger("gtrun_bridge.events")  # written to a file by --log

DRIVER_HELP = (
    "The virtual controller could not start: {error}\n"
    "It needs the ViGEmBus driver; see 'Without the mod' in the README.\n"
    "Without it, use --mode keys."
)


class DryRunOutput:
    """Sends nothing to the game."""

    def apply(self, speed: float) -> str:
        return "no input sent"

    def close(self) -> None:
        pass


class SocketOutput:
    """Sends readings to the game mod as JSON lines on 127.0.0.1. Never reads anything back."""

    SEND_S = 0.1

    def __init__(self, port: int, tracker: SpeedTracker, clock=time.monotonic) -> None:
        self._tracker = tracker
        self._clock = clock
        self._next_send = 0.0
        self._clients: list[socket.socket] = []
        self._server = socket.socket()
        # Windows would otherwise let two bridges share the port.
        self._server.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
        try:
            self._server.bind(("127.0.0.1", port))
        except OSError as exc:
            self._server.close()
            raise RuntimeError(f"port {port} is in use; is another bridge running? ({exc})") from exc
        self._server.listen()
        self._server.setblocking(False)

    @property
    def port(self) -> int:
        return self._server.getsockname()[1]

    def apply(self, speed: float) -> str:
        try:
            client, _ = self._server.accept()
            client.setblocking(False)
            client.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            self._clients.append(client)
        except BlockingIOError:
            pass
        now = self._clock()
        if now >= self._next_send:
            self._next_send = now + self.SEND_S
            self._send(speed, self._tracker.is_stale(now))
        return "game connected" if self._clients else "waiting for game"

    def _send(self, speed: float, stale: bool) -> None:
        sample = self._tracker.sample
        message = {
            "t": int(time.time() * 1000),
            "speed_mps": round(speed, 3),
            "distance_m": sample.distance_m if sample else None,
            "incline_pct": sample.incline_pct if sample else None,
            "source": "ifit",
            "belt_moving": speed > 0,
            "stale": stale,
        }
        data = (json.dumps(message, separators=(",", ":")) + "\n").encode()
        for client in self._clients[:]:
            try:
                if client.send(data) == len(data):
                    continue
            except OSError:  # gone, or not reading
                pass
            client.close()
            self._clients.remove(client)

    def close(self) -> None:
        if self._server.fileno() == -1:
            return
        self._send(0.0, stale=True)
        for client in self._clients:
            client.close()
        self._clients.clear()
        self._server.close()


class PadOutput:
    """On a controller, GTA jogs while A is held and sprints while it is tapped."""

    def __init__(self, config: PadConfig, gamepad=None, sprint_button=None, clock=time.monotonic) -> None:
        if gamepad is None:
            try:
                import vgamepad  # connects to the driver on import

                gamepad = vgamepad.VX360Gamepad()
                sprint_button = vgamepad.XUSB_BUTTON.XUSB_GAMEPAD_A
            except Exception as exc:
                raise RuntimeError(DRIVER_HELP.format(error=exc)) from exc
        self._pad = gamepad
        self._button = sprint_button
        self._table = config.stick
        self._clock = clock
        self._jog = PaceLatch(config.jog_mph)
        self._sprint = PaceLatch(config.sprint_mph)

    def apply(self, speed: float) -> str:
        push = stick_for(speed, self._table)
        jog, sprint = self._jog.update(speed), self._sprint.update(speed)
        self._pad.left_joystick_float(x_value_float=0.0, y_value_float=push)
        if jog and (not sprint or tap_down(self._clock())):
            self._pad.press_button(self._button)
        else:
            self._pad.release_button(self._button)
        self._pad.update()
        return f"{pace_name(speed, jog, sprint)}, stick {push:.0%}"

    def close(self) -> None:
        self._pad.reset()
        self._pad.update()


class KeysOutput:
    """On the keyboard, a tap of Shift toggles walk/jog and holding it sprints.

    Every start from standing is a jog, whatever the pace was before the stop. From
    there we count our own taps. The game can ignore a tap sent together with W, which
    leaves walk and jog swapped, so we wait until the character is moving. That shows
    a moment of jogging before each walk. If the two ever disagree, stopping resets both.
    """

    REPEAT_S = 0.5  # some games drop a long hold
    START_S = 0.3  # from W down to the first Shift press
    GAP_S = 0.2  # between Shift presses, so the game sees them as separate

    def __init__(
        self, config: KeysConfig, api=None, clock=time.monotonic, sleep=time.sleep
    ) -> None:
        if api is None:
            import pydirectinput as api

            api.PAUSE = 0  # it otherwise sleeps 0.1 s per key
            api.FAILSAFE = False  # it otherwise raises when the mouse is in a screen corner
        self._api = api
        self._clock = clock
        self._sleep = sleep
        self._forward, self._shift = config.forward, config.sprint
        self._jog = PaceLatch(config.jog_mph)
        self._sprint = PaceLatch(config.sprint_mph)
        self._held: dict[str, float] = {}  # key -> when it was last pressed
        self._jogging = True  # which side of the toggle we think the game is on
        self._shift_free_at = 0.0

    def _hold(self, key: str, now: float) -> None:
        if now - self._held.get(key, float("-inf")) >= self.REPEAT_S:
            EVENTS.debug("%s %s", key, "repeat" if key in self._held else "DOWN")
            self._held[key] = now  # recorded first, so it gets released whatever happens
            self._api.keyDown(key)

    def _release(self, key: str, now: float) -> None:
        if key in self._held:
            EVENTS.debug("%s UP", key)
            self._api.keyUp(key)
            del self._held[key]
            if key == self._shift:
                self._shift_free_at = now + self.GAP_S

    def _tap_shift(self) -> None:
        """Blocks for the length of the tap: the output loop's ticks are too coarse to time it."""
        self._hold(self._shift, self._clock())
        self._sleep(TAP_S)
        self._release(self._shift, self._clock())

    def apply(self, speed: float) -> str:
        now = self._clock()
        jog, sprint = self._jog.update(speed), self._sprint.update(speed)
        if speed <= 0:
            self._release(self._shift, now)
            self._release(self._forward, now)
            return "stopped"

        if self._forward not in self._held:
            self._jogging = True
            self._shift_free_at = now + self.START_S
        self._hold(self._forward, now)

        if sprint:
            if now >= self._shift_free_at:
                self._hold(self._shift, now)
        elif self._shift in self._held:  # the sprint is over
            self._release(self._shift, now)
        elif jog != self._jogging and now >= self._shift_free_at:
            EVENTS.debug("tap to %s at %.2f m/s", "jog" if jog else "walk", speed)
            self._tap_shift()
            self._jogging = jog
        return pace_name(speed, jog, sprint)

    def close(self) -> None:
        # Release both, even if we think they are up.
        for key in (self._shift, self._forward):
            self._api.keyUp(key)
        self._held.clear()
