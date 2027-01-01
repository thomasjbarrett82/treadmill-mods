// Draws the scene with soft shadow in corners and under ledges, which sunlight and sky alone leave out.
import * as THREE from "three";
import { GTAOPass } from "three/addons/postprocessing/GTAOPass.js";
import { OutputPass } from "three/addons/postprocessing/OutputPass.js";
import { SMAAPass } from "three/addons/postprocessing/SMAAPass.js";

export function makeDrawing(renderer, scene, camera) {
  // The picture's own depth is used, not a second drawing, so that leaves keep their shape and glass stays clear.
  const depthTexture = new THREE.DepthTexture(1, 1, THREE.UnsignedIntType);
  const drawn = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, samples: 4, depthTexture });
  const shaded = new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, depthBuffer: false });
  const corners = new GTAOPass(scene, camera, 1, 1);
  corners.setGBuffer(depthTexture); // not in the constructor: three.js 0.180 fails there
  corners.updateGtaoMaterial({ radius: 0.7, distanceExponent: 1.4, thickness: 0.35, scale: 1.1, samples: 24, screenSpaceRadius: false });
  corners.updatePdMaterial({ lumaPhi: 10, depthPhi: 0.5, normalPhi: 2, radius: 8, radiusExponent: 1, rings: 3, samples: 24 });
  const output = new OutputPass();
  // Edges are smoothed once more after the colours are final: sunlit paint against black iron is too bright a step for the first smoothing.
  const finished = new THREE.WebGLRenderTarget(1, 1, { depthBuffer: false });
  const edges = new SMAAPass();
  edges.renderToScreen = true;
  const size = new THREE.Vector2();
  return {
    draw() {
      renderer.getDrawingBufferSize(size);
      if (size.x !== drawn.width || size.y !== drawn.height) {
        drawn.setSize(size.x, size.y);
        for (const part of [shaded, corners, finished, edges]) part.setSize(size.x, size.y);
      }
      renderer.setRenderTarget(drawn);
      renderer.render(scene, camera);
      corners.render(renderer, shaded, drawn);
      output.render(renderer, finished, shaded);
      edges.render(renderer, null, finished);
    },
  };
}
