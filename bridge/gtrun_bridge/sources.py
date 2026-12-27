"""Where speed readings come from: the real treadmill, or a simulation."""

from __future__ import annotations

import asyncio
import logging
import threading
import time
from collections.abc import Callable
from dataclasses import replace

from .core import Sample

LOG = logging.getLogger(__name__)
READS = ["Kph", "Distance", "CurrentIncline", "Mode"]
CONNECT_TIMEOUT_S = 45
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


class TreadmillSource:
    """Polls the treadmill on its own thread, reconnecting until stopped."""

    def __init__(
        self,
        connect: Callable[[], ReadOnlyTreadmill],
        on_sample: Callable[[Sample], None],
        reconnect_delay_s: float = RECONNECT_DELAY_S,
    ) -> None:
        self._make = connect
        self._on_sample = on_sample
        self._delay = reconnect_delay_s
        self._loop: asyncio.AbstractEventLoop | None = None
        self._task: asyncio.Task | None = None
        self._ready = threading.Event()
        self._thread = threading.Thread(target=self._run, name="treadmill", daemon=True)
        self.status = "starting"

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
                await treadmill.disconnect()
            self.status = "reconnecting"
            await asyncio.sleep(self._delay)

    async def _poll(self, treadmill: ReadOnlyTreadmill) -> None:
        """Read back to back; the client's own delays set the rate (about 2.4 Hz)."""
        failures = 0
        while True:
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
            await asyncio.sleep(0)


class SimSource:
    """Pretend treadmill: ramps 0 to 9 mph and back, pauses, then loses contact, and repeats."""

    PEAK_KPH = 14.5
    RAMP_S, PAUSE_S, LOST_S = 30.0, 4.0, 5.0

    def __init__(self, on_sample: Callable[[Sample], None]) -> None:
        self._on_sample = on_sample
        self._stop = threading.Event()
        self._thread = threading.Thread(target=self._run, name="sim", daemon=True)
        self.status = "simulated"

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
                self._on_sample(replace(sample, distance_m=int(metres), incline_pct=0.0))
            last = now
