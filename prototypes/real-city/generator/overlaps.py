"""Finds places where two surfaces of different looks lie in the same plane, which flicker as the viewer moves: uv run overlaps.py [--within 0.003]

Reads the finished city (web/city), with every part of the kit in its place. Only faces turned the same way count, as the viewer does not draw backs."""
import argparse
from collections import Counter
import json
from pathlib import Path
import struct
import sys

import numpy as np
import shapely

HERE = Path(__file__).resolve().parent.parent
TINTED = {"paint", "frame", "cloth", "board", "door", "stone", "iron"}  # as in web/city.js
LARGEST = 0.005  # square metres. Smaller ones are not noticed from the sidewalk
DECALS = ("marking", "sign_", "glass_", "leaves", "core")  # drawn with an offset of their own, or not at all


def read(file):
    """All triangles of a .glb as {node: {material: (n, 3, 3)}}, with x east or right, y north or into the wall, and z up."""
    data = file.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    about, start = json.loads(data[20:20 + size]), 28 + size
    def numbers(n):
        part = about["accessors"][n]
        view = about["bufferViews"][part["bufferView"]]
        kind = {5126: "<f4", 5125: "<u4", 5123: "<u2", 5121: "u1"}[part["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[part["type"]]
        return np.frombuffer(data, kind, part["count"] * wide, start + view.get("byteOffset", 0) + part.get("byteOffset", 0)).reshape(-1, wide)
    found = {}
    for node in about["nodes"]:
        if "mesh" not in node:
            continue
        pieces = found.setdefault(node["name"], {})
        for piece in about["meshes"][node["mesh"]]["primitives"]:
            corners = numbers(piece["attributes"]["POSITION"]).astype(float)
            if "indices" in piece:
                corners = corners[numbers(piece["indices"]).ravel()]
            name = about["materials"][piece["material"]]["name"] if "material" in piece else node["name"]
            pieces[name] = np.stack([corners[:, 0], -corners[:, 2], corners[:, 1]], axis=1).reshape(-1, 3, 3)
    return found


def gather(folder):
    """Every triangle near the finished block, with the look and the maker of each."""
    about = json.loads((folder / "city.json").read_text("utf8"))
    city, kit = read(folder / "city.glb"), read(folder / "kit.glb")
    shapes, looks, makers = [], [], []
    def take(corners, look, maker):
        shapes.append(corners)
        looks.extend([look] * len(corners))
        makers.extend([maker] * len(corners))
    for name, pieces in city.items():
        if not name.startswith((*DECALS, "far")):
            take(np.concatenate([*pieces.values()]), name, name)
    for part, places in about["parts"].items():
        if part.startswith("inside_"):
            continue
        for name, corners in kit[part].items():
            if name.startswith(DECALS) or name == "glass":
                continue
            for x, y, z, yaw, wide, deep, tall, look in places:
                c, s = np.cos(yaw), np.sin(yaw)
                p = corners * (wide, deep, tall)
                tint = about["looks"][look].get(name, "").replace("#", "-") if look >= 0 and name in TINTED else ""  # as the generator names its own
                take(np.stack([p[..., 0] * c - p[..., 1] * s + x, p[..., 0] * s + p[..., 1] * c + y, p[..., 2] + z], axis=2), name + tint, part)
    shapes = np.concatenate(shapes)
    middle = shapes.mean(axis=1)
    line = shapely.LineString(about["block"])
    near = shapely.dwithin(line, shapely.points(middle[:, :2]), 75)
    return shapes[near], np.array(looks)[near], np.array(makers)[near]


def overlaps(shapes, looks, makers, within=0.003, least=0.001):
    """Pairs in one plane that cover each other: [(area, maker and look of both, place)]."""
    flat = np.cross(shapes[:, 1] - shapes[:, 0], shapes[:, 2] - shapes[:, 0])
    size = np.linalg.norm(flat, axis=1)
    keep = size > 2 * least
    shapes, looks, makers, normal = shapes[keep], looks[keep], makers[keep], flat[keep] / size[keep][:, None]
    # Planes are compared at the corner itself, as rounding a normal moves a plane that is far from the origin.
    _, group = np.unique(np.round(normal, 2) + 0.0, axis=0, return_inverse=True)
    group, found = group.ravel(), []
    order = np.argsort(group, kind="stable")
    for members in np.split(order, np.flatnonzero(np.diff(group[order])) + 1):
        if len(members) < 2:
            continue
        n = normal[members].mean(axis=0)
        n /= np.linalg.norm(n)
        a = np.cross(n, (0, 0, 1.0) if abs(n[2]) < 0.9 else (1.0, 0, 0))
        a /= np.linalg.norm(a)
        b, origin = np.cross(n, a), shapes[members[0], 0]
        local = shapes[members] - origin
        depth, ranks = (local @ n).mean(axis=1), None
        outlines = shapely.polygons(np.stack([local @ a, local @ b], axis=2))
        # Sorted by depth, and then only those in reach of each other are compared.
        slots = np.floor(depth / 0.05).astype(int)
        for slot in np.unique(slots):
            some = np.flatnonzero((slots == slot) | ((slots == slot + 1) & (depth < (slot + 1) * 0.05 + within)))
            if len({*looks[members[some]]}) < 2:
                continue
            i, j = shapely.STRtree(outlines[some]).query(outlines[some], predicate="intersects")
            i, j = some[i], some[j]
            first = (i < j) & (np.abs(depth[i] - depth[j]) < within) & (looks[members[i]] != looks[members[j]]) & ((slots[i] == slot) | (slots[j] == slot))
            i, j = i[first], j[first]
            area = shapely.area(shapely.intersection(outlines[i], outlines[j]))
            for k in np.flatnonzero(area > least):
                one, two = members[i[k]], members[j[k]]
                both = shapely.intersection(outlines[i[k]], outlines[j[k]]).representative_point()
                place = origin + both.x * a + both.y * b + max(depth[i[k]], depth[j[k]]) * n
                found.append((float(area[k]), *sorted([(str(makers[one]), str(looks[one])), (str(makers[two]), str(looks[two]))]), place, n))
    return found


def visible(found, shapes, deep=0.6):
    """Leaves out what nobody sees: inside a solid, where the first thing met on the way out is the back of a face, and in cracks between buildings."""
    flat = np.cross(shapes[:, 1] - shapes[:, 0], shapes[:, 2] - shapes[:, 0])
    low, high, kept = shapes.min(axis=1), shapes.max(axis=1), []
    for one in found:
        place, way = one[3] + one[4] * 0.004, one[4]
        end = place + way * deep
        near = np.flatnonzero((low <= np.maximum(place, end) + 1e-6).all(axis=1) & (high >= np.minimum(place, end) - 1e-6).all(axis=1))
        a, b, c = shapes[near].transpose(1, 0, 2)
        across = flat[near] @ way
        straight = np.abs(across) > 1e-9
        a, b, c, across, normal = a[straight], b[straight], c[straight], across[straight], flat[near][straight]
        far = np.einsum("ij,ij->i", a - place, normal) / across
        hit = place + far[:, None] * way
        inside = (far > 0) & (far < deep)
        for p, q in ((a, b), (b, c), (c, a)):
            inside &= np.einsum("ij,ij->i", np.cross(q - p, hit - p), normal) >= 0
        if not inside.any() or across[inside][far[inside].argmin()] < 0 and far[inside].min() > 0.05:
            kept.append(one)
    return kept


def main():
    options = argparse.ArgumentParser()
    options.add_argument("--within", type=float, default=0.003, help="metres between the planes")
    options.add_argument("--city", type=Path, default=HERE / "web" / "city")
    options = options.parse_args()
    everything = gather(options.city)
    found = visible(overlaps(*everything, options.within), everything[0])
    short = lambda name: name.split("-")[0].split("#")[0]
    count, area, place, ways = Counter(), Counter(), {}, {}
    for size, one, two, where, way in found:
        side = "level" if abs(way[2]) > 0.7 else "upright"
        kind = side + " " + " / ".join(sorted({f"{short(one[0])}:{short(one[1])}", f"{short(two[0])}:{short(two[1])}"}))
        count[kind] += 1
        area[kind] += size
        ways[kind] = way.round(2).tolist()
        place[kind] = where.round(1).tolist()
    for kind, total in area.most_common(60):
        print(f"{total:8.2f} m2 {count[kind]:6} x  {kind}  near {place[kind]}, facing {ways[kind]}")
    print(f"{len(found)} overlaps, {sum(area.values()):.1f} m2")
    sys.exit(any(one[0] > LARGEST for one in found))


if __name__ == "__main__":
    main()
