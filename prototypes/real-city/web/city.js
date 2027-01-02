// Loads what the generator made, puts the kit's parts in their places, and lights it.
import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { Haze, SunFrom, makeGlass, makeSky, materials } from "./looks.js";

const ShadowSize = 75;
const Cell = 24, Storey = 14; // metres: parts are drawn, hidden and simplified by the cell
const Near = 22; // within this distance of a cell its parts are shown in full
const Tinted = new Set(["paint", "frame", "cloth", "board", "door", "stone", "iron"]);
const Untinted = { iron: new THREE.Color(0x1c1f20) }; // others are white
const NoShadow = new Set(["glass", "dark", "ceiling", "marking", "sign_light", "sign_dark", "glass_light", "glass_dark", "screen", "road", "sidewalk", "curb", "shop_wall", "earth"]);

/** Returns what city.json holds, and update(camera) to call before every frame. */
export async function openCity(scene, renderer) {
  const response = await fetch("city/city.json");
  if (!response.ok) throw new Error("There is no city.");
  const loader = new GLTFLoader();
  const [about, model, kit] = await Promise.all([response.json(), loader.loadAsync("city/city.glb"), loader.loadAsync("city/kit.glb")]);

  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.0;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  scene.fog = new THREE.Fog(Haze, 90, 700);
  const sky = makeSky();
  const sun = new THREE.DirectionalLight(0xffeed8, 4.2);
  sun.castShadow = true;
  sun.shadow.mapSize.set(4096, 4096);
  Object.assign(sun.shadow.camera, { left: -ShadowSize, right: ShadowSize, top: ShadowSize, bottom: -ShadowSize, near: 1, far: 400 });
  sun.shadow.normalBias = 0.03;
  sun.shadow.bias = -0.0002;
  const fill = new THREE.HemisphereLight(0xbfd6f5, 0x8a8175, 1.5); // only until the street's own light is known
  scene.add(sky, sun, sun.target, fill);

  const material = materials(about, renderer.capabilities.getMaxAnisotropy());
  const walk = about.walks.street.map(([x, y, z]) => new THREE.Vector3(x, z, -y));
  const probes = placeProbes(walk);

  for (const part of model.scene.children) {
    part.material = material(part.name);
    part.castShadow = !NoShadow.has(part.name);
    part.receiveShadow = true;
  }
  scene.add(model.scene);
  const cells = placeParts(about, kit.scene, material, probes, scene);
  await texturesLoaded();

  // Pictures of the street, for the windows to mirror, and its light for everything else.
  const panes = cells.flatMap(cell => cell.meshes).filter(mesh => mesh.userData.probe);
  for (const mesh of panes) mesh.visible = false;
  for (const probe of probes) {
    lightFrom(sun, probe.centre);
    probe.camera.update(renderer, scene);
  }
  const maker = new THREE.PMREMGenerator(renderer);
  scene.environment = maker.fromCubemap(probes[probes.length >> 1].texture).texture;
  scene.environmentIntensity = 1.25;
  maker.dispose();
  fill.intensity = 0.35;
  for (const mesh of panes) mesh.visible = true;

  return {
    ...about,
    update(camera) {
      lightFrom(sun, camera.position);
      sky.position.copy(camera.position);
      for (const cell of cells) cell.show(camera.position);
    },
  };
}

/** The shadows move with the walker in whole steps, so that their edges do not crawl. */
function lightFrom(sun, place) {
  const step = 8;
  sun.target.position.set(Math.round(place.x / step) * step, 0, Math.round(place.z / step) * step);
  sun.position.copy(sun.target.position).addScaledVector(SunFrom, 220);
  sun.target.updateMatrixWorld();
}

function placeProbes(walk) {
  const probes = [];
  for (let i = 3; i < walk.length - 3; i += 7) {
    const centre = walk[i].clone().add(new THREE.Vector3(0, 5, 0));
    const along = walk[i + 2].clone().sub(walk[i - 2]).setY(0).normalize();
    const target = new THREE.WebGLCubeRenderTarget(256, { type: THREE.HalfFloatType, generateMipmaps: true, minFilter: THREE.LinearMipmapLinearFilter });
    const camera = new THREE.CubeCamera(0.5, 1500, target);
    camera.position.copy(centre);
    probes.push({ centre, across: new THREE.Vector3(-along.z, 0, along.x), wide: 12.4, texture: target.texture, camera });
  }
  for (const probe of probes) probe.glass = makeGlass(probe);
  return probes;
}

