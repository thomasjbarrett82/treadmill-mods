"""Puts fronts on buildings: from height, year and width to a style, then floors and bays, then parts of the kit.

Nothing here is the real front. Chance decides, seeded by the building's ID, so that a building always looks the same. Only the shops'
names also depend on the other shops, so that neighbours do not share one.
Sizes of the parts are those in kit/facade.py."""
from dataclasses import dataclass, field
import math
import random

import numpy as np
import shapely

from .mesh import CURB, Mesh

BAY, UPPER, BAND, GROUND, CROWN, OPENING = 2.4, 3.5, 0.7, 4.4, 1.5, 1.94
COLUMN, PIER = 0.46, 0.35
DEEP = 5.5  # of the shops
AWNING, HEADROOM = 2.38, 2.35  # the height of an awning's lower edge in the kit, and the least above the sidewalk

# Paint on cast iron, as seen in many cities: creams, greys, and a few darker ones.
PAINTS = ["#e9e2cf", "#d9d3c4", "#f0ede4", "#c9c6bb", "#b7b9b4", "#d6c7a6", "#a9b0a6", "#8f9a98", "#c4ad8c", "#6f7d7a", "#dcd6cc", "#94806a"]
STONES = ["#d8cdb6", "#c9bb9f", "#cfc8ba", "#b9a88c", "#d9d4c8"]
FRAMES = ["#23272a", "#2c3a34", "#3a2a22", "#1d2733", "#4a4d4c", "#e4e0d6", "#3b1f1e"]
CLOTHS = ["#23324a", "#5a1f22", "#26443a", "#2a2a2c", "#8a7a58", "#b9b4a6"]
BOARDS = ["#1c1e20", "#20303f", "#3d1c1c", "#1f3a30", "#ece7da", "#e3d9c0"]
DOORS = ["#3a2417", "#20262b", "#4b1c1c", "#24382f", "#5b4026"]
BRICKS = ["#ffffff", "#d9a894", "#c9c2b8", "#b98474"]  # multiplies the picture of bricks
FAR = ["#d8d0be", "#b9b6ac", "#a5866f", "#c8b394", "#8d6a5a", "#9da3a0"]


@dataclass
class Scene:
    """Collects parts to place, and the meshes that are not parts."""
    parts: dict = field(default_factory=dict)
    looks: list = field(default_factory=list)
    meshes: dict = field(default_factory=dict)
    shops: list = field(default_factory=list)  # (place, number of its sign)

    def mesh(self, name):
        return self.meshes.setdefault(name, Mesh())

    def look(self, **colours):
        """Colours for the tinted materials of the kit, by material."""
        if colours not in self.looks:
            self.looks.append(colours)
        return self.looks.index(colours)

    def place(self, part, x, y, z, yaw, scale=(1, 1, 1), look=-1):
        """yaw is the direction of the part's x axis, in radians anticlockwise from east. scale is along the wall, into it, and up."""
        self.parts.setdefault(part, []).append([*(round(float(v), 4) for v in (x, y, z, yaw, *scale)), look])


    def name_shop(self, place, kind, signs, rng):
        """A sign that suits the kind of shop: an unused one, or else the one whose namesakes are furthest away."""
        fitting = [n for n, sign in enumerate(signs) if sign[5] in ("", kind)]
        rng.shuffle(fitting)
        away = lambda n: min((math.dist(place, p) for p, other in self.shops if other == n), default=math.inf)
        number = max(fitting, key=away)
        self.shops.append((tuple(place), number))
        return number


class Front:
    """A piece of wall with its own axes: u metres along it from the left, out metres towards the street, z up."""

    def __init__(self, scene, wall, look):
        self.scene, self.look, self.width = scene, look, wall.length
        self.start = np.array(wall.a)
        self.along = (np.array(wall.b) - self.start) / wall.length
        self.out = np.array([self.along[1], -self.along[0]])
        self.yaw = math.atan2(self.along[1], self.along[0])

    def point(self, u, out=0.0):
        return self.start + self.along * u + self.out * out

    def place(self, part, u, z, wide=1.0, deep=1.0, tall=1.0, out=0.0):
        self.scene.place(part, *self.point(u, out), z, self.yaw, (wide, deep, tall), self.look)

    def quad(self, mesh, u0, u1, z0, z1, out=0.0, uv=None):
        corners = [(*self.point(u, out), z) for u, z in ((u0, z0), (u1, z0), (u1, z1), (u0, z1))]
        self.scene.mesh(mesh).quad(corners, uv or [(u0, z0), (u1, z0), (u1, z1), (u0, z1)])


