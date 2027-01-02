// What everything is made of: materials by the names that the generator and the kit use, the sky, and window glass.
import * as THREE from "three";

export const Haze = new THREE.Color(0xc4d3df);
// An early afternoon in summer. The sun stands a little to the west of Broadway's own direction, so both sides get some light across their relief.
export const SunFrom = new THREE.Vector3(-0.5, 0.79, 0.36).normalize();

const Sky = `
  float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
  float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
  }
  float clouds(vec2 p) { float sum = 0.0, part = 0.5; for (int i = 0; i < 6; i++) { sum += part * noise(p); p = p * 2.03 + 17.0; part *= 0.5; } return sum; }
  vec3 sky(vec3 way) {
    float up = max(way.y, 0.0);
    vec3 colour = mix(haze, vec3(0.16, 0.34, 0.68), pow(up, 0.55));
    float cover = smoothstep(0.5, 0.74, clouds(way.xz / (up + 0.12) * 0.9 + 3.0)) * smoothstep(0.02, 0.3, up);
    colour = mix(colour, vec3(0.97, 0.97, 1.0), cover * 0.8);
    float near = max(dot(way, sun), 0.0);
    return colour + vec3(1.0, 0.85, 0.6) * (0.16 * pow(near, 8.0) + 6.0 * smoothstep(0.9994, 0.9998, near));
  }`;

export function makeSky() {
  const material = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false, uniforms: { haze: { value: Haze }, sun: { value: SunFrom } },
    vertexShader: "varying vec3 way; void main() { way = position; vec4 p = projectionMatrix * vec4(mat3(modelViewMatrix) * position, 1.0); gl_Position = p.xyww; }",
    fragmentShader: `uniform vec3 haze, sun; varying vec3 way; ${Sky}
      void main() { gl_FragColor = vec4(sky(normalize(way)), 1.0);
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
      }`,
  });
  const dome = new THREE.Mesh(new THREE.SphereGeometry(1000, 48, 24), material);
  dome.frustumCulled = false;
  dome.renderOrder = -1;
  return dome;
}

/** Glass that mirrors a picture taken in the street. The picture is corrected for the place of the pane, as if the street were two long walls. */
export function makeGlass(probe) {
  return new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.CustomBlending, blendSrc: THREE.OneFactor, blendDst: THREE.OneMinusSrcAlphaFactor,
    uniforms: { view: { value: probe.texture }, centre: { value: probe.centre }, across: { value: probe.across }, wide: { value: probe.wide } },
    vertexShader: `varying vec3 place, facing;
      void main() {
        vec4 p = vec4(position, 1.0); vec3 n = normal;
        #ifdef USE_INSTANCING
          p = instanceMatrix * p; n = mat3(instanceMatrix) * n;
        #endif
        p = modelMatrix * p; place = p.xyz; facing = n;
        gl_Position = projectionMatrix * viewMatrix * p;
      }`,
    fragmentShader: `uniform samplerCube view; uniform vec3 centre, across; uniform float wide; varying vec3 place, facing;
      void main() {
        vec3 look = normalize(place - cameraPosition), n = normalize(facing);
        if (dot(n, look) > 0.0) n = -n;
        n = normalize(n + 0.004 * vec3(sin(place.y * 2.1 + place.x), sin(place.x * 1.7 + place.z * 1.3), sin(place.y * 1.6))); // old glass is not quite flat
        float mirror = 0.05 + 0.95 * pow(1.0 - abs(dot(n, look)), 5.0);
        vec3 back = reflect(look, n);
        float side = dot(back, across), from = dot(place - centre, across);
        float far = abs(side) < 1e-3 ? 300.0 : min(300.0, (sign(side) * wide - from) / side);
        vec3 seen = textureCube(view, (place + back * max(far, 0.0) - centre) * vec3(-1.0, 1.0, 1.0)).rgb;
        gl_FragColor = vec4(seen * mirror * 1.5 + vec3(0.004, 0.006, 0.006), min(1.0, mirror + 0.1));
        #include <tonemapping_fragment>
        #include <colorspace_fragment>
      }`,
  });
}

const loader = new THREE.TextureLoader();
/** flipY is off, as in glTF. */
function picture(name, colour, anisotropy) {
  const texture = loader.load(`city/textures/${name}`);
  texture.flipY = false;
  texture.wrapS = texture.wrapT = THREE.RepeatWrapping;
  texture.anisotropy = anisotropy;
  if (colour) texture.colorSpace = THREE.SRGBColorSpace;
  return texture;
}