function placeParts(about, kit, material, probes, scene) {
  const shapes = {}; // part -> {near: {material: geometry}, far: {...}}
  for (const node of kit.children) {
    const far = node.name.endsWith("_far"), name = far ? node.name.slice(0, -4) : node.name;
    const pieces = {};
    node.traverse(mesh => { if (mesh.isMesh) pieces[mesh.material.name] = mesh.geometry; });
    (shapes[name] ??= {})[far ? "far" : "near"] = pieces;
  }
  const tints = about.looks.map(look => Object.fromEntries(Object.entries(look).map(([name, colour]) => [name, new THREE.Color(colour)])));
  const white = new THREE.Color(0xffffff);

  const groups = new Map();
  for (const [part, places] of Object.entries(about.parts))
    for (const place of places) {
      const key = [Math.floor(place[0] / Cell), Math.floor(place[1] / Cell), Math.floor(place[2] / Storey)].join();
      if (!groups.has(key)) groups.set(key, {});
      (groups.get(key)[part] ??= []).push(place);
    }

  const matrix = new THREE.Matrix4(), turn = new THREE.Quaternion(), up = new THREE.Vector3(0, 1, 0), cells = [];
  for (const parts of groups.values()) {
    const cell = { meshes: [], full: null };
    for (const [part, places] of Object.entries(parts)) {
      const shape = shapes[part];
      if (!shape) { console.error(`The kit has no ${part}.`); continue; }
      for (const name of new Set([...Object.keys(shape.near), ...Object.keys(shape.far ?? {})])) {
        const near = shape.near[name], far = (shape.far ?? shape.near)[name];
        const probe = name === "glass" ? nearest(probes, places[0]) : null;
        const mesh = new THREE.InstancedMesh(near ?? far, probe ? probe.glass : material(name), places.length);
        places.forEach(([x, y, z, yaw, wide, deep, tall, look], i) => {
          turn.setFromAxisAngle(up, yaw);
          mesh.setMatrixAt(i, matrix.compose(new THREE.Vector3(x, z, -y), turn, new THREE.Vector3(wide, tall, deep)));
          if (Tinted.has(name)) mesh.setColorAt(i, tints[look]?.[name] ?? Untinted[name] ?? white);
        });
        mesh.castShadow = !NoShadow.has(name) && !part.startsWith("inside_");
        mesh.receiveShadow = true;
        mesh.userData = { near, far, probe };
        mesh.computeBoundingSphere();
        cell.meshes.push(mesh);
        scene.add(mesh);
      }
    }
    const [x, y, z] = Object.values(parts)[0][0];
    cell.box = new THREE.Box3(
      new THREE.Vector3(Math.floor(x / Cell) * Cell, Math.floor(z / Storey) * Storey, -(Math.floor(y / Cell) + 1) * Cell),
      new THREE.Vector3((Math.floor(x / Cell) + 1) * Cell, (Math.floor(z / Storey) + 1) * Storey, -Math.floor(y / Cell) * Cell));
    cell.show = eye => {
      const away = cell.box.distanceToPoint(eye), full = away < (cell.full ? Near + 3 : Near); // a margin, so that it does not flicker
      if (full === cell.full) return;
      cell.full = full;
      for (const mesh of cell.meshes) {
        const shape = full ? mesh.userData.near : mesh.userData.far;
        mesh.visible = Boolean(shape);
        if (shape) mesh.geometry = shape;
      }
    };
    cells.push(cell);
  }
  return cells;
}

function nearest(probes, [x, y]) {
  const far = probe => Math.hypot(probe.centre.x - x, probe.centre.z + y);
  return probes.reduce((best, probe) => far(probe) < far(best) ? probe : best);
}

/** Waits for all pictures that were asked for so far. */
function texturesLoaded() {
  return new Promise(done => {
    THREE.DefaultLoadingManager.onLoad = done;
    new THREE.ImageLoader().load("city/textures/marking.png"); // so that there is always something to wait for
  });
}
