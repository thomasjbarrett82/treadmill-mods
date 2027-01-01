import { Path, Ground, beltSpeed } from "./path.js";

const Routes = ["paris-champs-elysees", "paris-eiffel", "nyc-broadway"];
const MphPerMps = 2.236936, MetresPerMile = 1609.344;
const SampleAhead = 400, SampleCount = 20, MarkerHeight = 1.5;
const $ = id => document.getElementById(id);
const TokenKey = "map-token";

let path = null, ground = new Ground(), walk = {}; // walk changes with each route, so that late answers are dropped
let s = 0, belt = 0, shown = 0; // metres along the route; metres on the belt; smoothed speed
let heading = null, pitch = 0, groundNow = null, yaw = 0, tilt = 0;
let reading = null, receivedAt = 0, offline = true;
let flat = false, ready = false, sampling = false, failure = "", last = performance.now();

// --- The map ---
const viewer = new Cesium.Viewer("map", {
  baseLayer: false, baseLayerPicker: false, geocoder: false, homeButton: false, sceneModePicker: false, timeline: false,
  animation: false, navigationHelpButton: false, fullscreenButton: false, infoBox: false, selectionIndicator: false,
});
const scene = viewer.scene;
scene.screenSpaceCameraController.enableInputs = false;
viewer.screenSpaceEventHandler.removeInputAction(Cesium.ScreenSpaceEventType.LEFT_DOUBLE_CLICK);
const markers = scene.primitives.add(new Cesium.PointPrimitiveCollection());
const marker = markers.add({
  pixelSize: 13, color: Cesium.Color.ORANGE, outlineColor: Cesium.Color.WHITE, outlineWidth: 2, disableDepthTestDistance: Infinity,
});

async function openMap(token) {
  flat = !token;
  if (flat) {
    viewer.imageryLayers.addImageryProvider(new Cesium.OpenStreetMapImageryProvider({ url: "https://tile.openstreetmap.org/", maximumLevel: 19 }));
  } else {
    scene.globe.show = false;
    const ion = token.startsWith("eyJ");
    if (ion) Cesium.Ion.defaultAccessToken = token;
    const tiles = await Cesium.createGooglePhotorealistic3DTileset({ key: ion ? undefined : token, onlyUsingWithGoogleGeocoder: true });
    scene.primitives.add(tiles);
  }
  ready = true;
}

function askForAccess(problem = "") {
  $("problem").textContent = problem;
  $("token").value = "";
  $("access").returnValue = "";
  $("access").showModal();
}
$("access").addEventListener("close", async () => {
  const token = $("token").value.trim(), choice = $("access").returnValue;
  if (choice === "flat") await start("");
  else if (choice === "save" && token) await start(token);
  else if (!ready) askForAccess(choice === "save" ? "Paste a token or key first." : "");
});
$("change").onclick = () => { localStorage.removeItem(TokenKey); location.reload(); };

async function start(token) {
  try {
    await openMap(token);
    if (token) localStorage.setItem(TokenKey, token);
  } catch (e) {
    localStorage.removeItem(TokenKey);
    console.error(e);
    askForAccess("The 3D city could not be opened. Check the token, and that the account may use Google Photorealistic 3D Tiles.");
  }
}

// --- The route ---
function setRoute(points) {
  path = new Path(points);
  ground = new Ground();
  walk = {};
  sampling = false;
  failure = "";
  restart();
}

function restart() {
  [s, belt, shown, heading, groundNow, yaw, tilt] = [0, 0, 0, null, null, 0, 0];
}

async function loadRoute(name) {
  const response = await fetch(`routes/${name}.json`);
  if (!response.ok) throw new Error(`Could not load ${name}.`);
  return response.json();
}

for (const name of Routes) {
  const option = new Option(name, name);
  $("route").add(option);
  loadRoute(name).then(route => { option.text = route.name; });
}
$("route").onchange = async () => {
  try { setRoute((await loadRoute($("route").value)).points); $("gpx").value = ""; }
  catch (e) { failure = e.message; }
};
$("gpx").onchange = async () => {
  const file = $("gpx").files[0];
  if (!file) return;
  try {
    const xml = new DOMParser().parseFromString(await file.text(), "text/xml");
    const found = ["trkpt", "rtept"].map(tag => [...xml.getElementsByTagNameNS("*", tag)]).find(list => list.length) ?? [];
    setRoute(found.map(p => [parseFloat(p.getAttribute("lon")), parseFloat(p.getAttribute("lat"))]));
    $("route").selectedIndex = -1; // so that any of the routes can be chosen again
  } catch (e) { failure = e.message; }
};
$("restart").onclick = restart;

