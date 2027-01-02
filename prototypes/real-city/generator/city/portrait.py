"""Builds the front of a real building from its description in known.py: walls with openings of the right shape and number, mouldings, piers, cornice and shop.

Walls and mouldings are made here as triangles, since every front has its own sizes. Windows, columns, brackets and fire escapes are parts of the kit.
In this file a place on a front is (u, out, z): metres from its left end, towards the street, and above the sea."""
from dataclasses import dataclass, field, replace
import math
import random

import numpy as np
import shapely

from . import fronts
from .mesh import CURB, triangulate

SASH_WIDE, SASH_HIGH, REVEAL = 1.2, 2.4, 0.24
APART = 0.012  # metres between faces that would otherwise lie in one plane, and flicker: see overlaps.py
CURVE = 16  # steps in an arch

# Outlines of mouldings as (across, out): across is away from the opening for a surround, and upwards for a level one.
SURROUND = [(0, 0), (0, 0.05), (0.07, 0.05), (0.08, 0.08), (0.15, 0.08), (0.17, 0.11), (0.21, 0.11), (0.22, 0)]
ARCHIVOLT = [(0, 0), (0, 0.06), (0.08, 0.06), (0.09, 0.1), (0.17, 0.1), (0.19, 0.16), (0.25, 0.17), (0.27, 0)]
SILL = [(-0.14, 0), (-0.14, 0.07), (-0.1, 0.12), (0, 0.13), (0, 0)]
CAP = [(0, 0), (0, 0.05), (0.06, 0.08), (0.08, 0.15), (0.14, 0.2), (0.18, 0.21), (0.2, 0)]
BANDS = {  # they end at height 0, which is the floor line
    "string": [(-0.2, 0), (-0.2, 0.05), (-0.12, 0.07), (-0.1, 0.13), (-0.03, 0.15), (0, 0)],
    "belt": [(-0.5, 0), (-0.5, 0.07), (-0.44, 0.1), (-0.25, 0.1), (-0.23, 0.17), (-0.15, 0.19), (-0.13, 0.34), (-0.06, 0.37), (-0.03, 0.4), (0, 0)],
    "ledge": [(-0.3, 0), (-0.3, 0.1), (-0.18, 0.14), (-0.16, 0.45), (-0.05, 0.5), (0, 0)],
}


@dataclass
class Row:
    """One storey. Lengths are in metres, except tall, which is a share of the front's height next to the other storeys."""
    tall: float = 3.6
    foot: float = 0.5     # from the floor line to the windows
    top: float = 0.55     # from the windows to the next floor line
    head: str = "flat"    # flat, low (a slight arch), soft (rounded corners) or round
    sash: str = "sash_one"
    posts: str = ""       # parts between the windows of a group: column_round, column_flat or column_tall, which goes over this storey and the next
    ends: bool = True     # posts also at the ends of a group
    band: str = ""        # a moulding at the floor line
    hood: str = ""        # over each window: flat, gable, arch, surround, or key for just a keystone. Several may be given
    sill: bool = False
    rail: bool = False    # a balustrade at the foot of the windows
    panel: str = ""       # colour of a raised panel under each window
    wall: object = None   # a surface, or one for each group; otherwise the building's
    groups: tuple = ()
    share: tuple = ()
    pier: float | None = None
    gap: float | None = None
    piers: str | None = None


@dataclass
class Crown:
    tall: float = 1.3
    out: float = 0.75
    colour: str = ""      # otherwise that of the trim
    every: float = 1.2    # metres between brackets; 0 is none
    teeth: bool = True
    top: str = ""         # round or gable: a pediment in the middle. gables: one over each group
    posts: bool = False   # short pillars over the piers


@dataclass
class Shop:
    tall: float = 5.0     # with its fascia
    bays: str = "wdw"     # w a window, d a shop door, e the door to the floors above, s a shutter
    units: tuple = ()     # bays in each shop, if there are several
    kind: str = "clothes"
    colour: str = "#26282a"
    frame: str = "#202326"
    fascia: float = 0.95
    names: tuple = ()     # (text, where its middle is as a share of the width, height in metres)
    pale: bool = False    # dark letters, for a pale fascia
    cloth: str = ""       # awnings of this colour
    arches: str = ""      # a surface with a row of arches in front of the glass
    columns: bool = True
    pier: float = 0.4


