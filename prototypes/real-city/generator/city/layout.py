"""Turns the downloaded data into clean shapes in local metres. Knows nothing about façades or file formats."""
from dataclasses import dataclass, field
import json

import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon, shape
from shapely.geometry.polygon import orient

from .area import FOOT, to_local

SMALLEST = 12.0  # m2; anything less is a shed or a mistake
STOREY = 3.8  # metres, for buildings whose height is unknown
JAG = 0.3  # metres; smaller steps in a wall are left out


@dataclass
class Wall:
    """A straight piece of outer wall. Seen from the street it runs from left (a) to right (b)."""
    a: tuple
    b: tuple
    street: bool

    @property
    def length(self):
        return float(np.hypot(self.b[0] - self.a[0], self.b[1] - self.a[1]))


@dataclass
class Building:
    id: str
    outline: Polygon
    height: float
    year: int | None = None
    floors: float | None = None
    kind: str = ""
    address: str = ""
    ground: float = 0.0  # height above the sea of the lowest ground around it
    walls: list = field(default_factory=list)


def local(geometry):
    return shapely.transform(geometry, to_local)


def polygons(geometry):
    """All polygons in a geometry of any type."""
    if geometry.geom_type == "Polygon":
        return [] if geometry.is_empty else [geometry]
    return [p for part in getattr(geometry, "geoms", []) for p in polygons(part)]


def clean(geometry):
    """A footprint as one simple polygon that runs anticlockwise, or None if there is nothing useful in it."""
    parts = polygons(shapely.make_valid(geometry))
    # Opening it removes spikes and slivers, which would become paper-thin walls.
    parts = [p for part in parts for p in polygons(part.buffer(-0.2, join_style="mitre").buffer(0.2, join_style="mitre"))]
    if not parts:
        return None
    largest = max(parts, key=lambda p: p.area)
    simple = largest.simplify(JAG)
    simple = Polygon(simple.exterior, [h for h in simple.interiors if Polygon(h).area >= SMALLEST])
    return orient(simple) if simple.is_valid and simple.area >= SMALLEST else None


def _number(value):
    """A number above 0, or None: the data uses both 0 and nothing for unknown."""
    try:
        return float(value) if float(value) > 0 else None
    except (TypeError, ValueError):
        return None


def read_buildings(footprints, lots):
    """Joins the footprints with their tax lots, and removes overlaps."""
    lots = {str(lot["bbl"]).split(".")[0]: lot for lot in lots}
    found = []
    for feature in footprints:
        facts = feature["properties"]
        outline = clean(local(shape(feature["geometry"]))) if feature.get("geometry") else None
        if outline is None:
            continue
        lot = lots.get(facts.get("mappluto_bbl") or "", {})
        floors = _number(lot.get("numfloors"))
        if (_number(lot.get("numbldgs")) or 1) > 1:
            floors = None  # it may be that of another building on the lot
        height = _number(facts.get("height_roof"))
        height = height * FOOT if height else (floors or 2) * STOREY
        year = _number(facts.get("construction_year")) or _number(lot.get("yearbuilt"))
        found.append(Building(str(facts["bin"]) + "-" + str(facts["doitt_id"]), outline, height, int(year) if year else None, floors,
                              lot.get("bldgclass") or "", lot.get("address") or ""))
    return _without_overlaps(found)


def _without_overlaps(buildings):
    """Where two footprints overlap, the lower building gives way."""
    buildings = sorted(buildings, key=lambda b: (-b.height, b.id))
    tree = shapely.STRtree([b.outline for b in buildings])
    kept = []
    for n, building in enumerate(buildings):
        higher = [buildings[i].outline for i in tree.query(building.outline, predicate="intersects") if i < n]
        overlap = building.outline.intersection(shapely.union_all(higher)).area if higher else 0
        if overlap > 0.5:
            outline = clean(building.outline.difference(shapely.union_all(higher)))
            if outline is None:
                continue
            building.outline = outline
        kept.append(building)
    return kept


