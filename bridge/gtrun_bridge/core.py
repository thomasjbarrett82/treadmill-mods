"""Pure logic: treadmill readings in, game input out. No I/O and no clock of its own."""

from __future__ import annotations

import math
import threading
from dataclasses import dataclass

RUNNING_MODES = frozenset({2, 10})  # active, warmup
MPS_PER_MPH = 0.44704
# Under 0.1 mph (0.045 m/s), the console's step, so 4.1 mph can jog while 4.0 walks.
HYSTERESIS_MPS = 0.01


@dataclass(frozen=True)
class Sample:
    t: float  # time.monotonic()
    kph: float  # target speed: CurrentKph always reads 0 on our treadmill
    mode: int
    distance_m: int | None = None
    incline_pct: float | None = None

    @property
    def belt_mps(self) -> float:
        return max(self.kph, 0.0) / 3.6 if self.mode in RUNNING_MODES else 0.0


class SpeedTracker:
    """Smooths the speed, and reports 0 when the belt stops or readings dry up.

    update() is called from the treadmill thread, speed() from the output loop.
    speed() decides staleness itself, so it works even if the treadmill thread hangs.
    """

    def __init__(self, ema_s: float, stale_s: float) -> None:
        self._ema_s = ema_s
        self._stale_s = stale_s
        self._lock = threading.Lock()
        self._sample: Sample | None = None
        self._speed = 0.0
        self._last_tick: float | None = None

    def update(self, sample: Sample) -> None:
        with self._lock:
            self._sample = sample

    @property
    def sample(self) -> Sample | None:
        with self._lock:
            return self._sample

    def is_stale(self, now: float) -> bool:
        sample = self.sample
        return sample is None or now - sample.t > self._stale_s

    def speed(self, now: float) -> float:
        sample = self.sample
        dt = 0.0 if self._last_tick is None else max(now - self._last_tick, 0.0)
        self._last_tick = now
        if sample is None or now - sample.t > self._stale_s or sample.belt_mps == 0:
            self._speed = 0.0
        else:
            alpha = 1 - math.exp(-dt / self._ema_s) if self._ema_s > 0 else 1.0
            self._speed += alpha * (sample.belt_mps - self._speed)
        return self._speed


def stick_for(speed: float, table: list[list[float]]) -> float:
    """Interpolate the stick push. Any movement gets at least the first entry's push."""
    if speed <= 0:
        return 0.0
    if speed <= table[0][0]:
        return table[0][1]
    for (x0, y0), (x1, y1) in zip(table, table[1:]):
        if speed <= x1:
            return y0 + (y1 - y0) * (speed - x0) / (x1 - x0)
    return table[-1][1]


class PaceLatch:
    """On from a given mph, off just below it, so the pace does not flicker."""

    def __init__(self, mph: float) -> None:
        # Half a console step early, because the smoothed speed only approaches its target.
        self._threshold = (mph - 0.05) * MPS_PER_MPH
        self.on = False

    def update(self, speed: float) -> bool:
        limit = self._threshold - HYSTERESIS_MPS if self.on else self._threshold
        self.on = speed > 0 and speed >= limit
        return self.on
