"""What stands on the sidewalk and is painted on the road. Trees are where the city says, and so are hydrants, but moved to the curb where the
city has them in the middle of the sidewalk. The rest is invented."""
import math
import random

import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon

from .area import to_local
from .mesh import CURB, lay

PAINT = 0.012  # metres above the road
ASIDE = 0.75  # metres that everything stays away from the lines that the walker follows


def crossings(middle, street, curbs):
    """Where side streets cross: [(first, last)] as distances along the middle of the street."""
    line, found = LineString(middle), []
    sides = [LineString(c) for c in curbs]
    for s in np.arange(0, line.length, 0.5):
        here, ahead = (np.array(line.interpolate(d).coords[0]) for d in (s, s + 0.5))
        way = (ahead - here) / (np.hypot(*(ahead - here)) or 1)
        across = np.array([way[1], -way[0]])
        # 3.5 m behind both curbs is road only where a street comes in
        open_ = all(shapely.contains_xy(street, *(here + across * sign * (side.distance(Point(here)) + 3.5))) for sign, side in zip((-1, 1), sides))
        if open_ and found and s - found[-1][1] <= 2:
            found[-1][1] = s
        elif open_:
            found.append([s, s])
    return [(a, b) for a, b in found if b - a > 4]


class Along:
    """Places by distance along a line, and metres to the right of it."""

    def __init__(self, points):
        self.line = LineString(points)

    def at(self, s, right=0.0):
        a, b = (np.array(self.line.interpolate(max(0, min(self.line.length, d))).coords[0]) for d in (s - 1, s + 1))
        way = (b - a) / np.hypot(*(b - a))
        here = np.array(self.line.interpolate(s).coords[0])
        return here + np.array([way[1], -way[0]]) * right

    def bar(self, s0, s1, r0, r1):
        """A four-cornered shape between two distances and two offsets."""
        return Polygon([self.at(s0, r0), self.at(s0, r1), self.at(s1, r1), self.at(s1, r0)])


def paint(scene, walks, street, ground):
    """Crosswalks, stop lines and lanes on the whole walk."""
    way = Along(walks["street"])
    curbs = [LineString(walks[name + " curb"]) for name in ("west", "east")]
    half = lambda s: [c.distance(Point(way.at(s))) for c in curbs]
    bars, found = [], crossings(walks["street"], street, [walks["west curb"], walks["east curb"]])
    for first, last in found:
        for s0, s1 in ((first - 4.0, first - 1.0), (last + 1.0, last + 4.0)):
            west, east = half((s0 + s1) / 2)
            bars += [way.bar(s0, s1, r, r + 0.5) for r in np.arange(-west + 0.5, east - 0.6, 1.05)]
        west, east = half(last + 6)
        bars.append(way.bar(last + 5.2, last + 5.6, -west + 0.3, east - 0.3))  # traffic comes from the north
        for side, (edge, sign) in enumerate(((half(first - 3)[0], -1), (half(first - 3)[1], 1))):  # over the side street
            bars += [way.bar(s, s + 0.5, sign * (edge + 0.9), sign * (edge + 3.9)) for s in np.arange(first + 0.7, last - 0.9, 1.05)]
    grid = np.arange(0, way.line.length, 2.0)
    reach = 8  # an edge line follows the curb, but not its every step
    sides = [np.convolve(np.pad(d, reach, mode="edge"), np.ones(2 * reach + 1) / (2 * reach + 1), "valid") for d in np.array([half(s) for s in grid]).T]
    def line(s0, s1, offset, wide):
        bars.append(LineString([way.at(s, offset(s)) for s in np.linspace(s0, s1, max(2, round(s1 - s0) + 1))]).buffer(wide / 2, cap_style="flat", join_style="mitre"))
    ends = [2.0] + [e for first, last in found for e in (first - 6, last + 8)] + [way.line.length - 2]
    for s0, s1 in zip(ends[::2], ends[1::2]):
        if s1 - s0 > 1:
            line(s0, s1, lambda s: -np.interp(s, grid, sides[0]) + 2.4, 0.1)
            line(s0, s1, lambda s: np.interp(s, grid, sides[1]) - 2.4, 0.1)
            for s in np.arange(s0, s1 - 3, 9.0):
                line(s, s + 3, lambda s: 0.0, 0.12)
    lay(scene.mesh("marking"), shapely.union_all(bars).intersection(street), ground, PAINT)
    return found


