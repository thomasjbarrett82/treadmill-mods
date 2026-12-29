"""Find the Shift timing that makes GTA V start in a walk. Does not use the treadmill.

Says "Test 1", "Test 2"... aloud, and after each one walks for 4 s and stops for 3 s.
Run:   uv run python tools/try_walk_start.py [--only 3 5] [--dry-run]
Stop:  End (anywhere) or Ctrl+C (here).
"""

from __future__ import annotations

import argparse
import subprocess
import time

from gtrun_bridge.__main__ import panic_pressed
from gtrun_bridge.config import PANIC_KEYS

# Seconds from W down to Shift down (negative: Shift first), and how long Shift is held.
TESTS = [(0, 0.1), (0, 0.2), (0.05, 0.1), (0.05, 0.2), (-0.05, 0.2), (0.3, 0.1), (0.3, 0.2), (1.0, 0.15)]
WALK_S, STOP_S = 4.0, 3.0


class Stopped(Exception):
    pass


def wait_until(deadline: float) -> None:
    while (left := deadline - time.perf_counter()) > 0:
        if panic_pressed(PANIC_KEYS["end"]):
            raise Stopped
        time.sleep(min(left, 0.01))


def say(text: str) -> None:
    script = f"Add-Type -A System.Speech; (New-Object Speech.Synthesis.SpeechSynthesizer).Speak('{text}')"
    subprocess.run(
        ["powershell", "-NoProfile", "-Command", script],
        creationflags=subprocess.CREATE_NO_WINDOW,
        timeout=15,
        check=False,
    )


def main() -> None:
    parser = argparse.ArgumentParser(description="Try Shift timings for starting a walk.")
    parser.add_argument("--only", type=int, nargs="+", choices=range(1, len(TESTS) + 1))
    parser.add_argument("--delay", type=float, default=10)
    parser.add_argument("--dry-run", action="store_true", help="print the key presses, send none")
    args = parser.parse_args()

    if args.dry_run:
        down = lambda key: print(f"   {time.perf_counter() - start:6.3f}  {key} down")
        up = lambda key: print(f"   {time.perf_counter() - start:6.3f}  {key} up")
    else:
        import pydirectinput

        pydirectinput.PAUSE = 0
        pydirectinput.FAILSAFE = False
        down, up = pydirectinput.keyDown, pydirectinput.keyUp

    start = time.perf_counter()
    print(f"Switch to the game. Starting in {args.delay:g} s. End stops.")
    try:
        panic_pressed(PANIC_KEYS["end"])  # forget any earlier press
        wait_until(start + args.delay)
        for number in args.only or range(1, len(TESTS) + 1):
            gap, hold = TESTS[number - 1]
            print(f"Test {number}: Shift {gap:+.2f} s from W, held {hold:.2f} s")
            if not args.dry_run:
                say(f"Test {number}")
            start = time.perf_counter()
            w_at = start + max(-gap, 0)
            shift_at = w_at + gap
            for at, action, key in sorted(
                [(w_at, 0, "w"), (shift_at, 1, "shiftleft"), (shift_at + hold, 2, "shiftleft")]
            ):
                wait_until(at)
                (up if action == 2 else down)(key)
            wait_until(w_at + WALK_S)
            up("w")
            wait_until(w_at + WALK_S + STOP_S)
        print("Done.")
    except (Stopped, KeyboardInterrupt):
        print("Stopped.")
    finally:
        up("shiftleft")
        up("w")


if __name__ == "__main__":
    main()
