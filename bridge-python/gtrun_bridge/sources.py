"""Where speed readings come from: the real treadmill, or a simulation."""

from __future__ import annotations

import asyncio
import logging
import math
import threading
import time
from collections.abc import Callable
from dataclasses import replace

from .config import InclineConfig
from .core import Sample

LOG = logging.getLogger(__name__)
READS = ["Kph", "Distance", "CurrentIncline", "Mode"]
CONNECT_TIMEOUT_S = 45
RESET = "reset"
RECONNECT_DELAY_S = 5  # Windows needs a gap between BLE connections
MAX_FAILED_READS = 2


class ReadOnlyTreadmill:
    """The only code that touches the iFit client.

    The client can also set the speed and start the belt. This wrapper exposes
    reads only, and connects without the activation code that unlocks control.
    """

    def __init__(self, address: str, read_timeout_s: float) -> None:
        from ifit.client import IFitBleClient  # late import: --sim does not need Bluetooth

        self._client = IFitBleClient(address, response_timeout=read_timeout_s)

    async def connect(self) -> None:
        await asyncio.wait_for(self._client.connect(), CONNECT_TIMEOUT_S)

    async def read(self) -> Sample:
        values = await self._client.read_characteristics(READS)
        return Sample(
            t=time.monotonic(),
            kph=float(values["Kph"]),
            mode=int(values["Mode"]),
            distance_m=values.get("Distance"),
            incline_pct=values.get("CurrentIncline"),
        )

    async def disconnect(self) -> None:
        try:
            await asyncio.wait_for(self._client.disconnect(), 5)
        except Exception as exc:
            # ifit skips the real disconnect if stopping notifications fails.
            LOG.debug("clean disconnect failed: %s", exc)
            try:
                await asyncio.wait_for(self._client._client.disconnect(), 5)
            except Exception as exc2:
                LOG.warning("Disconnect failed: %s", exc2)


class InclineTreadmill(ReadOnlyTreadmill):
    """Adds the one thing the bridge may ever write: the incline, within fixed limits."""

    def __init__(self, address: str, read_timeout_s: float, config: InclineConfig) -> None:
        super().__init__(address, read_timeout_s)
        self._client.activation_code = config.activation_code
        self._limits = config

    async def set_incline(self, pct: float) -> float:
        low, high = self._limits.min_pct, self._limits.max_pct
        info = self._client.equipment_information
        device = info.values if info else {}
        low = max(low, device.get("MinIncline", low))
        high = min(high, device.get("MaxIncline", high))
        if not math.isfinite(pct) or low > high:
            raise ValueError(f"cannot set incline {pct}")
        pct = min(max(pct, low), high)
        await self._client.set_incline(pct)
        return pct