def furnish(scene, walks, street, buildings, ground, trees, hydrants, found, zone):
    """zone: the area whose trees, hydrants and roofs are worth showing."""
    edge, walls = street.boundary, shapely.union_all([b.outline for b in buildings])
    shapely.prepare(street), shapely.prepare(walls), shapely.prepare(zone)
    paths = [LineString(walks[name]) for name in ("west", "street", "east") if name in walks]
    taken = []

    def put(part, place, scale=1.0, room=0.5, lift=0.0, look=-1):
        """Stands something on the sidewalk, turned to the road. Not if something else is there already."""
        here = Point(place)
        if shapely.contains_xy(street, *place) or shapely.contains_xy(walls, *place) or any(here.distance(p) < room + r for p, r in taken) \
                or any(here.distance(path) < ASIDE for path in paths):
            return False
        curb = np.array(edge.interpolate(edge.project(here)).coords[0]) - place
        yaw = math.atan2(curb[0], -curb[1])
        scene.place(part, *place, float(ground.at([place])[0]) + CURB + lift, yaw, (scale,) * 3, look)
        taken.append((here, room))
        return True

    for tree in trees:
        if tree.get("tpstructure") != "Full" or tree.get("tpcondition") == "Dead" or not tree.get("location"):
            continue
        place = to_local([tree["location"]["coordinates"]])[0]
        if not shapely.contains_xy(zone, *place):
            continue
        rng = random.Random(tree["objectid"])
        inches = float(tree.get("dbh") or 4)
        if put("pit", place, 1.0, 0.9):
            size = min(1.35, 0.62 + 0.055 * inches)
            scene.place(rng.choice(["tree_a", "tree_b", "tree_c"]), *place, float(ground.at([place])[0]) + CURB, rng.uniform(0, 2 * math.pi), (size, size, size * rng.uniform(0.92, 1.1)))
    for feature in hydrants:
        place = to_local([feature["geometry"]["coordinates"][:2]])[0]
        if shapely.contains_xy(zone, *place):
            curb = np.array(edge.interpolate(edge.project(Point(place))).coords[0])
            away = np.hypot(*(place - curb))
            put("hydrant", curb + (place - curb) / away * 0.6 if away > 0.9 else place)

    way, rng = Along(walks["street"]), random.Random("furniture")
    for name, sign, shift in (("west", -1, 0), ("east", 1, 17)):
        curb = Along(walks[name + " curb"])
        stand = lambda s, back: curb.at(s, sign * back)
        for first, last in found:
            for s, turn in ((first - 1.2, 1), (last + 1.2, -1)):
                here = curb.line.project(Point(way.at(s)))
                put("signal", stand(here, 0.75), room=0.6)
                put("bin", stand(here - turn * 2.6, 0.8), room=0.4)
        for s in np.arange(8 + shift, curb.line.length - 4, 34):
            any(put("lamp", stand(s + d, 0.6), room=1.2) for d in (0, 2, -2, 4, -4))
        for s in np.arange(5, curb.line.length - 4, 11):
            part = rng.choice(["rack", "rack", "rack", "bin", "mailbox", None])
            if part:
                put(part, stand(s + rng.uniform(-3, 3), 0.75), room=0.7)
    for s in np.arange(15, way.line.length, 27):
        place = way.at(s + rng.uniform(-6, 6), rng.uniform(-2.5, 2.5))
        scene.place("manhole", *place, float(ground.at([place])[0]), 0)

    for building in buildings:
        chance = random.Random(building.id + " roof")
        middle = building.outline.representative_point()
        if building.height > 20 and building.outline.area > 120 and zone.contains(middle) and chance.random() < 0.45:
            scene.place("tank", middle.x, middle.y, building.ground + building.height, chance.uniform(0, 3))