/** A function from a material's name to the material. about is city.json. */
export function materials(about, anisotropy) {
  const sets = {};
  const maps = name => {
    if (!sets[name]) {
      sets[name] = { map: picture(`${name}_color.jpg`, true, anisotropy), normalMap: picture(`${name}_normal.jpg`, false, anisotropy), roughnessMap: picture(`${name}_rough.jpg`, false, anisotropy) };
      for (const texture of Object.values(sets[name])) texture.repeat.setScalar(1 / about.textures[name].metres);
    }
    return sets[name];
  };
  const plain = (color, roughness, metalness = 0) => new THREE.MeshStandardMaterial({ color, roughness, metalness });
  const rough = (name, color = 0xffffff, more = {}) => new THREE.MeshStandardMaterial({ ...maps(name), color, ...more });
  const relief = (name, color, strength) => new THREE.MeshStandardMaterial({ normalMap: maps(name).normalMap, roughnessMap: maps(name).roughnessMap, color, normalScale: new THREE.Vector2(strength, strength) });
  const letters = color => new THREE.MeshStandardMaterial({ map: picture("signs.png", true, anisotropy), color, transparent: true, roughness: 0.6, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2 });
  const front = (name, n) => new THREE.MeshStandardMaterial({ map: picture(name, true, anisotropy), color: about.colours.far[n], roughness: 0.75 });
  const baked = name => new THREE.MeshBasicMaterial({ map: picture(`${name}.jpg`, true, anisotropy), color: 0xe0e0e0 });

  const make = {
    road: () => rough("road", 0xe8e8ea), sidewalk: () => rough("sidewalk", 0xffffff), curb: () => rough("granite", 0xa8a6a2), granite: () => rough("granite", 0x8f8d8a),
    wall: () => rough("brick", 0xc9b8ac), roof: () => plain(0x6e6b66, 0.95), back: () => plain(0x8a8781, 0.9), shop_wall: () => new THREE.MeshBasicMaterial({ color: 0x8f8a82, side: THREE.DoubleSide }),
    marking: () => new THREE.MeshStandardMaterial({ map: picture("marking.png", true, anisotropy), transparent: true, roughness: 0.8, polygonOffset: true, polygonOffsetFactor: -2, depthWrite: false }),
    sign_light: () => letters(0xf6f0e2), sign_dark: () => letters(0x1d1c1a), glass_light: () => letters(0xf6f0e2), glass_dark: () => letters(0x1d1c1a),
    // Only for shadows: see core() in the generator
    core: () => new THREE.MeshBasicMaterial({ colorWrite: false, depthWrite: false, side: THREE.DoubleSide }), screen: () => plain(0xc9c1b0, 0.95),
    paint: () => relief("paint", 0xffffff, 0.12), stone: () => relief("stone", 0xffffff, 0.5), brick: () => rough("brick"),
    frame: () => plain(0xffffff, 0.5), door: () => plain(0xffffff, 0.42), board: () => plain(0xffffff, 0.45), cloth: () => new THREE.MeshStandardMaterial({ roughness: 0.95, normalMap: maps("paint").normalMap, normalScale: new THREE.Vector2(0.15, 0.15) }),
    dark: () => new THREE.MeshBasicMaterial({ color: 0x14161a }), ceiling: () => new THREE.MeshBasicMaterial({ color: 0x35363a }), blind: () => plain(0xd9d2c0, 0.9),
    brass: () => plain(0xb08d4a, 0.32, 0.9), iron: () => plain(0xffffff, 0.55, 0.3), steel: () => plain(0x8b8f90, 0.45, 0.7), silver: () => plain(0xb9bcbc, 0.4, 0.6),
    green: () => plain(0x1f4a35, 0.5, 0.2), blue: () => plain(0x1c3f7a, 0.4, 0.2), yellow: () => plain(0xc99a1c, 0.5), bag: () => plain(0x202225, 0.35), earth: () => plain(0x4a3a2b, 1),
    wood: () => plain(0x6b5644, 0.9), tar: () => plain(0x3a3835, 0.95), lantern: () => new THREE.MeshStandardMaterial({ color: 0xf4eeda, roughness: 0.3, emissive: 0x3a362a }),
    light_off: () => plain(0x20110e, 0.3), light_green: () => new THREE.MeshBasicMaterial({ color: 0x3dffb0 }),
    bark: () => rough("bark", 0x9c8f80), leaves: () => leaves(picture("leaves.png", true, anisotropy)),
  };
  const masonry = () => { const map = picture("masonry_color.jpg", true, anisotropy); map.repeat.setScalar(1 / about.textures.brick.metres); return map; };
  const real = { brick: c => rough("brick", c, { map: masonry() }), stone: c => relief("stone", c, 0.5), paint: c => relief("paint", c, 0.12), flat: c => plain(c, 0.5) }; // "brick-b0543c": walls of real fronts
  const made = {};
  return name => made[name] ??= make[name] ? make[name]()
    : /^(brick|stone|paint|flat)-[0-9a-f]{6}$/.test(name) ? real[name.slice(0, 5).replace("-", "")](parseInt(name.slice(-6), 16))
    : name.startsWith("far_") ? front("far.jpg", name.slice(4)) : name.startsWith("farshop_") ? front("far_shop.jpg", name.slice(8))
    : name.startsWith("brick_") ? rough("brick", about.colours.brick[name.slice(6)]) : name.startsWith("inside_") ? baked(name) : plain(0xff00ff, 1);
}

function leaves(map) {
  const material = new THREE.MeshStandardMaterial({ map, alphaTest: 0.42, side: THREE.DoubleSide, roughness: 0.8, color: 0x9fa67e });
  material.onBeforeCompile = shader => {
    // Their normals point out of the crown on both sides of a card. Light also comes through them from behind.
    shader.fragmentShader = shader.fragmentShader
      .replace("#include <normal_fragment_begin>", "float faceDirection = 1.0; vec3 normal = normalize(vNormal); vec3 nonPerturbedNormal = normal;")
      .replace("#include <opaque_fragment>", "outgoingLight += diffuseColor.rgb * vec3(0.14, 0.17, 0.05);\n#include <opaque_fragment>");
  };
  return material;
}