@dataclass
class Known:
    name: str
    photos: tuple         # that it was modelled from
    rows: list
    wall: str = "stone-c8b99c"
    trim: str = "#c8b99c"
    frame: str = "#2a2c2c"
    groups: tuple = (3,)  # windows between one pier and the next
    share: tuple = ()     # how wide each group is, if not by its number of windows
    pier: float = 0.9
    gap: float = 0.6
    piers: str = ""       # how piers look: strip, quoins, courses, or ears (quoins along the windows)
    pier_colour: str = ""
    post_colour: str = ""  # of the iron that the windows stand in, if the wall round it is of something else
    crown: Crown = field(default_factory=Crown)
    shop: Shop | None = field(default_factory=Shop)
    escapes: tuple = ()   # (where as a share of the width, share of its usual width)
    escape_colour: str = "#1c1f20"
    clock: bool = False
    banners: tuple = ()   # (text, where as a share of the width, colour)
    side: object = None   # the front round the corner, as Known. Otherwise like this one
    split: tuple = ()     # (share of the width, Known) for one footprint with several fronts, from the left
    report: str = ""      # what the landmark report says, for what no photo shows. Without photos everything else is a guess
    height: float | None = None  # metres, where the city's data is wrong


def spread(width, groups, pier, gap, share=()):
    """Where the windows go: a list of (left, right) for each group."""
    room = width - pier * (len(groups) + 1) - gap * sum(n - 1 for n in groups)
    parts = share or [float(n) for n in groups]
    found, u = [], pier
    for n, part in zip(groups, parts):
        wide = room * part / sum(parts) / n
        group = []
        for _ in range(n):
            group.append((u, u + wide))
            u += wide + gap
        found.append(group)
        u += pier - gap
    return found


