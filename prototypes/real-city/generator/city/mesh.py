"""Triangles for the ground and for plain walls."""
import numpy as np
import shapely

CURB = 0.15  # metres from the road up to the sidewalk


class Mesh:
    """Collects flat-shaded triangles. uv is in metres, so that materials keep their real size."""

    def __init__(self):
        self._parts = []

    def add(self, corners, normals, uv):
        """corners: (n, 3, 3), normals: (n, 3) or (n, 3, 3), uv: (n, 3, 2)."""
        corners = np.asarray(corners, float)
        if len(corners):
            normals = np.asarray(normals, float)
            if normals.ndim == 2:
                normals = np.repeat(normals[:, None], 3, axis=1)
            self._parts.append((corners.reshape(-1, 3), normals.reshape(-1, 3), np.asarray(uv, float).reshape(-1, 2)))

    def quad(self, p, uv):
        """Four corners, anticlockwise as seen from the front."""
        p, uv = np.asarray(p, float), np.asarray(uv, float)
        normal = np.cross(p[1] - p[0], p[3] - p[0])
        normal /= np.linalg.norm(normal) or 1
        self.add([p[[0, 1, 2]], p[[0, 2, 3]]], [normal, normal], [uv[[0, 1, 2]], uv[[0, 2, 3]]])

    def arrays(self):
        if not self._parts:
            return np.empty((0, 3)), np.empty((0, 3)), np.empty((0, 2))
        return tuple(np.concatenate([part[n] for part in self._parts]) for n in range(3))

    def __len__(self):
        return sum(len(part[0]) for part in self._parts) // 3


def triangulate(area):
    """The triangles of any polygon, also with holes, as an (n, 3, 2) array that runs anticlockwise."""
    flat = [g for g in shapely.get_parts(shapely.constrained_delaunay_triangles(area), return_index=False) if g.geom_type == "Polygon"]
    pieces = shapely.get_parts(np.array(flat, dtype=object))
    if not len(pieces):
        return np.empty((0, 3, 2))
    corners = shapely.get_coordinates(pieces).reshape(-1, 4, 2)[:, :3]
    (ax, ay), (bx, by) = (corners[:, 1] - corners[:, 0]).T, (corners[:, 2] - corners[:, 0]).T
    twice = ax * by - ay * bx
    corners[twice < 0] = corners[twice < 0][:, ::-1]
    return corners[np.abs(twice) > 1e-7]


def lay(mesh, area, terrain, above=0.0, turn=0.0):
    """Lays a flat shape on the terrain. turn rotates its picture, in radians anticlockwise."""
    if area.is_empty:
        return
    grain = np.array([[np.cos(turn), -np.sin(turn)], [np.sin(turn), np.cos(turn)]])
    cells = terrain.triangles()
    shapely.prepare(area)
    cells = cells[shapely.intersects(area, cells)]
    inside = shapely.contains_properly(area, cells)
    pieces = np.concatenate([cells[inside], shapely.intersection(cells[~inside], area)])
    for piece in pieces:
        for part in shapely.get_parts(piece):
            if part.geom_type != "Polygon" or part.area < 1e-6:
                continue
            flat = triangulate(part)
            z = terrain.at(flat).reshape(-1, 3, 1) + above
            corners = np.concatenate([flat, z], axis=2)
            normal = np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0])
            normal /= np.linalg.norm(normal, axis=1)[:, None]
            mesh.add(corners, normal, flat @ grain)


def curbs(mesh, street, area, terrain):
    """The upright sides of the curbs, which face the road."""
    edge = street.boundary.difference(area.boundary.buffer(0.01))
    grid = shapely.union_all(shapely.boundary(terrain.triangles()))
    shapely.prepare(street)
    for line in shapely.get_parts(shapely.node(shapely.union_all([edge, grid])).intersection(edge.buffer(1e-4))):
        if line.geom_type != "LineString" or line.length < 0.01:
            continue
        points = np.array(line.coords)
        for a, b in zip(points[:-1], points[1:]):
            d = b - a
            length = np.hypot(*d)
            if length < 0.01:
                continue
            road = np.array([d[1], -d[0]]) / length  # to the right, if that is where the road is
            if not shapely.contains_xy(street, *((a + b) / 2 + road * 0.03)):
                if not shapely.contains_xy(street, *((a + b) / 2 - road * 0.03)):
                    continue  # a grid line that only touches the curb
                a, b = b, a
            (za, zb) = terrain.at([a, b])
            mesh.quad([(*a, za), (*b, zb), (*b, zb + CURB), (*a, za + CURB)], [(0, 0), (length, 0), (length, CURB), (0, CURB)])


def box_building(walls, roofs, building, bottom, top, leave_out=()):
    """Plain walls all round, and a flat roof. leave_out: pieces of wall, as Wall, that something else is put in."""
    holes = [shapely.LineString([w.a, w.b]).buffer(0.02) for w in leave_out]
    for ring in [building.outline.exterior, *building.outline.interiors]:
        points, run = np.array(ring.coords), 0.0
        for a, b in zip(points[:-1], points[1:]):
            length = float(np.hypot(*(b - a)))
            whole = shapely.LineString([a, b])
            for hole in holes:
                whole = whole.difference(hole)
            for piece in getattr(whole, "geoms", [whole]):
                if piece.is_empty or piece.length < 0.03:
                    continue
                start, end = sorted((np.array(c) for c in (piece.coords[0], piece.coords[-1])), key=lambda c: np.hypot(*(c - a)))
                u, v = run + np.hypot(*(start - a)), run + np.hypot(*(end - a))
                walls.quad([(*start, bottom), (*end, bottom), (*end, top), (*start, top)], [(u, 0), (v, 0), (v, top - bottom), (u, top - bottom)])
            run += length
    flat = triangulate(building.outline)
    roofs.add(np.concatenate([flat, np.full((len(flat), 3, 1), top)], axis=2), np.tile([0.0, 0, 1], (len(flat), 1)), flat)


def core(mesh, outline, bottom, top, inset=0.5):
    """A closed box inside a building with fronts from the kit. It is not drawn, but keeps the sun from shining in at one window and out at another."""
    if top <= bottom:
        return
    for part in shapely.get_parts(outline.buffer(-inset, join_style="mitre")):
        flat = triangulate(part)
        for z in (bottom, top):
            mesh.add(np.concatenate([flat, np.full((len(flat), 3, 1), z)], axis=2), np.tile([0.0, 0, 1], (len(flat), 1)), flat)
        for ring in [part.exterior, *part.interiors]:
            points = np.array(ring.coords)
            for a, b in zip(points[:-1], points[1:]):
                mesh.quad([(*a, bottom), (*b, bottom), (*b, top), (*a, top)], [(0, 0), (1, 0), (1, 1), (0, 1)])
