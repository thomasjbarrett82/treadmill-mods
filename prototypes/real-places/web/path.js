// The route as distances in metres. Nothing here knows about the map, so that it can be tested in Node.
const Radius = 6371008.8, Rad = Math.PI / 180;
const Step = 5, Smooth = 4; // metres between points; points averaged on each side, so that corners are curves

export class Path {
  /** points: [longitude, latitude] in degrees. */
  constructor(points) {
    if (points.length < 2) throw new Error("The route needs at least two points.");
    if (points.some(p => !p.slice(0, 2).every(Number.isFinite) || Math.abs(p[0]) > 180 || Math.abs(p[1]) > 89))
      throw new Error("The route has a point that is not on Earth.");
    const [lon0, lat0] = points[0];
    const east = Radius * Rad * Math.cos(lat0 * Rad), north = Radius * Rad;
    this.toMetres = ([lon, lat]) => [(lon - lon0) * east, (lat - lat0) * north];
    this.toDegrees = ([x, y]) => [lon0 + x / east, lat0 + y / north];
    const even = resample(points.map(this.toMetres), Step);
    if (even.length < 2) throw new Error("The route is too short.");
    this.points = resample(even.map((_, i) => average(even, i)), Step);
    this.length = (this.points.length - 1) * Step;
  }

  /** [x, y] in metres at a distance along the route. Before the start and after the end it goes straight on. */
  at(s) {
    const i = Math.max(0, Math.min(this.points.length - 2, Math.floor(s / Step))), t = s / Step - i;
    const [a, b] = [this.points[i], this.points[i + 1]];
    return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t];
  }
}

function average(points, i) {
  const n = Math.min(Smooth, i, points.length - 1 - i); // the ends stay where they are
  const near = points.slice(i - n, i + n + 1);
  return [0, 1].map(k => near.reduce((sum, p) => sum + p[k], 0) / near.length);
}

function resample(points, step) {
  const result = [points[0]];
  let left = step;
  for (let i = 1; i < points.length; i++) {
    let a = points[i - 1];
    const b = points[i];
    for (let d = Math.hypot(b[0] - a[0], b[1] - a[1]); d >= left; d = Math.hypot(b[0] - a[0], b[1] - a[1])) {
      a = [a[0] + (b[0] - a[0]) * left / d, a[1] + (b[1] - a[1]) * left / d];
      result.push(a);
      left = step;
    }
    left -= Math.hypot(b[0] - a[0], b[1] - a[1]);
  }
  return result;
}

/** Ground height along the route, from samples that also hit trees, cars and awnings. */
export class Ground {
  static Spacing = 10;
  static Near = 4; // samples on each side
  samples = []; // by index; null if nothing was found there

  /** A low one of the heights around each point, and then a blend, so that the camera does not bob. */
  at(s) {
    const i = Math.floor(s / Ground.Spacing), t = s / Ground.Spacing - i;
    const [a, b] = [this.#low(i), this.#low(i + 1)];
    return a == null ? b : b == null ? a : a + (b - a) * t;
  }

  #low(i) {
    const near = this.samples.slice(Math.max(0, i - Ground.Near), Math.max(0, i + Ground.Near + 1)).filter(Number.isFinite).sort((a, b) => a - b);
    return near.length ? near[Math.floor((near.length - 1) * 0.3)] : null;
  }
}

/** How fast to move: 0 unless there is a fresh reading. times are in ms. */
export function beltSpeed(reading, receivedAt, now) {
  if (!reading || reading.stale || now - receivedAt > 2000) return 0;
  return Number.isFinite(reading.speed_mps) ? Math.max(0, reading.speed_mps) : 0;
}
