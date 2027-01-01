"""The shops behind the glass: one bay of a room each, 2.4 m wide, 5.5 m deep and 4.4 m high. Their light is worked out in Blender and kept in a
picture, so they look lit without lamps in the viewer. They are open at the sides, as the next bay goes on there."""
import math
import random

from facade import GROUND, HALF
from shapes import Part

DEEP, FRONT = 5.5, 0.34


def shell(name, back="in_white"):
    p = Part(name)
    p.quad([(-HALF, FRONT, 0.02), (HALF, FRONT, 0.02), (HALF, DEEP, 0.02), (-HALF, DEEP, 0.02)], "in_floor")
    p.quad([(-HALF, DEEP, 0), (HALF, DEEP, 0), (HALF, DEEP, GROUND), (-HALF, DEEP, GROUND)], back)
    p.quad([(-HALF, DEEP, GROUND - 0.05), (HALF, DEEP, GROUND - 0.05), (HALF, FRONT, GROUND - 0.05), (-HALF, FRONT, GROUND - 0.05)], "in_white")
    for y in (1.3, 3.0, 4.6):  # lamps under the ceiling
        p.box(-0.5, 0.5, y - 0.05, y + 0.05, GROUND - 0.5, GROUND - 0.45, "in_lamp")
        for x in (-0.45, 0.45):
            p.box(x - 0.005, x + 0.005, y - 0.005, y + 0.005, GROUND - 0.45, GROUND - 0.05, "in_black")
    return p


def figure(p, x, y, z, cloth, rng):
    """A tailor's dummy in a coat or dress, without a head."""
    p.lathe([(0.15, z), (0.15, z + 0.015), (0.012, z + 0.03), (0.012, z + 0.75)], "in_brass", x=x, y=y, count=18)
    flare = rng.uniform(0.17, 0.3)
    corners, rings = [], [(flare, z + 0.62), (0.9 * flare, z + 0.72), (0.175, z + 0.98), (0.13, z + 1.12), (0.165, z + 1.3), (0.185, z + 1.42), (0.13, z + 1.5), (0.05, z + 1.54), (0.045, z + 1.62)]
    for n, (r, h) in enumerate(rings):
        for i in range(20):
            a = 2 * math.pi * i / 20
            fold = 1 + (0.06 * math.sin(a * 7 + x * 9) if n < 2 else 0)
            corners.append((x + r * fold * math.cos(a), y + r * 0.68 * fold * math.sin(a), h))
    faces = [(n * 20 + i, n * 20 + (i + 1) % 20, (n + 1) * 20 + (i + 1) % 20, (n + 1) * 20 + i) for n in range(len(rings) - 1) for i in range(20)]
    p.solid(corners, faces + [tuple(reversed(range(20))), tuple(range(160, 180))], cloth)
    for side in (-1, 1):  # sleeves
        p.tube([(x + side * 0.15, y, z + 1.43), (x + side * 0.22, y, z + 1.3), (x + side * 0.24, y - 0.02, z + 1.05), (x + side * 0.22, y - 0.07, z + 0.84)], [0.055, 0.055, 0.046, 0.04], cloth, count=10)


CLOTHS = ["in_red", "in_navy", "in_ochre", "in_green", "in_grey", "in_black", "in_cream"]


def clothes(name, window, colours):
    p, rng = shell(name), random.Random(name)
    if window:
        p.box(-HALF, HALF, 0.42, 1.25, 0.02, 0.42, "in_white", 0.01)
        for (x, y), colour in zip(((-0.55, 0.85), (0.15, 0.92), (0.75, 0.75)), colours):
            figure(p, x, y, 0.42, colour, rng)
    for y in (2.5, 3.9):  # rails with clothes
        p.tube([(-0.8, y, 0), (-0.8, y, 1.55), (0.8, y, 1.55), (0.8, y, 0)], 0.014, "in_brass")
        for i in range(24):
            x, cloth = -0.74 + i * 0.064, rng.choice(CLOTHS)
            long = rng.uniform(0.6, 1.0)
            p.box(x - 0.02, x + 0.02, y - 0.23, y + 0.23, 1.47 - long, 1.47, cloth, 0.012)
    for z in (1.0, 1.5, 2.0, 2.5):
        p.box(-HALF, HALF, DEEP - 0.35, DEEP, z, z + 0.03, "in_wood")
        for i in range(7):
            x = -1.05 + i * 0.34
            for k in range(rng.randrange(1, 5)):
                p.box(x - 0.13, x + 0.13, DEEP - 0.32, DEEP - 0.04, z + 0.035 + k * 0.055, z + 0.085 + k * 0.055, rng.choice(CLOTHS), 0.012)
    return p


