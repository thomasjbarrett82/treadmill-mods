"""The walk: the middle of the street and both sidewalks, measured between the walls and curbs."""
import numpy as np
import shapely
from shapely.geometry import LineString

STEP = 4.0
SIDE = 30.0  # how far to look for a wall on each side


def resample(points, step=STEP):
    line = LineString(points)
    count = max(2, round(line.length / step) + 1)
    return np.array([line.interpolate(t, normalized=True).coords[0][:2] for t in np.linspace(0, 1, count)])


def walks(drawn, street, buildings):
    """Returns {"street": points, "west": points, "east": points} along a hand-drawn line that runs north."""
    line = resample(drawn)
    along = np.gradient(line, axis=0)
    along /= np.hypot(along[:, 0], along[:, 1])[:, None]
    right = np.column_stack([along[:, 1], -along[:, 0]])
    blocks = shapely.union_all([b.outline for b in buildings])
    shapely.prepare(blocks)
    offsets = {}
    for name, side in (("west", -1), ("east", 1)):
        walls, curbs = np.full(len(line), np.nan), np.full(len(line), np.nan)
        for n, place in enumerate(line):
            ray = LineString([place, place + right[n] * side * SIDE])
            hit = ray.intersection(blocks)
            if hit.is_empty:
                continue  # a side street
            wall = shapely.Point(place).distance(hit)
            paved = ray.intersection(street)
            curb = max((p for g in getattr(paved, "geoms", [paved]) for p in [shapely.Point(place).distance(shapely.Point(g.coords[-1]))]), default=0) \
                if not paved.is_empty else 0
            if curb < wall - 1:
                walls[n], curbs[n] = wall, curb
        offsets[name] = side * _smooth(_fill(walls)), side * _smooth(_fill(curbs))
    middle = (offsets["west"][1] + offsets["east"][1]) / 2
    result = {"street": line + right * middle[:, None]}
    for name, (wall, curb) in offsets.items():
        # Nearer the wall than the curb, where the trees, lamps and hydrants are.
        result[name] = line + right * (wall + (curb - wall) * 0.42)[:, None]
    return {name: resample(points) for name, points in result.items()}


def _fill(values):
    known = np.flatnonzero(np.isfinite(values))
    if not len(known):
        raise ValueError("There are no walls along the route.")
    return np.interp(np.arange(len(values)), known, values[known])


def _smooth(values, reach=5):
    """First the middle one of the values nearby, which drops recesses, then their average."""
    near = lambda a, f: np.array([f(a[max(0, n - reach):n + reach + 1]) for n in range(len(a))])
    return near(near(values, np.median), np.mean)
