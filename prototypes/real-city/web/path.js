// The walk as distances in metres. Nothing here knows about the 3D scene, so that it can be tested in Node.
export class Path {
  /** points: [x east, y north, z up] in metres. */
  constructor(points) {
    if (!(points?.length >= 2) || points.some(p => p.length !== 3 || !p.every(Number.isFinite))) throw new Error("The walk is damaged.");
    this.points = points;
    this.marks = [0]; // the distance at each point, measured on the map
    for (let i = 1; i < points.length; i++)
      this.marks.push(this.marks[i - 1] + Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]));
    this.length = this.marks.at(-1);
    if (!(this.length > 1)) throw new Error("The walk is too short.");
  }

  /** [x, y, z] at a distance along the walk. Before the start and after the end it goes straight on, at the same height. */
  at(s) {
    let low = 0, high = this.points.length - 2;
    while (low < high) {
      const middle = (low + high + 1) >> 1;
      if (this.marks[middle] <= s) low = middle; else high = middle - 1;
    }
    const [a, b] = [this.points[low], this.points[low + 1]];
    const t = (s - this.marks[low]) / (this.marks[low + 1] - this.marks[low] || 1);
    const level = Math.max(0, Math.min(1, t));
    return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * level];
  }

  /** The distance along the walk that is nearest to a place, to change sides without starting again. */
  nearest([x, y]) {
    let best = 0, least = Infinity;
    for (let i = 0; i < this.points.length - 1; i++) {
      const [a, b] = [this.points[i], this.points[i + 1]], [dx, dy] = [b[0] - a[0], b[1] - a[1]];
      const t = Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / (dx * dx + dy * dy || 1)));
      const far = Math.hypot(a[0] + dx * t - x, a[1] + dy * t - y);
      if (far < least) [best, least] = [this.marks[i] + t * (this.marks[i + 1] - this.marks[i]), far];
    }
    return best;
  }
}

/** How fast to move: 0 unless there is a fresh reading. times are in ms. */
export function beltSpeed(reading, receivedAt, now) {
  if (!reading || reading.stale || now - receivedAt > 2000) return 0;
  return Number.isFinite(reading.speed_mps) ? Math.max(0, reading.speed_mps) : 0;
}

/** Distance on the belt since the page opened, from the treadmill's own counter, whatever the scenery does. */
export class Odometer {
  metres = 0;
  #count = null;
  #at = null;

  /** Call for every reading. now is in ms. */
  read(reading, now) {
    const count = Number.isFinite(reading.distance_m) ? reading.distance_m : null;
    if (count == null) { // no counter: speed times time
      if (this.#at != null) this.metres += beltSpeed(reading, now, now) * Math.min(2, (now - this.#at) / 1000);
    } else if (this.#count != null && count > this.#count) this.metres += count - this.#count;
    this.#count = count; // it goes back to 0 with a new session of the treadmill
    this.#at = now;
  }
}
