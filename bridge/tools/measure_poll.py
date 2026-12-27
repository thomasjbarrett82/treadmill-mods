"""Measure how fast and how reliably the iFit treadmill can be polled (Phase 1, step 2).

Read-only: it connects without an activation code and never writes a value.
Each sample goes to a CSV file; a summary is printed at the end.

Usage:  python measure_poll.py AA:BB:CC:DD:EE:FF [--minutes 5] [--out poll.csv]
Keys:   SPACE marks an event (speed changed, paused...), q or Ctrl+C stops early.
"""

from __future__ import annotations

import argparse
import asyncio
import csv
import statistics
import sys
import time
from datetime import datetime
from pathlib import Path

try:
    import msvcrt
except ImportError:  # not Windows: no key handling, Ctrl+C still works
    msvcrt = None

READS = ["CurrentKph", "Kph", "CurrentDistance", "Distance", "CurrentIncline", "Pulse", "Mode"]
FIELDS = ["t_s", "read_ms", *READS, "marker", "error"]
RUNNING_MODES = {2, 10}  # active, warmup
STALE_S = 2.0  # the bridge's planned stale timeout
MIN_HZ = 1.0  # the plan's pass mark
MAX_FAILURES = 5  # consecutive failed reads before giving up


def read_keys() -> str:
    keys = ""
    while msvcrt and msvcrt.kbhit():
        keys += msvcrt.getwch()
    return keys


async def poll(client, seconds: float, interval: float, on_row) -> str:
    """Poll until time is up; return why it stopped. on_row gets each row."""
    start = time.perf_counter()
    marker = failures = 0
    while (began := time.perf_counter()) - start < seconds:
        row = dict.fromkeys(FIELDS, "")
        try:
            values = await client.read_characteristics(READS)
            row.update({k: values.get(k, "") for k in READS})
            if isinstance(row["Pulse"], dict):
                row["Pulse"] = row["Pulse"].get("pulse", "")
            failures = 0
        except Exception as exc:  # any failed read is a measurement, not a crash
            row["error"] = f"{type(exc).__name__}: {exc}"
            failures += 1
        now = time.perf_counter()
        row["t_s"] = round(now - start, 3)
        row["read_ms"] = round((now - began) * 1000)
        keys = read_keys()
        if " " in keys:
            marker += 1
            row["marker"] = marker
        on_row(row)
        if "q" in keys.lower():
            return "stopped by user"
        if failures >= MAX_FAILURES:
            return f"gave up after {failures} failed reads in a row"
        # Always yield, and do not spin if reads fail instantly.
        await asyncio.sleep(max(interval - (now - began), 0.5 if failures else 0))
    return "time is up"