def find_walls(buildings, street, reach=14.0):
    """Gives each building its outer walls. A wall is a street wall if the street is near, with nothing in between."""
    outlines = [b.outline for b in buildings]
    tree = shapely.STRtree(outlines)
    shapely.prepare(street)
    for n, building in enumerate(buildings):
        building.walls = []
        near = [outlines[i] for i in tree.query(building.outline.buffer(reach + 1)) if i != n]
        others = shapely.union_all(near)
        for ring in [building.outline.exterior, *building.outline.interiors]:
            # The outline runs anticlockwise with the building on its left, so from outside each edge runs left to right.
            points = np.array(ring.coords)
            for a, b in zip(points[:-1], points[1:]):
                for start, end in _free_parts(a, b, others):
                    building.walls.append(Wall(tuple(start), tuple(end), _faces(start, end, street, others, building.outline, reach)))


def _free_parts(a, b, others):
    """The pieces of an edge that no neighbour touches."""
    length = np.hypot(*(b - a))
    if length < 0.05:
        return []
    along = (b - a) / length
    outward = np.array([along[1], -along[0]])
    # Neighbours are seldom exactly against each other, so look a little way out.
    probe = LineString([a + outward * 0.5, b + outward * 0.5]).difference(others)
    parts = []
    for line in getattr(probe, "geoms", [probe]):
        if line.is_empty:
            continue
        ends = [float(np.dot(np.array(p) - a, along)) for p in (line.coords[0], line.coords[-1])]
        if ends[1] - ends[0] > 0.3:
            parts.append((a + along * ends[0], a + along * ends[1]))
    return parts


def _faces(a, b, street, others, own, reach):
    """Looks straight out from several places along the wall."""
    length = np.hypot(*(b - a))
    outward = np.array([b[1] - a[1], a[0] - b[0]]) / length
    seen = 0
    for t in (0.2, 0.5, 0.8):
        foot = a + (b - a) * t
        sight = LineString([foot + outward * 0.1, foot + outward * reach])
        hit = sight.intersection(street)
        if hit.is_empty:
            continue
        clear = LineString([foot + outward * 0.1, foot + outward * max(0.2, Point(foot).distance(hit))])
        seen += not clear.intersects(others) and not clear.intersects(own)
    return seen >= 2


def front_walls(building, line, shortest=2.0):
    """The building's street walls as [(wall, main, (corner at its left, at its right))]. Main are those along the walked line. A corner is 0 if there is none,
    and otherwise the tangent of half its turn, which is 1 if it is square."""
    line = LineString(line)
    walls = [w for w in building.walls if w.street and w.length >= shortest]
    def main(wall):
        middle = (np.array(wall.a) + wall.b) / 2
        s = line.project(Point(middle))
        ahead = np.subtract(line.interpolate(s + 1).coords[0], line.interpolate(s - 1).coords[0])
        along = np.subtract(wall.b, wall.a)
        return abs(np.dot(ahead, along)) > 0.9 * np.hypot(*ahead) * np.hypot(*along) and line.distance(Point(middle)) < 25
    meets = lambda p, q: np.hypot(p[0] - q[0], p[1] - q[1]) < 0.6
    way = lambda w: np.arctan2(w.b[1] - w.a[1], w.b[0] - w.a[0])
    def turn(before, after):
        angle = (way(after) - way(before) + np.pi) % (2 * np.pi) - np.pi  # to the left round an outer corner
        return float(np.tan(min(max(angle, 0), 0.65 * np.pi) / 2))
    return [(w, bool(main(w)), (max((turn(o, w) for o in walls if o is not w and meets(w.a, o.b)), default=0),
                                max((turn(w, o) for o in walls if o is not w and meets(w.b, o.a)), default=0))) for w in walls]


def read_street(roads, area):
    """The road surface in the area. What is not road is sidewalk, block or square, one curb higher."""
    surface = shapely.union_all([shapely.make_valid(local(shape(f["geometry"]))) for f in roads if f.get("geometry")])
    surface = surface.buffer(0.05).buffer(-0.05).simplify(0.05)  # closes hairline gaps between the pieces
    return shapely.make_valid(surface.intersection(area))


def read_heights(points):
    """Places and heights of the ground at street centres. The same data also has the heights of roofs."""
    spots = [f for f in points if str(f["properties"].get("sub_code")) == "300000" and f.get("geometry")]
    return to_local([f["geometry"]["coordinates"][:2] for f in spots]), np.array([float(f["properties"]["elevation"]) * FOOT for f in spots])


def load(cache, name):
    data = json.loads((cache / f"{name}.json").read_text("utf8"))
    return data["features"] if isinstance(data, dict) else data
