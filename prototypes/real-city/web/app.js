import * as THREE from "three";
import { Path, Odometer, beltSpeed } from "./path.js";
import { openCity } from "./city.js";
import { makeDrawing } from "./draw.js";

const MphPerMps = 2.236936, MetresPerMile = 1609.344;
const EyeHeight = 2, LookAhead = 14;
const $ = id => document.getElementById(id);
const ask = new URLSearchParams(location.search); // ?walk=east&at=300&back&yaw=90&tilt=10&clean for pictures

let city = null, path = null;
const belt = new Odometer();
let s = 0, shown = 0, way = 1; // metres along the walk; smoothed speed; -1 when walking back
let heading = null, height = null, yaw = 0, tilt = 0;
let reading = null, receivedAt = 0, offline = true;
let failure = "", last = performance.now(), frames = 0, framesSince = last, rate = null;

// --- The scene. Its axes are glTF's: x is east, y is up and -z is north ---
const renderer = new THREE.WebGLRenderer({ canvas: $("view"), powerPreference: "high-performance" });
const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(62, 1, 0.3, 1500);
camera.rotation.order = "YXZ";
const drawing = makeDrawing(renderer, scene, camera);

function resize() {
  renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
  renderer.setSize(innerWidth, innerHeight, false);
  camera.aspect = innerWidth / innerHeight;
  camera.updateProjectionMatrix();
}
addEventListener("resize", resize);
resize();

// --- The walk ---
function choose(name) {
  const here = path?.at(s);
  path = new Path(city.walks[name]);
  s = here ? path.nearest(here) : 0;
  heading = height = null;
}
$("walk").onchange = () => { if (city) choose($("walk").value); };
$("place").oninput = () => { if (path) { s = $("place").value / 100 * path.length; heading = height = null; } };
$("block").onclick = () => {
  if (!path) return;
  s = path.nearest(city.block[way > 0 ? 0 : 1]);
  heading = height = null;
};
$("turn").onclick = () => { way = -way; heading = null; };

// --- The treadmill ---
const readings = new EventSource("readings");
readings.onmessage = e => { [reading, receivedAt, offline] = [JSON.parse(e.data), performance.now(), false]; belt.read(reading, receivedAt); };
readings.addEventListener("offline", () => { [reading, offline] = [null, true]; });
readings.onerror = () => { [reading, offline] = [null, true]; };

// --- Every frame ---
const ease = (from, to, dt, seconds) => from + (to - from) * (1 - Math.exp(-dt / seconds));
const turn = (from, to) => Math.atan2(Math.sin(to - from), Math.cos(to - from));
const arrived = () => way > 0 ? s >= path.length : s <= 0;

function frame(now) {
  requestAnimationFrame(frame);
  const dt = Math.min(0.25, (now - last) / 1000); // a hidden tab does not catch up
  last = now;
  const speed = beltSpeed(reading, receivedAt, now);
  shown = speed === 0 ? 0 : ease(shown, speed, dt, 0.4);
  if (path) {
    s = Math.max(0, Math.min(path.length, s + way * shown * $("pace").value * dt));
    moveCamera(dt);
    city.update(camera);
    drawing.draw();
  }
  showFigures(speed, now);
}

function moveCamera(dt) {
  const eye = path.at(s), ahead = path.at(s + way * LookAhead);
  const wanted = Math.atan2(eye[0] - ahead[0], ahead[1] - eye[1]); // 0 is north, and it grows to the left
  heading = heading == null ? wanted : heading + turn(heading, wanted) * (1 - Math.exp(-dt / 0.6));
  height = height == null ? eye[2] : ease(height, eye[2], dt, 0.25); // steps off a curb gently
  camera.position.set(eye[0], height + EyeHeight, -eye[1]);
  camera.rotation.set(tilt, heading + yaw, 0);
}

function showFigures(speed, now) {
  $("speed").firstChild.data = (speed * MphPerMps).toFixed(1) + " ";
  frames++;
  if (now - framesSince > 500) [rate, frames, framesSince] = [frames * 1000 / (now - framesSince), 0, now];
  const fps = document.body.classList.contains("fps") && rate ? ` · ${Math.round(rate)} fps` : "";
  $("distance").textContent = `${(belt.metres / MetresPerMile).toFixed(2)} mi walked${fps}`;
  if (path) {
    $("placeText").value = `${Math.round(s)} of ${Math.round(path.length)} m`;
    if (document.activeElement !== $("place") || speed > 0) $("place").value = 100 * s / path.length;
  }
  $("paceText").value = `${$("pace").value}×`;
  $("message").textContent = failure ? failure
    : !path ? "Opening the city…"
    : offline ? "No bridge. Start it to walk."
    : !reading || reading.stale || now - receivedAt > 2000 ? "No signal from the treadmill"
    : arrived() ? "You have arrived! Turn around to walk back."
    : String(reading.status).startsWith("simulated") ? "Simulated treadmill" : "";
}

// --- Looking around ---
const canvas = renderer.domElement;
canvas.addEventListener("pointerdown", e => canvas.setPointerCapture(e.pointerId));
canvas.addEventListener("pointermove", e => {
  if (!canvas.hasPointerCapture(e.pointerId)) return;
  yaw += e.movementX * 0.004;
  tilt = Math.max(-1.2, Math.min(1.4, tilt + e.movementY * 0.003));
});
canvas.addEventListener("dblclick", () => { yaw = tilt = 0; });
addEventListener("keydown", e => {
  if (e.ctrlKey || e.altKey || e.metaKey) return;
  const key = e.key.toLowerCase();
  if (key === "h") document.body.classList.toggle("clean");
  if (key === "f") document.body.classList.toggle("fps");
});

// --- Start ---
function showCredit({ credit, sources }) {
  $("creditText").textContent = credit;
  for (const { title, url, version, licence, downloaded, taken } of Object.values(sources)) {
    const link = Object.assign(document.createElement("a"), { href: url, textContent: title, target: "_blank", rel: "noopener", style: "color:inherit" });
    $("sources").append(link, ` (${licence ?? `version of ${version}`}, ${taken ? `taken ${taken}` : `downloaded ${downloaded}`}) `);
  }
}

requestAnimationFrame(frame);
try {
  city = await openCity(scene, renderer);
  showCredit(city);
  $("walk").value = ask.get("walk") in city.walks ? ask.get("walk") : "west";
  choose($("walk").value);
  s = Math.max(0, Math.min(path.length, Number(ask.get("at")) || 0));
  if (ask.has("back")) way = -1;
  [yaw, tilt] = ["yaw", "tilt"].map(name => (Number(ask.get(name)) || 0) * Math.PI / 180);
  if (ask.has("clean")) document.body.classList.add("clean");
  document.body.dataset.ready = "yes";
} catch (e) {
  console.error(e);
  failure = "The city could not be opened. Make it with build.ps1, then reload.";
}