def summarize(rows: list[dict]) -> list[str]:
    """Turn the samples into a readable verdict."""
    good = [r for r in rows if not r["error"]]
    out = [f"Samples: {len(good)} good, {len(rows) - len(good)} failed"]
    if len(rows) >= MAX_FAILURES and all(r["error"] for r in rows[-MAX_FAILURES:]):
        out.append(f"FAIL  the connection was lost: {rows[-1]['error']}")
    if len(good) < 2:
        return [*out, "FAIL  not enough good samples to judge"]

    times = [r["t_s"] for r in good]
    gaps = [b - a for a, b in zip(times, times[1:])]
    hz = len(gaps) / (times[-1] - times[0])
    stale = sum(g > STALE_S for g in gaps)
    out += [
        f"Gap between good samples: median {statistics.median(gaps):.2f} s, max {max(gaps):.2f} s",
        f"{'PASS' if hz >= MIN_HZ else 'FAIL'}  poll rate {hz:.2f} Hz (need {MIN_HZ:g})",
        f"{'WARN' if stale else 'PASS'}  gaps over {STALE_S:g} s: {stale} (each would idle the avatar)",
    ]

    out.append(f"Modes seen: {sorted({r['Mode'] for r in good}, key=str)}")
    if any(r["CurrentKph"] == "" for r in good):
        return [*out, "FAIL  the treadmill does not report CurrentKph"]

    # Zero speed in a running mode with a target set: a belt starting up, or a bad reading.
    running = [r for r in good if r["Mode"] in RUNNING_MODES and r["Kph"] not in ("", 0)]
    speeds = [r["CurrentKph"] for r in good]
    zeros = sum(r["CurrentKph"] == 0 for r in running)
    out.append(f"CurrentKph: {min(speeds):.1f} to {max(speeds):.1f} km/h, {len(set(speeds))} values")
    if not running:
        out.append("FAIL  the belt was never seen running; repeat while someone walks")
    elif zeros == len(running):
        out.append("FAIL  CurrentKph stayed 0 while the belt was running")
    elif len(set(r["CurrentKph"] for r in running if r["CurrentKph"])) < 2:
        out.append("WARN  CurrentKph never changed while running; repeat with a speed change")
    else:
        out.append("PASS  CurrentKph is live (compare the CSV with the console speed)")
    if zeros:
        out.append(f"INFO  {zeros} of {len(running)} running samples read 0; normal only at belt start/stop")

    # Trapezoid over the speed readings, to compare with the device's own distance.
    metres = sum(
        (a["CurrentKph"] + b["CurrentKph"]) / 2 / 3.6 * (b["t_s"] - a["t_s"])
        for a, b in zip(good, good[1:])
    )
    out.append(f"Distance from speed: {metres:.0f} m")
    for name in ("CurrentDistance", "Distance"):
        seen = [r[name] for r in good if r[name] != ""]
        if not seen:
            out.append(f"  {name}: not reported")
            continue
        delta = seen[-1] - seen[0]
        ratio = f", {delta / metres:.2f} units per metre" if metres >= 20 else ""
        out.append(f"  {name}: {seen[0]} -> {seen[-1]} (change {delta}{ratio})")
    out.append("  About 1.00 units per metre means the device reports metres.")
    return out


async def run(args: argparse.Namespace) -> int:
    from ifit.client import IFitBleClient  # late import: --help works without ifit

    client = IFitBleClient(args.address, response_timeout=args.timeout)  # no code: read-only
    rows: list[dict] = []
    reason = "stopped by user"
    print(f"Connecting to {args.address}...")
    try:
        await client.connect()
        args.out.parent.mkdir(parents=True, exist_ok=True)
        with args.out.open("w", newline="", encoding="utf-8") as file:
            writer = csv.DictWriter(file, FIELDS)
            writer.writeheader()

            def on_row(row: dict) -> None:
                rows.append(row)
                writer.writerow(row)
                file.flush()
                if row["error"]:
                    text = row["error"]
                else:
                    text = "  ".join(f"{k}={row[k]}" for k in READS)
                mark = f"  <-- mark {row['marker']}" if row["marker"] else ""
                print(f"{row['t_s']:7.1f}s {row['read_ms']:5}ms  {text}{mark}")

            print("Polling. SPACE marks an event, q stops.\n")
            reason = await poll(client, args.minutes * 60, args.interval, on_row)
    except asyncio.CancelledError:  # Ctrl+C: still disconnect cleanly and summarize
        pass
    except Exception as exc:
        reason = f"{type(exc).__name__}: {exc}"
    finally:
        try:
            await client.disconnect()
        except Exception as exc:
            print(f"Disconnect failed: {exc}")

    print(f"\n--- Summary ({reason}) ---")
    summary = summarize(rows)
    print("\n".join(summary))
    if rows:
        print(f"\nSamples saved to {args.out.resolve()}")
    return int(any(line.startswith("FAIL") for line in summary))


def main() -> int:
    parser = argparse.ArgumentParser(description="Measure the iFit treadmill's poll rate (read-only).")
    parser.add_argument("address", help="treadmill BLE address, from `ifit scan`")
    parser.add_argument("--minutes", type=float, default=5)
    parser.add_argument("--interval", type=float, default=0, help="target seconds between polls (0 = as fast as possible)")
    parser.add_argument("--timeout", type=float, default=3, help="seconds before a read counts as failed")
    default_out = Path(__file__).parent.parent / "logs" / f"poll-{datetime.now():%Y%m%d-%H%M%S}.csv"
    parser.add_argument("--out", type=Path, default=default_out)
    return asyncio.run(run(parser.parse_args()))


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit(130)