def gallery(name, window):
    p, rng = shell(name), random.Random(5)
    for x, w, z0, z1, colours in ((-0.45, 0.95, 1.1, 2.7, ("in_ochre", "in_navy", "in_cream")), (0.68, 0.7, 1.3, 2.5, ("in_green", "in_red", "in_black"))):
        p.box(x - w / 2 - 0.03, x + w / 2 + 0.03, DEEP - 0.07, DEEP, z0 - 0.03, z1 + 0.03, "in_black")
        p.box(x - w / 2, x + w / 2, DEEP - 0.08, DEEP - 0.06, z0, z1, colours[0])
        for i in range(8):
            a, b = sorted(rng.uniform(-w / 2, w / 2) for _ in range(2))
            c, d = sorted(rng.uniform(z0, z1) for _ in range(2))
            p.box(x + a, x + b, DEEP - 0.082 - i * 0.001, DEEP - 0.075, c, d, rng.choice(colours + ("in_grey",)))
    if window:
        p.box(-0.75, -0.35, 1.0, 1.4, 0.02, 1.0, "in_white", 0.006)  # a vase on a block
        p.lathe([(0.07, 1.0), (0.13, 1.1), (0.15, 1.22), (0.1, 1.36), (0.045, 1.44), (0.07, 1.5)], "in_navy", x=-0.55, y=1.2)
    p.box(0.35, 0.8, 1.9, 2.35, 0.02, 0.7, "in_white", 0.006)
    p.lathe([(0.1, 0.7), (0.19, 0.86), (0.12, 1.02), (0.17, 1.16), (0.06, 1.34), (0.1, 1.46), (0.01, 1.55)], "in_brass", x=0.57, y=2.12)
    p.box(-0.7, 0.7, 3.6, 4.0, 0.4, 0.46, "in_wood", 0.01)
    for x in (-0.6, 0.6):
        p.box(x - 0.03, x + 0.03, 3.65, 3.95, 0.02, 0.4, "in_black")
    return p


def shelves(name, window):
    p, rng = shell(name, "in_wood"), random.Random(8)
    things = CLOTHS + ["in_brass", "in_white"]
    def load(x0, x1, y0, y1, z):
        x = x0 + 0.06
        while x < x1 - 0.1:
            kind, w = rng.random(), rng.uniform(0.07, 0.16)
            c = (x + w / 2, (y0 + y1) / 2 + rng.uniform(-0.03, 0.03))
            if kind < 0.45:
                h = rng.uniform(0.12, 0.3)
                p.box(x, x + w, c[1] - w / 2, c[1] + w / 2, z, z + h, rng.choice(things), 0.006)
            else:
                r, h = w / 2, rng.uniform(0.12, 0.3)
                p.lathe([(r * 0.8, z), (r, z + h * 0.3), (r * 0.9, z + h * 0.7), (r * 0.4, z + h * 0.85), (r * 0.45, z + h)], rng.choice(things), x=c[0], y=c[1], count=12)
            x += w + rng.uniform(0.02, 0.07)
    for z in (0.5, 0.95, 1.4, 1.85, 2.3, 2.75):
        p.box(-HALF, HALF, DEEP - 0.38, DEEP, z, z + 0.035, "in_black")
        load(-HALF, HALF, DEEP - 0.36, DEEP - 0.04, z + 0.035)
    p.box(-0.9, 0.9, 2.5, 3.3, 0.8, 0.86, "in_wood", 0.01)
    for x in (-0.82, 0.82):
        for y in (2.58, 3.22):
            p.box(x - 0.03, x + 0.03, y - 0.03, y + 0.03, 0.02, 0.8, "in_wood")
    load(-0.9, 0.9, 2.6, 3.2, 0.86)
    if not window:
        return p
    for z, d in ((0.5, 0.5), (0.95, 0.34)):  # stepped display in the window
        p.box(-1.0, 1.0, 0.95 - d, 0.95, z - 0.04, z, "in_wood", 0.006)
        load(-1.0, 1.0, 0.95 - d, 0.95, z)
    p.box(-1.0, -0.96, 0.45, 0.95, 0.02, 0.95, "in_wood")
    p.box(0.96, 1.0, 0.45, 0.95, 0.02, 0.95, "in_wood")
    return p


def parts():
    """Each shop has a bay with something in its window, and one without for behind its door."""
    return [clothes("inside_clothes", True, ("in_navy", "in_red", "in_cream")), clothes("inside_clothes_b", True, ("in_green", "in_ochre", "in_black")),
            clothes("inside_clothes_door", False, ()), gallery("inside_gallery", True), gallery("inside_gallery_door", False),
            shelves("inside_shelves", True), shelves("inside_shelves_door", False)]