class TreadmillSource:
    """Polls the treadmill on its own thread, reconnecting until stopped.

    Incline requests are carried out between reads. They only ever raise the treadmill while the
    belt is moving, a little at a time, and are forgotten if they cannot be carried out soon.
    """

    INCLINE_GAP_S = 10.0
    RESET_GAP_S = 2.0
    REQUEST_LIFE_S = 10.0
    MAX_RAISE_PCT = 2.0

    def __init__(
        self,
        connect: Callable[[], ReadOnlyTreadmill],
        on_sample: Callable[[Sample], None],
        reconnect_delay_s: float = RECONNECT_DELAY_S,
        incline_reset_pct: float = 0.0,
    ) -> None:
        self._make = connect
        self._on_sample = on_sample
        self._delay = reconnect_delay_s
        self._loop: asyncio.AbstractEventLoop | None = None
        self._task: asyncio.Task | None = None
        self._ready = threading.Event()
        self._thread = threading.Thread(target=self._run, name="treadmill", daemon=True)
        self._reset_pct = incline_reset_pct
        # (pct, when asked), or RESET. Written by the output loop, taken by our thread.
        self._wanted: tuple[float, float] | str | None = None
        # The highest incline our writes may have left behind; None if we have nothing to put back.
        self._left_at: float | None = None
        self._written_at = float("-inf")
        self.status = "starting"

    def request_incline(self, pct: float) -> None:
        self._wanted = (pct, time.monotonic())

    def reset_incline(self) -> None:
        """Go back to the reset incline, if we ever changed it."""
        self._wanted = RESET

    def start(self) -> None:
        self._thread.start()

    def stop(self) -> None:
        """Ask for a clean disconnect and wait for it."""
        if self._ready.wait(2) and self._thread.is_alive():
            try:
                self._loop.call_soon_threadsafe(self._task.cancel)
            except RuntimeError:  # the loop has just closed
                pass
        self._thread.join(15)
        if self._thread.is_alive():
            LOG.warning("The treadmill did not disconnect cleanly; wait 30 s before reconnecting")
        if self._left_at is not None:
            LOG.warning("The incline may still be raised. Lower it on the treadmill's console.")

    def _run(self) -> None:
        try:
            asyncio.run(self._main())
        except asyncio.CancelledError:
            pass
        except Exception:
            self.status = "crashed"
            LOG.exception("Treadmill thread crashed")

    async def _main(self) -> None:
        self._loop = asyncio.get_running_loop()
        self._task = asyncio.current_task()
        self._ready.set()
        while True:
            treadmill = self._make()
            try:
                self.status = "connecting"
                await treadmill.connect()
                self.status = "connected"
                await self._poll(treadmill)
            except Exception as exc:
                LOG.warning("Treadmill: %s: %s", type(exc).__name__, exc)
            finally:
                if self._task.cancelling():
                    await self._reset_before_leaving(treadmill)
                await treadmill.disconnect()
            self.status = "reconnecting"
            await asyncio.sleep(self._delay)

    async def _poll(self, treadmill: ReadOnlyTreadmill) -> None:
        """Read back to back; the client's own delays set the rate (about 2.4 Hz)."""
        failures = 0
        while not self._task.cancelling():  # wait_for can swallow a cancel in Python 3.11
            try:
                sample = await treadmill.read()
            except Exception:
                failures += 1
                if failures >= MAX_FAILED_READS:
                    raise
                await asyncio.sleep(0.2)
                continue
            failures = 0
            self._on_sample(sample)
            await self._adjust_incline(treadmill, sample)
            await asyncio.sleep(0)

    async def _adjust_incline(self, treadmill: ReadOnlyTreadmill, sample: Sample) -> None:
        wanted = self._wanted
        if wanted is None or not isinstance(treadmill, InclineTreadmill):
            return
        now = time.monotonic()
        if wanted == RESET:
            if now - self._written_at >= self.RESET_GAP_S and await self._reset(treadmill, sample):
                self._done_with(wanted)
            return
        pct, asked_at = wanted
        if sample.belt_mps == 0 or sample.incline_pct is None or now - asked_at > self.REQUEST_LIFE_S:
            self._done_with(wanted)
            return
        if now - self._written_at < self.INCLINE_GAP_S:
            return
        await self._write(treadmill, min(pct, sample.incline_pct + self.MAX_RAISE_PCT))
        self._done_with(wanted)  # the game asks again if it is still needed

    def _done_with(self, wanted) -> None:
        if self._wanted is wanted:
            self._wanted = None

    async def _reset(self, treadmill: InclineTreadmill, sample: Sample | None = None) -> bool:
        """Put the incline back if we changed it. Never raises it. Returns True when settled."""
        if self._left_at is None:
            return True
        highest = max(self._left_at, (sample and sample.incline_pct) or 0)
        if highest > self._reset_pct and not await self._write(treadmill, self._reset_pct):
            return False
        self._left_at = None
        return True

    async def _write(self, treadmill: InclineTreadmill, pct: float) -> bool:
        self._written_at = time.monotonic()
        self._left_at = max(pct, self._left_at or 0)  # it may have moved even if the reply gets lost
        try:
            self._left_at = await treadmill.set_incline(pct)
            return True
        except Exception as exc:
            LOG.warning("Incline %s not confirmed: %s: %s", pct, type(exc).__name__, exc)
            return False

    async def _reset_before_leaving(self, treadmill: ReadOnlyTreadmill) -> None:
        if isinstance(treadmill, InclineTreadmill):
            try:
                await asyncio.wait_for(self._reset(treadmill), 4)
            except TimeoutError:
                pass  # stop() tells the user


class SimSource:
    """Pretend treadmill: ramps 0 to 9 mph and back, pauses, then loses contact, and repeats."""

    PEAK_KPH = 14.5
    RAMP_S, PAUSE_S, LOST_S = 30.0, 4.0, 5.0

    def __init__(self, on_sample: Callable[[Sample], None]) -> None:
        self._on_sample = on_sample
        self._stop = threading.Event()
        self._thread = threading.Thread(target=self._run, name="sim", daemon=True)
        self._incline = 0.0
        self.status = "simulated"

    def request_incline(self, pct: float) -> None:
        self._incline = pct

    def reset_incline(self) -> None:
        self._incline = 0.0

    def start(self) -> None:
        self._thread.start()

    def stop(self) -> None:
        self._stop.set()
        self._thread.join(2)

    @classmethod
    def at(cls, t: float) -> tuple[float, int] | None:
        """(kph, mode) at time t, or None while contact is lost."""
        t %= 2 * cls.RAMP_S + cls.PAUSE_S + 5 + cls.LOST_S
        if t < 2 * cls.RAMP_S:
            return cls.PEAK_KPH * (1 - abs(t - cls.RAMP_S) / cls.RAMP_S), 2
        t -= 2 * cls.RAMP_S
        if t < cls.PAUSE_S:
            return 0.0, 3
        return (3.6, 2) if t < cls.PAUSE_S + 5 else None  # walk, then vanish mid-walk

    def _run(self) -> None:
        start = last = time.monotonic()
        metres = 0.0
        while not self._stop.wait(0.42):
            now = time.monotonic()
            state = self.at(now - start)
            self.status = "simulated" if state else "simulated: contact lost"
            if state:
                sample = Sample(now, *state)
                metres += sample.belt_mps * (now - last)
                self._on_sample(replace(sample, distance_m=int(metres), incline_pct=self._incline))
            last = now
