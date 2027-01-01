// Loads what the generator made, and lights it.
import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";

const Colours = { road: 0x55575a, sidewalk: 0xa9a59c, curb: 0x8d8a84, wall: 0xc4beb4, roof: 0x77736d };
const Haze = 0xc3d2de;
const SunFrom = new THREE.Vector3(-0.62, 0.72, 0.3).normalize(); // a summer afternoon, across Broadway from the west
const ShadowSize = 90;

/** Returns what city.json holds, and update(camera) to call before every frame. */
export async function openCity(scene, renderer) {
  const response = await fetch("city/city.json");
  if (!response.ok) throw new Error("There is no city.");
  const [about, model] = await Promise.all([response.json(), new GLTFLoader().loadAsync("city/city.glb")]);

  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  scene.background = new THREE.Color(Haze);
  scene.fog = new THREE.Fog(Haze, 120, 650);
  scene.add(new THREE.HemisphereLight(0xcfe2ff, 0x8a8378, 1.6));
  const sun = new THREE.DirectionalLight(0xfff1dc, 3);
  sun.castShadow = true;
  sun.shadow.mapSize.set(4096, 4096);
  Object.assign(sun.shadow.camera, { left: -ShadowSize, right: ShadowSize, top: ShadowSize, bottom: -ShadowSize, near: 1, far: 500 });
  sun.shadow.normalBias = 0.05;
  scene.add(sun, sun.target);

  model.scene.traverse(part => {
    if (!part.isMesh) return;
    part.material = new THREE.MeshStandardMaterial({ color: Colours[part.name] ?? 0xff00ff, roughness: 0.9 });
    part.castShadow = part.receiveShadow = true;
  });
  scene.add(model.scene);

  return {
    ...about,
    update(camera) {
      // The shadows move with the walker in whole steps, so that their edges do not crawl.
      const step = 10, [x, z] = [camera.position.x, camera.position.z].map(v => Math.round(v / step) * step);
      sun.target.position.set(x, 0, z);
      sun.position.copy(sun.target.position).addScaledVector(SunFrom, 250);
    },
  };
}