def count_floors(building):
    """The floors on record if they can be right for the height, and otherwise a guess from the height."""
    if building.floors and 3.0 <= building.height / building.floors <= 6.2:
        return max(1, round(building.floors))
    return max(1, round(building.height / 4.3))


def style_of(building, width):
    chance = random.Random(building.id + " style").random()
    if count_floors(building) >= 8:
        return "loft"
    if width < 9 and (building.year or 1900) < 1880 and chance < 0.5:
        return "brick"
    return "iron"


@dataclass
class Levels:
    """Heights above the sea."""
    shop_top: float
    floors: list  # (bottom, top) of each upper floor's windows
    crown: float
    top: float


def levels(bottom, top, floors, crown=CROWN):
    """Divides a front into a shop, upper floors with a band under each, and a crown."""
    while True:
        room = top - bottom - crown - BAND * max(1, floors - 1)
        shop = room / floors if floors == 1 else min(5.4, max(3.5, 1.22 * room / (floors - 1 + 1.22)))
        upper = (room - shop) / (floors - 1) if floors > 1 else 0
        if floors <= 1 or upper >= 2.3:
            break
        floors -= 1
    z, rows = bottom + shop, []
    for _ in range(floors - 1):
        z += BAND
        rows.append((z, z + upper))
        z += upper
    return Levels(bottom + shop, rows, top - crown, top)


def split(width):
    """The number of bays, and how wide each is."""
    count = max(1, round((width - 2 * PIER) / 2.45))
    return count, (width - 2 * PIER) / count


def dress(scene, building, wall, ground, signs, main=True, corners=(0, 0)):
    """Puts a front on one wall. main: it is the building's chief front, which has the shop's door and sign. corners: for its left and right end,
    0 or how far mouldings go on there to meet those of another front, as a share of how far they stick out. 1 is a square corner."""
    rng = random.Random(f"{building.id} {wall.a[0]:.0f} {wall.a[1]:.0f}")
    same = random.Random(building.id)  # what all fronts of the building share
    style = style_of(building, wall.length)
    look = scene.look(paint=same.choice(STONES if style == "loft" else PAINTS), frame=same.choice(FRAMES), cloth=same.choice(CLOTHS), board=same.choice(BOARDS),
                      door=same.choice(DOORS), stone=same.choice(STONES))
    column, head = same.choice(["column_round", "column_round", "column_flat"]), same.choice(["window_flat", "window_low", "window_low", "window_round"])
    front = Front(scene, wall, look)
    walk = lambda u: float(ground.at([front.point(u, 0.3)])[0]) + CURB
    low = min(walk(u) for u in np.linspace(0, wall.length, 9))
    roof = building.ground + building.height
    crown = CROWN * min(1.25, max(0.75, building.height / 24))
    plan = levels(low, roof + 0.55, count_floors(building), crown)
    count, bay = split(wall.length)
    edges = [PIER + i * bay for i in range(count + 1)]
    centres = [(a + b) / 2 for a, b in zip(edges, edges[1:])]
    opening = (bay - COLUMN) / OPENING

    def run(part, z, size=1.0):
        """A moulding over the whole width, and round the corners."""
        piece = wall.length / count
        for i in range(count):
            front.place(part, (i + 0.5) * piece, z, piece / BAY, size, size)
        for name, u, reach in ((part + "_left", 0, corners[0]), (part + "_right", wall.length, corners[1])):
            if reach:
                front.place(name, u, z, size * reach, size, size)

    _shop(front, building, plan, edges, centres, opening, bay, walk, rng, same, signs, main, corners)
    run("belt", plan.shop_top)
    bricks = f"brick_{same.randrange(len(BRICKS))}"
    every = same.choice([3, 4]) if count >= 6 else count  # bays between the broad pillars of a loft
    for n, (z0, z1) in enumerate(plan.floors):
        last, tall = n == len(plan.floors) - 1, (z1 - z0) / UPPER
        if n:
            if style == "iron" or style == "loft" and (n == 1 or last):
                run("belt", z0 - BAND)
            elif style == "loft":
                run("spandrel", z0 - BAND)
        if style == "brick":
            _brick_floor(front, bricks, z0 - (BAND if n else 0), z0, z1, centres, bay)
        else:
            for u in (PIER / 2, wall.length - PIER / 2):
                front.place("pier", u, z0, PIER / 0.5, 1, tall)
            for i, u in enumerate(edges):
                front.place(column if style == "iron" or i % every else "column_flat", u, z0, 1, 1, tall)
            kind = "window_round" if style == "loft" and last else "window_flat" if style == "loft" else head
            for u in centres:
                front.place(kind, u, z0, opening, 1, tall)
                if rng.random() < 0.42:
                    front.place(rng.choice(["blind_low", "blind_high", "blind_high"]), u, z0, opening, 1, tall)
    if style == "loft" and plan.floors:
        for i, u in enumerate(edges):
            if i % every == 0 or i == count:
                front.place("strip", min(max(u, 0.42), wall.length - 0.42), plan.floors[0][0], 1, 1, plan.crown - plan.floors[0][0])
    run("crown", plan.crown, crown / CROWN)
    for u in edges:
        front.place("bracket", min(max(u, 0.16), wall.length - 0.16), plan.crown, 1, crown / CROWN, crown / CROWN)
    front.quad("back", wall.length, 0, plan.crown, plan.top - 0.05, -0.35 * crown / CROWN - 0.02)  # the back of the crown, seen from other roofs
    if plan.floors and (style == "brick" or style == "iron" and same.random() < 0.22) and wall.length > 5 and len(plan.floors) >= 3 and main:
        for n, (z0, _) in enumerate(plan.floors):
            rise = z0 - plan.floors[n - 1][0] if n else 4.2
            front.place("fire_escape" if n else "fire_landing", wall.length / 2, z0 + 0.1, 1, 1, rise / 4.2, out=0.12)


