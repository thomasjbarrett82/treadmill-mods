import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import { Path, Ground, beltSpeed } from "../web/path.js";

const close = (a, b, by) => assert.ok(Math.abs(a - b) <= by, `${a} is not within ${by} of ${b}`);

test("a straight route has its real length", () => {
  const path = new Path([[2, 48], [2, 48.01]]); // 1112 m north
  close(path.length, 1112, 5);
  close(path.at(500)[1], 500, 0.01);
  close(path.at(-20)[1], -20, 0.01);
  close(path.toDegrees(path.at(556))[1], 48.005, 1e-5);
});

test("a distance along the route is the distance moved, also after a corner", () => {
  const path = new Path([[0, 0], [0, 0.005], [0.005, 0.005]]);
  for (let s = 0; s < path.length - 5; s += 5) {
    const [a, b] = [path.at(s), path.at(s + 5)];
    close(Math.hypot(b[0] - a[0], b[1] - a[1]), 5, 0.3);
  }
});

test("bad routes are refused", () => {
  for (const points of [[], [[1, 1]], [[1, 1], [1, 1]], [[1, 1], [NaN, 2]], [[1, 1], [2, 95]]]) assert.throws(() => new Path(points));
});

test("the ground ignores a few treetops and gaps", () => {
  const ground = new Ground();
  assert.equal(ground.at(0), null);
  ground.samples = [30, 30, 42, 30, null, 30, 41, 30, 30, 30, 30, 30];
  for (let s = 0; s < 110; s += 7) assert.equal(ground.at(s), 30);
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

test("the routes load", () => {
  const folder = new URL("../web/routes/", import.meta.url);
  for (const file of readdirSync(folder)) {
    const path = new Path(JSON.parse(readFileSync(new URL(file, folder), "utf8")).points);
    assert.ok(path.length > 4500 && path.length < 8500, `${file}: ${path.length}`);
  }
});