def opening(u0, u1, z0, z1, head="flat"):
    """The edge of an opening as (u, z), from its lower right corner up, over and down to its lower left."""
    wide, middle = u1 - u0, (u0 + u1) / 2
    if head == "round":
        rise = min(wide / 2, (z1 - z0) * 0.6)
        over = [(middle + wide / 2 * math.cos(a), z1 - rise + rise * math.sin(a)) for a in np.linspace(0, math.pi, CURVE + 1)]
    elif head == "low":
        rise = 0.17 * wide
        radius = (wide * wide / 4 + rise * rise) / (2 * rise)
        half = math.asin(wide / 2 / radius)
        over = [(middle + radius * math.sin(a), z1 - radius + radius * math.cos(a)) for a in np.linspace(half, -half, CURVE // 2 + 1)]
    elif head == "soft":
        r = min(0.24 * wide, 0.4)
        turn = np.linspace(0, math.pi / 2, 5)
        over = [(u1 - r + r * math.cos(a), z1 - r + r * math.sin(a)) for a in turn] + [(u0 + r - r * math.sin(a), z1 - r + r * math.cos(a)) for a in turn]
    else:
        over = [(u1, z1), (u0, z1)]
    return np.array([(u1, z0), *over, (u0, z0)], float)


class Face(fronts.Front):
    """A front that can also be given shapes of its own."""

    def add(self, surface, corners, normals):
        """corners and normals: (n, 3, 3) as (u, out, z). Pictures keep their real size."""
        corners, normals = np.asarray(corners, float).reshape(-1, 3, 3), np.asarray(normals, float)
        if not len(corners):
            return
        normals = np.broadcast_to(normals, corners.shape) if normals.ndim == 1 else normals.reshape(corners.shape)
        turn = np.array([[*self.along, 0], [*self.out, 0], [0, 0, 1]])
        world, lit = corners @ turn + [*self.start, 0], normals @ turn
        flat = np.cross(world[:, 1] - world[:, 0], world[:, 2] - world[:, 0])
        keep = np.linalg.norm(flat, axis=1) > 1e-9
        wrong = np.einsum("ij,ij->i", flat, lit.sum(axis=1)) < 0
        side = np.abs(normals.sum(axis=1)).argmax(axis=1)
        uv = np.stack([np.where((side == 0)[:, None], corners[..., 1], corners[..., 0]), np.where((side == 2)[:, None], corners[..., 1], corners[..., 2])], axis=2)
        for part in (world, lit, uv):
            part[wrong] = part[wrong][:, ::-1]
        self.scene.mesh(surface).add(world[keep], lit[keep], uv[keep])

    def four(self, surface, p, normal):
        normal = np.asarray(normal, float)
        normal = np.tile(normal, (4, 1)) if normal.ndim == 1 else normal
        self.add(surface, [[p[0], p[1], p[2]], [p[0], p[2], p[3]]], [[normal[0], normal[1], normal[2]], [normal[0], normal[2], normal[3]]])

    def wall(self, surface, u0, u1, z0, z1, holes=(), out=0.0):
        """A flat piece of wall, with holes as outlines."""
        area = shapely.box(u0, z0, u1, z1)
        if len(holes):
            area = area.difference(shapely.union_all([shapely.Polygon(h) for h in holes]))
        self.shape(surface, area, out)

    def shape(self, surface, area, out=0.0):
        flat = triangulate(area)
        self.add(surface, np.stack([flat[..., 0], np.full(flat.shape[:2], out), flat[..., 1]], axis=2), np.array([0.0, 1, 0]))

    def block(self, surface, u0, u1, z0, z1, out, back=0.0):
        if back < 0:  # not in one plane with the building's side walls
            u0, u1 = max(u0, APART), min(u1, self.width - APART)
        self.four(surface, [(u0, out, z0), (u1, out, z0), (u1, out, z1), (u0, out, z1)], (0, 1, 0))
        for u, way in ((u0, -1), (u1, 1)):
            self.four(surface, [(u, back, z0), (u, out, z0), (u, out, z1), (u, back, z1)], (way, 0, 0))
        for z, way in ((z0, -1), (z1, 1)):
            self.four(surface, [(u0, back, z), (u1, back, z), (u1, out, z), (u0, out, z)], (0, 0, way))

    def sweep(self, surface, path, outline, meets=(0, 0)):
        """Draws the outline of a moulding along a path of (u, z). Across is to the right of the way the path goes, so a level moulding runs from right to left.
        meets: for its left and right end, how far it goes on to meet the one round the corner, as in fronts.dress."""
        path, outline = np.asarray(path, float), np.asarray(outline, float)
        way = np.diff(path, axis=0)
        way /= np.linalg.norm(way, axis=1)[:, None]
        aside = np.stack([way[:, 1], -way[:, 0]], axis=1)  # of each piece
        before, after = np.vstack([aside[:1], aside]), np.vstack([aside, aside[-1:]])
        bend = np.einsum("ij,ij->i", before, after)
        joint = (before + after) / (1 + bend)[:, None]
        smooth = bend > math.cos(math.radians(35))
        across, out = outline.T
        spots = path[:, None] + joint[:, None] * across[None, :, None]
        spots[0, :, 0] += meets[1] * out
        spots[-1, :, 0] -= meets[0] * out
        for i in range(len(path) - 1):
            lit = [joint[k] / np.linalg.norm(joint[k]) if smooth[k] else aside[i] for k in (i, i + 1)]
            for j in range(len(outline) - 1):
                da, do = outline[j + 1] - outline[j]
                size = math.hypot(da, do)
                corner = lambda k, m: (spots[k, m, 0], out[m], spots[k, m, 1])
                normal = lambda way: (-do / size * way[0], da / size, -do / size * way[1])
                self.four(surface, [corner(i, j), corner(i + 1, j), corner(i + 1, j + 1), corner(i, j + 1)], [normal(lit[0]), normal(lit[1]), normal(lit[1]), normal(lit[0])])
        for k, end, back in ((0, meets[1], -way[0]), (-1, meets[0], way[-1])):
            if not end:
                flat = triangulate(shapely.make_valid(shapely.Polygon(outline)))
                place = path[k] + aside[k][None, None] * flat[..., :1]
                self.add(surface, np.stack([place[..., 0], flat[..., 1], place[..., 1]], axis=2), np.array([back[0], 0, back[1]]))

    def level(self, surface, u0, u1, z, outline, meets=(0, 0)):
        self.sweep(surface, [(u1, z), (u0, z)], outline, meets)

    def letters(self, text, names, middle, z, high, out, dark=False, widest=None):
        left, top, right, bottom, shape, _ = names[text]
        if widest:
            high = min(high, widest / shape)
        self.quad("sign_dark" if dark else "sign_light", middle - high * shape / 2, middle + high * shape / 2, z - high / 2, z + high / 2, out,
                  [(left, 1 - bottom), (right, 1 - bottom), (right, 1 - top), (left, 1 - top)])


def paint(colour):
    return "paint-" + colour.lstrip("#")


def dress(scene, building, wall, ground, known, names, main=True, corners=(0, 0)):
    """Puts the described front on one wall. names: where each real shop's name is in the picture of signs. main and corners: as in fronts.dress."""
    if not main and known.side:
        known = known.side
    if wall.length < 4 and not main:  # a cut-off corner
        known = replace(known, groups=(1,), share=(), pier=0.35, rows=[replace(row, groups=(), share=(), pier=None, posts="") for row in known.rows],
                        shop=replace(known.shop, bays="w", units=(), pier=0.3, names=(), arches=""))
    if known.split and main:
        a, b, u, total = np.array(wall.a), np.array(wall.b), 0.0, sum(share for share, _ in known.split)
        for n, (share, part) in enumerate(known.split):
            piece = type(wall)(tuple(a + (b - a) * u), tuple(a + (b - a) * (u + share / total)), True)
            dress(scene, building, piece, ground, part, names, main, (corners[0] if n == 0 else 0, corners[1] if n == len(known.split) - 1 else 0))
            u += share / total
        return
    face = Face(scene, wall, scene.look(paint=known.trim, frame=known.frame, stone=known.trim, iron=known.escape_colour, blind="#d9d2c0"))
    rng = random.Random(f"{building.id} {known.name} {main}")
    low = min(float(ground.at([face.point(u, 0.3)])[0]) + CURB for u in np.linspace(0, face.width, 9))
    top = building.ground + building.height + 0.45
    shares = sum(row.tall for row in known.rows) + known.shop.tall
    size = (top - known.crown.tall - low) / shares
    z = low + known.shop.tall * size
    ground_floor(face, building, known, names, ground, z, main, corners)
    lines = [z]
    for row in known.rows:
        lines.append(lines[-1] + row.tall * size)
    for n, row in enumerate(known.rows):
        storey(face, known, row, lines[n], lines[n + 1], lines[min(n + 2, len(lines) - 1)], corners, rng, n)
    crown(face, known, lines[-1], top, corners)
    if main:
        for where, wide in known.escapes:
            climb(face, lines[:-1], low, where * face.width, wide)
        if known.clock:
            clock(face, face.width / 2, (lines[0] + lines[1]) / 2)
        for text, where, colour in known.banners:
            banner(face, where * face.width, lines[0] + 0.9, lines[0] + 5.2, text, colour, names)


def storey(face, known, row, z0, z1, above, corners, rng, number):
    pick = lambda name: getattr(known, name) if getattr(row, name) in (None, ()) else getattr(row, name)
    pier, gap, trim = pick("pier"), pick("gap"), paint(known.trim)
    groups = spread(face.width, pick("groups"), pier, gap, row.share or (() if row.groups else known.share))
    foot, top = z0 + row.foot, z1 - row.top
    walls = row.wall or known.wall
    walls = [walls] * len(groups) if isinstance(walls, str) else walls
    edges = [0.0] + [(a[-1][1] + b[0][0]) / 2 for a, b in zip(groups, groups[1:])] + [face.width]
    for group, surface, left, right in zip(groups, walls, edges, edges[1:]):
        holes = [opening(u0, u1, foot, top, row.head) for u0, u1 in group]
        face.wall(surface, left, right, z0, z1, holes)
        for (u0, u1), hole in zip(group, holes):
            window(face, row, u0, u1, foot, top, hole, surface, known, trim, rng)
            if row.panel and row.foot > 0.3:
                face.block(paint(row.panel), u0 + 0.06, u1 - 0.06, z0 + 0.1, foot - 0.16, 0.06)
                face.block(paint(row.panel), u0 + 0.2, u1 - 0.2, z0 + 0.19, foot - 0.25, 0.1)
        if row.posts:
            spots = [(a[1] + b[0]) / 2 for a, b in zip(group, group[1:])]
            if row.ends:
                spots += [max(group[0][0] - gap / 2, gap / 2), min(group[-1][1] + gap / 2, face.width - gap / 2)]
            look, face.look = face.look, face.scene.look(paint=known.post_colour or known.trim)
            if known.post_colour:  # the iron that the windows stand in
                face.block(paint(known.post_colour), group[0][0] - 0.02, group[-1][1] + 0.02, top, top + 0.14, 0.12)
                for a, b in zip(group, group[1:]):
                    face.block(paint(known.post_colour), a[1], b[0], foot, top, 0.03)
            for u in spots:
                bottom, head = (foot, top + 0.1) if known.post_colour else (z0, above if row.posts == "column_tall" else z1)
                # A little narrower than the wall behind it and in front of it, as faces in one plane flicker.
                face.place(row.posts, u, bottom, (gap - 2 * APART) / 0.48, 1, (head - bottom) / (8 if row.posts == "column_tall" else fronts.UPPER), out=0.015)
            face.look = look
    for left, right in zip([0.0] + [g[-1][1] for g in groups], [g[0][0] for g in groups] + [face.width]):
        post(face, pick("piers"), left, right, z0, z1, paint(known.pier_colour or known.trim), walls[0])
    if row.band and number:  # over the shops there is theirs
        face.level(trim, 0, face.width, z0, BANDS[row.band], corners)
        if row.band == "belt":
            for u in np.arange(0.15, face.width - 0.1, 0.3):
                face.block(trim, u - 0.06, u + 0.06, z0 - 0.22, z0 - 0.14, 0.27, 0.1)


def window(face, row, u0, u1, foot, top, hole, surface, known, trim, rng):
    """The sides of the opening, the sash in it, and what is round it."""
    wide, middle = u1 - u0, (u0 + u1) / 2
    for (a, b), (c, d) in zip(hole, np.roll(hole, -1, axis=0)):
        size = math.hypot(c - a, d - b)
        if size > 1e-6:
            inward = (-(d - b) / size, 0, (c - a) / size)
            face.four(surface, [(a, 0, b), (c, 0, d), (c, -REVEAL, d), (a, -REVEAL, b)], inward)
    face.place(row.sash, middle, foot, wide / SASH_WIDE, 1, (top - foot) / SASH_HIGH)
    if row.sash not in ("sash_bronze", "sash_plain") and rng.random() < 0.4:
        face.place(rng.choice(["shade_low", "shade_high", "shade_high"]), middle, foot, wide / SASH_WIDE, 1, (top - foot) / SASH_HIGH)
    over = hole[1:-1]
    if row.head != "flat":  # the curved part of the frame
        inner = shapely.Polygon(hole).buffer(-0.07)
        face.shape("flat-" + known.frame.lstrip("#"), shapely.Polygon(hole).difference(inner).intersection(shapely.box(u0, over[:, 1].min() - 0.05, u1, top)), -0.165)
    hoods = row.hood.split()
    if "surround" in hoods:
        face.sweep(trim, hole, SURROUND)
    if "arch" in hoods:
        face.sweep(trim, over if row.head != "flat" else [(u1, top), (u0, top)], ARCHIVOLT)
    if "flat" in hoods:
        face.block(trim, u0 - 0.12, u1 + 0.12, top + 0.02, top + 0.2, 0.065)
        face.level(trim, u0 - 0.2, u1 + 0.2, top + 0.2, CAP)
    if "gable" in hoods:
        peak = top + 0.2 + 0.2 * wide
        face.shape(trim, shapely.Polygon([(u0 - 0.15, top + 0.2), (u1 + 0.15, top + 0.2), (middle, peak)]), 0.06)
        face.sweep(trim, [(u1 + 0.25, top + 0.2), (middle, peak), (u0 - 0.25, top + 0.2)], CAP)
        face.level(trim, u0 - 0.2, u1 + 0.2, top + 0.06, CAP)
    if "key" in hoods:
        face.block(trim, middle - 0.11, middle + 0.11, top - 0.05, top + 0.34, 0.2)
    if row.sill:
        face.level(trim, u0 - 0.12, u1 + 0.12, foot, SILL)
    if row.rail:
        face.place("balusters", middle, foot, wide, 1, 1)


def post(face, kind, left, right, z0, z1, colour, surface):
    """The wall between two groups of windows."""
    wide = right - left
    if not kind or wide < 0.15:
        return
    if kind == "strip":
        face.block(colour, left + 0.04, right - 0.04, z0, z1, 0.16)
        face.block(colour, left + 0.2 * wide, right - 0.2 * wide, z0 + 0.35, z1 - 0.35, 0.2)
        face.block(colour, left, right, z0, z0 + 0.25, 0.22)
        face.block(colour, left, right, z1 - 0.3, z1 - 0.06, 0.24)
        return
    if kind == "panels":  # brick, with a carved block at the top
        face.block(surface, left + 0.07, right - 0.07, z0, z1 - APART, 0.14)
        face.block(colour, left + 0.03, right - 0.03, z1 - 0.55, z1 - 0.006, 0.2)
        face.block(colour, left + 0.2 * wide, right - 0.2 * wide, (z0 + z1) / 2 - 0.3, (z0 + z1) / 2 + 0.3, 0.18)
        return
    rows = max(1, round((z1 - z0) / 0.46))
    step = (z1 - z0) / rows
    for i in range(rows):
        a, b = z0 + i * step + 0.02, z0 + (i + 1) * step - 0.02
        if kind == "courses":
            face.block(surface, left + 0.007, right - 0.007, a, b, 0.05)
        elif kind == "quoins":
            short = 0.12 * wide if i % 2 else 0
            face.block(colour, left + short, right - short, a, b, 0.06)
        elif kind == "ears":  # blocks that grip the edge of each window
            reach = min(0.3 if i % 2 else 0.17, wide / 2)
            if left > 0:
                face.block(colour, left, left + reach, a, b + 0.03, 0.03)
            if right < face.width:
                face.block(colour, right - reach, right, a, b + 0.03, 0.03)


def crown(face, known, z0, z1, corners):
    """The frieze and cornice at the top."""
    c, tall = known.crown, z1 - z0
    colour = c.colour or known.trim
    surface, eaves = paint(colour), z0 + 0.66 * tall
    face.wall(surface, 0, face.width, z0, z1)
    face.level(surface, 0, face.width, z0 + 0.18, [(-0.14, 0), (-0.14, 0.05), (-0.04, 0.09), (0, 0.09), (0, 0)], corners)
    lip = z1 - eaves
    face.level(surface, 0, face.width, eaves, [(0, 0), (0, 0.9 * c.out), (0.4 * lip, 0.9 * c.out), (0.5 * lip, 0.94 * c.out), (0.85 * lip, c.out), (lip, c.out), (lip, 0)], corners)
    look, face.look = face.look, face.scene.look(paint=colour)
    if c.every:
        count = max(1, round(face.width / c.every))
        for i in range(count + 1):
            face.place("bracket", min(max(face.width * i / count, 0.15), face.width - 0.15), z0 + 0.1, 0.9, c.out / 0.86, (eaves - z0 - 0.1) / 1.05)
    face.look = look
    if c.teeth:
        for u in np.arange(0.2, face.width - 0.1, 0.36):
            face.block(surface, u - 0.08, u + 0.08, eaves - 0.16, eaves, 0.34 * c.out)
    face.quad("back", face.width, 0, z0, z1 - 0.03, -0.34)
    face.four(surface, [(0, -0.34, z1), (face.width, -0.34, z1), (face.width, 0, z1), (0, 0, z1)], (0, 0, 1))
    spots = spread(face.width, known.groups, known.pier, known.gap, known.share)
    for middle, wide in ([((g[0][0] + g[-1][1]) / 2, min(g[-1][1] - g[0][0], 4.5)) for g in spots] if c.top == "gables" else [(face.width / 2, 0.42 * face.width)] if c.top else []):
        pediment(face, surface, middle, wide, z1, c)
    if c.posts:
        for left, right in zip([0.0] + [g[-1][1] for g in spots], [g[0][0] for g in spots] + [face.width]):
            u = min(max((left + right) / 2, 0.3), face.width - 0.3)
            face.block(surface, u - 0.28, u + 0.28, z0, z1 + 0.55, c.out + 0.05, -0.3)
            face.block(surface, u - 0.2, u + 0.2, z1 + 0.55, z1 + 0.8, c.out - 0.03, -0.22)


def pediment(face, surface, middle, wide, z, c):
    half, high = wide / 2, (0.16 if c.top == "round" else 0.27) * wide
    path = [(middle + half * math.cos(a), z + high * math.sin(a)) for a in np.linspace(0, math.pi, CURVE + 1)] if c.top == "round" else [(middle + half, z), (middle, z + high), (middle - half, z)]
    face.shape(surface, shapely.Polygon(path), 0.3 * c.out)
    face.sweep(surface, path, [(-0.16, 0.3 * c.out), (-0.14, 0.8 * c.out), (0.04, c.out), (0.1, c.out), (0.1, -0.3)])
    face.shape(surface, shapely.Polygon(path), -0.3)


def ground_floor(face, building, known, names, ground, z, main, corners):
    """The shops. Their windows, doors and rooms are the same parts as for invented ones."""
    shop, count = known.shop, len(known.shop.bays)
    width, top, colour = face.width, z - shop.fascia, paint(shop.colour)
    bay = (width - 2 * shop.pier) / count
    edges = [shop.pier + i * bay for i in range(count + 1)]
    centres = [(a + b) / 2 for a, b in zip(edges, edges[1:])]
    walk = lambda u: float(ground.at([face.point(u, 0.3)])[0]) + CURB
    step = [max(walk(a), walk(b)) + 0.02 for a, b in zip(edges, edges[1:])]
    look, face.look = face.look, face.scene.look(paint=shop.colour, frame=shop.frame, door=shop.frame, cloth=shop.cloth or "#2a2a2c")
    bays = [{"w": "shop_window", "d": "shop_door", "e": "entry", "s": "shutter"}[letter] for letter in shop.bays]
    sizes, units, kinds = shop.units or (count,), [], [""] * count
    for size in sizes:
        first = sum(len(u) for u in units)
        units.append(list(range(first, first + size)))
    for i, part in enumerate(bays):
        kinds[i] = f"inside_{shop.kind}" + ("_door" if part == "shop_door" else "_b" if shop.kind == "clothes" and i % 2 else "")
    half = 0.24 if shop.columns else 0.06
    fronts.rooms(face, building, top, edges, centres, (bay - 2 * half) / fronts.OPENING, step, bays, kinds, units, main, corners)
    for u in edges[1:-1] if shop.pier > 0.3 else edges:
        foot = walk(u) - 0.05
        if shop.arches:
            face.place("column_round", u, foot, 1, 1, (top - bay / 2 - foot + 0.1) / fronts.UPPER)
        elif shop.columns:
            face.place("shop_column", u, foot, 1, 1, (top - foot) / fronts.GROUND)
        else:
            face.block(colour, u - 0.06, u + 0.06, foot, top, 0.04, -0.4)
    face.look = look
    for left, right in ((0, edges[0] + half), (edges[-1] - half, width)):  # up to the first and the last pane
        foot = walk((left + right) / 2) - 0.1
        face.block(colour, left, right, foot, top, 0.08, -0.3)
        face.block(colour, left, right, foot, foot + 0.55, 0.14)
    if shop.arches:
        holes = [opening(a + 0.24, b - 0.24, s, top - 0.1, "round") for a, b, s in zip(edges, edges[1:], step)]
        holes = [np.array([(h[0][0], low - 1), *h[1:-1], (h[-1][0], low - 1)]) for h, low in zip(holes, step)]
        spring = min(h[1][1] for h in holes)
        face.wall(shop.arches, 0, width, spring, z, holes)
        for hole in holes:
            arch = hole[1:-1]
            face.sweep(paint(known.trim), arch, ARCHIVOLT)
            for (a, b), (c, d) in zip(arch, arch[1:]):
                size = math.hypot(c - a, d - b)
                face.four(shop.arches, [(a, 0, b), (c, 0, d), (c, -0.3, d), (a, -0.3, b)], (-(d - b) / size, 0, (c - a) / size))
    else:
        face.block(colour, 0, width, top, z, 0.16, -0.3)
    face.level(colour if not shop.arches else paint(known.trim), 0, width, z, BANDS["belt"] if shop.fascia > 0.7 else BANDS["ledge"], corners)
    middle = top + 0.5 * max(0.3, shop.fascia - 0.48) if not shop.arches else z - 0.62
    if main:
        for text, where, high in shop.names:
            face.letters(text, names, where * width, middle, high, 0.17 if not shop.arches else 0.02, shop.pale, 0.9 * width)
        if shop.cloth:
            face.look = face.scene.look(cloth=shop.cloth)
            for i in range(count):
                if bays[i] == "shop_window" or bays[i] == "shop_door":
                    tall = min(1.0, (top - max(step)) / fronts.GROUND)
                    face.place("awning", centres[i], max(step) + max(0, fronts.HEADROOM - fronts.AWNING * tall), bay / fronts.BAY, 0.8, tall)
            face.look = look


def climb(face, floors, low, u, wide):
    """A fire escape: a landing at every floor, and stairs between them."""
    half = 1.75 * wide
    u = min(max(u, half + 0.05), face.width - half - 0.05)
    for n, z in enumerate(floors):
        rise = z - floors[n - 1] if n else 4.2
        face.place("fire_escape" if n else "fire_landing", u, z + 0.25, wide, 1, rise / 4.2, out=0.12)


def clock(face, u, z, r=0.75):
    ring = lambda size: shapely.Point(u, z).buffer(size, quad_segs=10)
    face.shape("flat-2a2a28", ring(r), 0.42)
    face.shape("flat-e9e3d2", ring(0.9 * r), 0.43)
    for turn, long, thick in ((0.9, 0.5, 0.05), (3.4, 0.75, 0.035), *((i * math.pi / 6, 0.0, 0.0) for i in range(12))):
        way = np.array([math.sin(turn), math.cos(turn)])
        a, b = ((u, z), (u, z) + way * long * r) if long else ((u, z) + way * 0.72 * r, (u, z) + way * 0.84 * r)
        face.shape("flat-2a2a28", shapely.LineString([a, b]).buffer(thick or 0.025, cap_style="flat"), 0.44)
    edge = np.array(ring(r).exterior.coords)
    for (a, b), (c, d) in zip(edge, edge[1:]):
        face.four("flat-2a2a28", [(a, 0, b), (c, 0, d), (c, 0.42, d), (a, 0.42, b)], ((a + c) / 2 - u, 0, (b + d) / 2 - z))


def banner(face, u, z0, z1, text, colour, names):
    """A flag that hangs out from the wall, with a name that reads upwards on both sides."""
    left, top, right, bottom, shape, _ = names[text]
    near, far = 0.35, 1.25
    face.block("flat-" + colour.lstrip("#"), u - 0.015, u + 0.015, z0, z1, far, near)
    for z in (z0, z1):
        face.block("flat-1c1f20", u - 0.02, u + 0.02, z - 0.02, z + 0.02, far + 0.05)
    high = min(0.62, 0.86 * (z1 - z0) / shape)
    a, b, c, d = (near + far - high) / 2, (near + far + high) / 2, (z0 + z1 - high * shape) / 2, (z0 + z1 + high * shape) / 2
    for side in (-1, 1):
        # Read upwards, the foot of the letters is on the viewer's right. For a viewer nearer the left end of the wall that is the street's side.
        foot, head = (b, a) if side < 0 else (a, b)
        p = [(u + side * 0.02, foot, c), (u + side * 0.02, foot, d), (u + side * 0.02, head, d), (u + side * 0.02, head, c)]
        uv = [(left, 1 - bottom), (right, 1 - bottom), (right, 1 - top), (left, 1 - top)]
        corners = [(*face.point(u_, out), z) for u_, out, z in p]
        normal = np.cross(np.subtract(corners[1], corners[0]), np.subtract(corners[3], corners[0]))
        if np.dot(normal[:2], face.along) * side < 0:
            corners, uv = corners[::-1], uv[::-1]
        face.scene.mesh("sign_light").quad(corners, uv)