/** Measures the ground a little ahead, one batch at a time. */
async function sampleGround() {
  const from = ground.samples.length;
  if (flat || sampling || !ready || from * Ground.Spacing > Math.min(path.length, s + SampleAhead) + Ground.Spacing) return;
  sampling = true;
  const mine = walk;
  const spots = Array.from({ length: SampleCount }, (_, i) => Cesium.Cartographic.fromDegrees(...path.toDegrees(path.at((from + i) * Ground.Spacing))));
  try {
    const found = await scene.sampleHeightMostDetailed(spots, [markers]);
    if (mine === walk) ground.samples.push(...found.map(spot => spot?.height ?? null));
  } catch (e) {
    console.error(e);
    if (mine === walk) failure = "Could not measure the ground. Reload the page to try again.";
    return; // stays "sampling", so that it does not ask again and again
  }
  if (mine === walk) sampling = false;
}

// --- The treadmill ---
const readings = new EventSource("readings");
readings.onmessage = e => { [reading, receivedAt, offline] = [JSON.parse(e.data), performance.now(), false]; };
readings.addEventListener("offline", () => { [reading, offline] = [null, true]; });
readings.onerror = () => { [reading, offline] = [null, true]; };

// --- Every frame ---
const ease = (from, to, dt, seconds) => from + (to - from) * (1 - Math.exp(-dt / seconds));
const turn = (from, to) => Math.atan2(Math.sin(to - from), Math.cos(to - from));
const place = ([x, y], height) => Cesium.Cartesian3.fromDegrees(...path.toDegrees([x, y]), height);

function frame(now) {
  const dt = Math.min(0.25, (now - last) / 1000); // a hidden tab does not catch up
  last = now;
  requestAnimationFrame(frame);
  if (!path) return;
  sampleGround();
  const measured = flat ? 0 : ground.at(s);
  const speed = beltSpeed(reading, receivedAt, now);
  const moving = ready && measured != null && s < path.length;
  shown = speed === 0 ? 0 : ease(shown, speed, dt, 0.4);
  if (moving) {
    belt += shown * dt;
    s = Math.min(path.length, s + shown * $("pace").value * dt);
  }
  if (measured != null) groundNow = groundNow == null ? measured : ease(groundNow, measured, dt, 1.5);
  moveCamera(dt);
  showFigures(speed, measured);
}

/** The camera flies above the route itself, behind the walker, so that it stays over the street at corners. */
function moveCamera(dt) {
  const height = Number($("height").value), behind = 6 + height * 1.5;
  const floor = groundNow ?? 300; // high up until the ground is known
  const eye = path.at(s - behind), target = path.at(s + 15 + height * 0.5);
  const [dx, dy] = [target[0] - eye[0], target[1] - eye[1]];
  const wanted = Math.atan2(dx, dy), down = -Math.atan2(Math.max(0, height - 2), Math.hypot(dx, dy));
  heading = heading == null ? wanted : heading + turn(heading, wanted) * (1 - Math.exp(-dt / 0.8));
  pitch = ease(pitch, down, dt, 0.3);
  viewer.camera.setView({
    destination: place(eye, floor + height),
    orientation: { heading: heading + yaw, pitch: Math.max(-1.5, Math.min(0.8, pitch + tilt)), roll: 0 },
  });
  marker.position = place(path.at(s), floor + MarkerHeight);
  marker.show = groundNow != null;
}

function showFigures(speed, measured) {
  $("speed").firstChild.data = (speed * MphPerMps).toFixed(1) + " ";
  $("distance").textContent = `${(belt / MetresPerMile).toFixed(2)} mi walked · ${Math.round(100 * s / path.length)}% of route`;
  $("heightText").value = `${$("height").value} m`;
  $("paceText").value = `${$("pace").value}×`;
  $("message").textContent = failure ? failure
    : !ready ? "Opening the map…"
    : measured == null ? "Loading the city…"
    : offline ? "No bridge. Start it to walk."
    : !reading || reading.stale || performance.now() - receivedAt > 2000 ? "No signal from the treadmill"
    : s >= path.length ? "You have arrived!"
    : reading.status.startsWith("simulated") ? "Simulated treadmill" : "";
}

// --- Looking around ---
const canvas = scene.canvas;
canvas.addEventListener("pointerdown", e => canvas.setPointerCapture(e.pointerId));
canvas.addEventListener("pointermove", e => {
  if (!canvas.hasPointerCapture(e.pointerId)) return;
  yaw -= e.movementX * 0.004;
  tilt = Math.max(-1.2, Math.min(1.2, tilt + e.movementY * 0.003));
});
canvas.addEventListener("dblclick", () => { yaw = tilt = 0; });
canvas.addEventListener("wheel", e => {
  e.preventDefault();
  $("height").value = Number($("height").value) + Math.sign(e.deltaY) * 3;
}, { passive: false });
addEventListener("keydown", e => {
  if (e.key.toLowerCase() === "h" && !$("access").open) document.body.classList.toggle("clean");
});

requestAnimationFrame(frame);
$("route").onchange();
const saved = localStorage.getItem(TokenKey);
if (saved) start(saved); else askForAccess();
