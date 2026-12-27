"""Run with: python -m gtrun_bridge [--mode socket|pad|keys] [--sim] [--dry-run]"""

from __future__ import annotations

import argparse
import ctypes
import logging
import re
import sys
import time
from collections.abc import Callable
from datetime import datetime
from pathlib import Path

from .config import PANIC_KEYS, Config, load
from .core import MPS_PER_MPH, Sample, SpeedTracker
from .outputs import EVENTS, DryRunOutput, KeysOutput, PadOutput, SocketOutput
from .sources import InclineTreadmill, ReadOnlyTreadmill, SimSource, TreadmillSource

TICK_S = 0.05
PRINT_S = 0.5
LOCAL_CONFIG = Path(__file__).parent.parent / "config.local.toml"


def panic_pressed(key_code: int) -> bool:
    # High bit: down now. Low bit: pressed since the last call, so a quick tap still counts.
    return bool(ctypes.windll.user32.GetAsyncKeyState(key_code) & 0x8001)


def drive(
    tracker: SpeedTracker,
    output,
    source,
    panic: Callable[[], bool],
    clock: Callable[[], float] = time.monotonic,
    sleep: Callable[[float], None] = time.sleep,
) -> str:
    """The output loop. Always releases the input before returning or raising."""
    next_print = 0.0
    try:
        while True:
            if panic():
                return "panic key"
            now = clock()
            speed = tracker.speed(now)
            action = output.apply(speed)
            if now >= next_print:
                next_print = now + PRINT_S
                sample = tracker.sample
                age = f"{now - sample.t:4.1f}s ago" if sample else "none yet"
                state = "NO SIGNAL" if tracker.is_stale(now) else "MOVE" if speed else "IDLE"
                line = (
                    f"{state:9}  {speed / MPS_PER_MPH:4.1f} mph  {action:18}"
                    f"  reading: {age}  [{source.status}]"
                )
                print(f"\r{line:<95}", end="", flush=True)
            sleep(TICK_S)
    except KeyboardInterrupt:
        return "Ctrl+C"
    finally:
        output.close()


def start_event_log() -> Path:
    path = LOCAL_CONFIG.parent / "logs" / f"events-{datetime.now():%Y%m%d-%H%M%S}.log"
    path.parent.mkdir(exist_ok=True)
    handler = logging.FileHandler(path, encoding="utf-8")
    handler.setFormatter(logging.Formatter("%(asctime)s.%(msecs)03d %(message)s", "%H:%M:%S"))
    EVENTS.addHandler(handler)
    EVENTS.setLevel(logging.DEBUG)
    EVENTS.propagate = False
    return path


def log_changes(update: Callable[[Sample], None]) -> Callable[[Sample], None]:
    """Pass readings on, logging each change of speed or mode."""
    last = None

    def on_sample(sample: Sample) -> None:
        nonlocal last
        if (sample.kph, sample.mode) != last:
            last = (sample.kph, sample.mode)
            EVENTS.debug("treadmill kph=%s mode=%s", *last)
        update(sample)

    return on_sample


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        prog="gtrun_bridge", description="Walk in GTA V Story Mode with an iFit treadmill."
    )
    parser.add_argument("--mode", choices=["socket", "pad", "keys"], default="socket")
    parser.add_argument("--sim", action="store_true", help="simulated speeds, no treadmill")
    parser.add_argument("--dry-run", action="store_true", help="show speeds, send no input")
    parser.add_argument("--log", action="store_true", help="record readings and key presses")
    parser.add_argument("--delay", type=float, default=0, help="seconds to wait before starting")
    parser.add_argument("--config", type=Path, help=f"default: {LOCAL_CONFIG.name}")
    return parser.parse_args()


class HidingFormatter(logging.Formatter):
    """Keeps the activation code out of messages; ifit logs it when the treadmill rejects it."""

    secret = ""

    def format(self, record: logging.LogRecord) -> str:
        text = super().format(record)
        return re.sub(re.escape(self.secret), "<hidden>", text, flags=re.I) if self.secret else text


def make_source(args: argparse.Namespace, config: Config, on_sample):
    if args.sim:
        return SimSource(on_sample)

    def connect() -> ReadOnlyTreadmill:
        if config.incline.enabled and args.mode == "socket" and not args.dry_run:
            return InclineTreadmill(config.address, config.read_timeout_s, config.incline)
        return ReadOnlyTreadmill(config.address, config.read_timeout_s)

    return TreadmillSource(connect, on_sample, incline_reset_pct=config.incline.reset_pct)


def make_output(args: argparse.Namespace, config: Config, tracker: SpeedTracker, source):
    if args.dry_run:
        return DryRunOutput()
    if args.mode == "socket":
        allowed = args.sim or config.incline.enabled
        return SocketOutput(
            config.port,
            tracker,
            incline_source=source if allowed else None,
            incline=config.incline,
        )
    return PadOutput(config.pad) if args.mode == "pad" else KeysOutput(config.keys)


def main() -> int:
    args = parse_args()
    console = logging.StreamHandler()
    console.setFormatter(HidingFormatter("\n%(levelname)s: %(message)s"))
    logging.basicConfig(level=logging.WARNING, handlers=[console])
    try:
        path = args.config or LOCAL_CONFIG
        config = load(path) if args.config or path.exists() else Config()
        if not args.sim and not config.address:
            raise ValueError("no treadmill address: copy config.example.toml to config.local.toml")
        tracker = SpeedTracker(config.ema_s, config.stale_s)
        if config.incline.enabled:
            HidingFormatter.secret = bytes.fromhex(config.incline.activation_code).hex()
        source = make_source(args, config, log_changes(tracker.update))
        output = make_output(args, config, tracker, source)
    except (OSError, ValueError, TypeError, RuntimeError) as exc:
        print(f"Error: {exc}", file=sys.stderr)
        return 1

    code = PANIC_KEYS[config.panic_key]
    if args.log:
        print(f"Logging to {start_event_log()}")
    if config.incline.enabled and not args.sim and not args.dry_run and args.mode == "socket":
        low, high = config.incline.min_pct, config.incline.max_pct
        print(f"INCLINE CONTROL IS ON: the game may tilt the treadmill from {low:g}% to {high:g}%.")
    print(f"Press {config.panic_key.upper()} (anywhere) or Ctrl+C (here) to stop.")
    started = False
    reason = "Ctrl+C"
    try:
        if args.delay:
            print(f"Starting in {args.delay:g} s...")
            time.sleep(args.delay)
        panic_pressed(code)  # forget any earlier press
        source.start()
        started = True
        reason = drive(tracker, output, source, lambda: panic_pressed(code))
    except KeyboardInterrupt:
        pass
    finally:
        output.close()
        if started:
            print("\nInput released. Disconnecting...")
            source.stop()
    print(f"Stopped ({reason}).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