def _brick_floor(front, name, bottom, z0, z1, centres, bay):
    """Bricks around a row of windows."""
    tall = min(1.12, (z1 - z0 - 0.75) / 2.25)
    sill, head, half = z0 + 0.3, z0 + 0.3 + 2.25 * tall, 0.575
    front.quad(name, 0, front.width, bottom, sill)
    front.quad(name, 0, front.width, head, z1)
    u = 0.0
    for c in centres:
        front.quad(name, u, c - half, sill, head)
        front.place("brick_window", c, sill, 1, 1, tall)
        u = c + half
    front.quad(name, u, front.width, sill, head)


def _shop(front, building, plan, edges, centres, opening, bay, walk, rng, same, signs, main, corners):
    count, width = len(centres), front.width
    step = [max(walk(a), walk(b)) + 0.02 for a, b in zip(edges, edges[1:])]  # each bay starts at its own piece of sloping sidewalk
    tall = lambda z: (plan.shop_top - z) / GROUND
    for i, u in enumerate(edges):
        z = walk(u) - 0.05
        front.place("shop_column", u, z, 1, 1, tall(z))
    for u in (PIER / 2, width - PIER / 2):
        z = walk(u) - 0.05
        front.place("pier", u, z, PIER / 0.5, 1, (plan.shop_top - z) / UPPER)
    bays, kinds, units = ["shop_window"] * count, [""] * count, []
    if width < 3.5 and not main:  # a cut-off corner
        bays[0] = "entry"
    first, last = 0, count
    if count >= 3 and main:  # the door to the floors above
        if same.random() < 0.5:
            bays[0], first = "entry", 1
        else:
            bays[-1], last = "entry", count - 1
    shops = max(1, round((last - first) / 4))  # a wide building has several
    for n in range(shops):
        unit = list(range(first + (last - first) * n // shops, first + (last - first) * (n + 1) // shops))
        kind = rng.choice(["clothes", "clothes", "gallery", "shelves"])
        if main and rng.random() < 0.07:
            for i in unit:
                bays[i] = "shutter"
            continue
        units.append((unit, kind))
        if main:
            bays[unit[(len(unit) - 1) // 2] if len(unit) != 2 else unit[0]] = "shop_door"
        for i in unit:
            kinds[i] = "inside_" + kind + ("_door" if bays[i] == "shop_door" else "_b" if kind == "clothes" and i % 2 else "")
    rooms(front, building, plan.shop_top, edges, centres, opening, step, bays, kinds, [unit for unit, _ in units], main, corners)
    for unit, kind in units if main else []:
        _sign(front, plan, bays, unit, kind, centres, bay, step, rng, signs)


def rooms(front, building, shop_top, edges, centres, opening, step, bays, kinds, units, main=True, corners=(0, 0)):
    """The windows and doors of the ground floor, and the shops behind them. bays: the part for each bay, kinds: the room behind it, units: which bays are one shop."""
    bay, width = edges[1] - edges[0], front.width
    tall = lambda z: (shop_top - z) / GROUND
    # Shops reach as far back as the building does. Side windows near a corner have a screen behind the glass, as the chief front's shop is there.
    depth = 0
    while depth < DEEP + 0.3 and building.outline.contains(shapely.Point(front.point(width / 2, -depth - 0.25))):
        depth += 0.25
    deep = min(1.0, max(0.3, (depth - 0.3) / DEEP))
    def fits(i):
        room = shapely.Polygon([front.point(u, out) for u, out in ((edges[i], -0.5), (edges[i + 1], -0.5), (edges[i + 1], -DEEP * deep), (edges[i], -DEEP * deep))])
        return room.intersection(building.outline).area > 0.97 * room.area

    open_ = []
    for i, (kind, u) in enumerate(zip(bays, centres)):
        front.place(kind, u, step[i], opening, 1, tall(step[i]))
        front.quad("granite", edges[i], edges[i + 1], step[i] - 0.6, step[i], 0.02)
        from_corner = min(u - bay / 2 if corners[0] else 1e9, width - u - bay / 2 if corners[1] else 1e9)
        if kind not in ("shop_window", "shop_door"):
            continue
        if (main or from_corner > DEEP) and fits(i):
            front.place(kinds[i], u, step[i], bay / BAY, deep, tall(step[i]))
            open_.append(i)
        else:
            front.quad("screen", edges[i], edges[i + 1], step[i], shop_top, -1.3 if kind == "shop_door" else -0.3)
    partition = {unit[0] for unit in units}
    for i in open_:  # side walls where a shop ends
        z0, z1, back = step[i] - 0.1, shop_top, -DEEP * deep
        for u, ends, turn in ((edges[i], i - 1 not in open_ or i in partition, 1), (edges[i + 1], i + 1 not in open_ or i + 1 in partition, -1)):
            if ends:
                near, rear = front.point(u, -0.3), front.point(u, back)
                a, b = (rear, near) if turn < 0 else (near, rear)
                front.scene.mesh("shop_wall").quad([(*b, z0), (*a, z0), (*a, z1), (*b, z1)], [(0, 0), (-back, 0), (-back, z1 - z0), (0, z1 - z0)])


def _sign(front, plan, bays, shown, kind, centres, bay, step, rng, signs):
    """Name, awning and letters on the glass for the shop in the bays shown."""
    pale = front.scene.looks[front.look]["board"] in BOARDS[-2:]
    middle = (centres[shown[0]] + centres[shown[-1]]) / 2
    left, top, right, bottom, shape, _ = signs[front.scene.name_shop(front.point(middle), kind, signs, rng)]
    uv = [(left, 1 - bottom), (right, 1 - bottom), (right, 1 - top), (left, 1 - top)]
    if rng.random() < 0.72:
        across = min(len(shown), 3)
        front.place("sign_board", middle, plan.shop_top, across * bay / BAY, 1.55)
        high = min(0.34, (across * bay - 0.4) / shape)
        front.quad("sign_dark" if pale else "sign_light", middle - high * shape / 2, middle + high * shape / 2, plan.shop_top + 0.26 - high / 2, plan.shop_top + 0.26 + high / 2, 0.46, uv)
    if rng.random() < 0.35:
        foot = max(step[i] for i in shown)  # level, and high enough to walk past
        tall = min(1, (plan.shop_top - foot) / GROUND)
        lift = max(0, HEADROOM - AWNING * tall)
        for i in shown:
            front.place("awning", centres[i], foot + lift, bay / BAY, 0.8, tall)
    window = next((i for i in shown if bays[i] == "shop_window"), None)
    if window is not None:  # letters on the glass
        high = min(0.17, (bay - 0.9) / shape)
        u, z = centres[window], step[window] + 1.62 * (plan.shop_top - step[window]) / GROUND
        front.quad("glass_light" if kind == "shelves" else "glass_dark", u - high * shape / 2, u + high * shape / 2, z, z + high, -0.222, uv)


def dress_far(scene, building, wall, bottom):
    """A wall further away: pictures of bays, as many as would fit."""
    front = Front(scene, wall, -1)
    colour = random.Random(building.id).randrange(len(FAR))
    bays, floors, top = max(1, round(wall.length / 2.45)), count_floors(building), building.ground + building.height
    shop = bottom + (top - bottom) / floors * (1.15 if floors > 1 else 1)
    front.quad(f"farshop_{colour}", 0, wall.length, bottom, shop, 0, [(0, 0), (bays / 4, 0), (bays / 4, 1), (0, 1)])
    if floors > 1:
        front.quad(f"far_{colour}", 0, wall.length, shop, top, 0, [(0, 0), (bays / 4, 0), (bays / 4, floors - 1), (0, floors - 1)])
