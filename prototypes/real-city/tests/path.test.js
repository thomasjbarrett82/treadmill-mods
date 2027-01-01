import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { Path, Odometer, beltSpeed } from "../web/path.js";

const close = (a, b, by = 1e-9) => assert.ok(Math.abs(a - b) <= by, `${a} is not within ${by} of ${b}`);
const corner = new Path([[0, 0, 1], [0, 100, 2], [50, 100, 2]]);

test("a distance along the walk is the distance on the map", () => {
  assert.equal(corner.length, 150);
  assert.deepEqual(corner.at(50), [0, 50, 1.5]);
  assert.deepEqual(corner.at(125), [25, 100, 2]);
});

test("beyond the ends it goes straight on and stays level", () => {
  assert.deepEqual(corner.at(-10), [0, -10, 1]);
  assert.deepEqual(corner.at(160), [60, 100, 2]);
});

test("changing sides keeps the place", () => {
  close(corner.nearest([-4, 30]), 30);
  close(corner.nearest([20, 104]), 120);
  close(corner.nearest([0, -50]), 0);
});

test("bad walks are refused", () => {
  for (const points of [undefined, [], [[1, 1, 1]], [[1, 1, 1], [1, 1, 1]], [[1, 1, 1], [NaN, 2, 1]], [[1, 1], [9, 9]]]) assert.throws(() => new Path(points));
});

test("no movement without a fresh reading", () => {
  const reading = { speed_mps: 1.5, stale: false };
  assert.equal(beltSpeed(reading, 1000, 1500), 1.5);
  assert.equal(beltSpeed(reading, 1000, 3100), 0);
  assert.equal(beltSpeed({ ...reading, stale: true }, 1000, 1500), 0);
  assert.equal(beltSpeed(null, 0, 0), 0);
  const telemetry = readFileSync(new URL("../../../protocol/samples/telemetry.jsonl", import.meta.url), "utf8").trim().split("\n");
  for (const line of telemetry) assert.ok(beltSpeed(JSON.parse(line), 0, 0) >= 0);
});

test("the distance walked is the treadmill's own", () => {
  const belt = new Odometer(), read = (distance_m, now, speed_mps = 2) => belt.read({ distance_m, speed_mps, stale: false }, now);
  read(500, 0);
  assert.equal(belt.metres, 0); // what was walked before the page opened does not count
  read(510, 1000);
  read(510, 1100);
  assert.equal(belt.metres, 10);
  read(0, 2000); // a new session
  read(4, 3000);
  assert.equal(belt.metres, 14);
});

test("without a counter the distance is speed times time", () => {
  const belt = new Odometer(), read = (now, more) => belt.read({ distance_m: null, speed_mps: 2, stale: false, ...more }, now);
  read(0);
  read(500);
  close(belt.metres, 1);
  read(1000, { stale: true });
  close(belt.metres, 1);
  read(60000); // after a gap it does not guess
  close(belt.metres, 5);
});
