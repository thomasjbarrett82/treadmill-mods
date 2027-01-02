"""The parts of a cast-iron front. Each floor is made of bays: columns at the sides, a window between, and a cornice above.

Nominal sizes: a bay is 2.4 m wide. Upper columns and windows are 3.5 m high, cornices between floors 0.7, and ground floor parts 4.4.
y = 0 is the face of the wall. Materials: paint (tinted per building), frame (sashes), glass, dark (rooms), blind, granite, brass, iron."""
import math

from shapes import Detail, Part, arch, sides

BAY, HALF, UPPER, BAND, GROUND = 2.4, 1.2, 3.5, 0.7, 4.4
OPEN = 0.97  # half the width between two columns
MOULDINGS = {  # (how far it sticks out, height), from the bottom up
    "belt": [(0.16, 0), (0.16, 0.1), (0.19, 0.11), (0.19, 0.2), (0.215, 0.22), (0.17, 0.235), (0.17, 0.42), (0.2, 0.44), (0.2, 0.52), (0.38, 0.53), (0.38, 0.59), (0.41, 0.6),
                (0.45, 0.66), (0.45, 0.685), (0.1, BAND)],
    "spandrel": [(0.02, 0), (0.06, 0.03), (0.06, 0.09), (0.0, 0.11), (0.0, 0.58), (0.06, 0.61), (0.1, 0.66), (0.1, BAND)],
    "crown": [(0.14, 0), (0.14, 0.12), (0.19, 0.15), (0.19, 0.19), (0.1, 0.2), (0.1, 0.92), (0.16, 0.95), (0.2, 1.0), (0.2, 1.02), (0.78, 1.04), (0.78, 1.17), (0.82, 1.18), (0.86, 1.26),
                (0.94, 1.34), (0.94, 1.38), (0.3, 1.5)],
}


def column(round_shaft):
    p = Part("column_round" if round_shaft else "column_flat")
    p.box(-0.24, 0.24, 0, 0.45, 0, UPPER, "paint", 0.01)
    p.box(-0.24, 0.24, -0.2, 0.05, 0, 0.42, "paint", 0.012)
    p.box(-0.19, 0.19, -0.21, 0, 0.08, 0.34, "paint", 0.02)
    if round_shaft:
        y = -0.03
        p.lathe([(0.2, 0.42), (0.2, 0.46), (0.215, 0.49), (0.2, 0.52), (0.17, 0.54), (0.17, 0.56), (0.185, 0.58), (0.165, 0.61)], "paint", y=y, half=True)
        p.lathe([(0.16, 0.61), (0.16, 1.4), (0.155, 2.2), (0.138, 2.92)], "paint", y=y, count=sides(60, 30), flutes=16, half=True)
        p.lathe([(0.138, 2.92), (0.155, 2.94), (0.155, 2.965), (0.135, 2.98), (0.14, 3.1), (0.17, 3.24), (0.21, 3.34)], "paint", y=y, half=True)
        if Detail.full:
            for row, (z, height, out, turn) in enumerate(((2.98, 0.17, 0.155, 0), (3.1, 0.2, 0.18, 0.5))):  # leaves of the capital
                for i in range(6):
                    a = math.pi + math.pi * (i + 0.5 * (row == 0)) / 5.5
                    c, s = math.cos(a), math.sin(a)
                    leaf = [(-0.032, out - 0.02, z), (0.032, out - 0.02, z), (0.038, out + 0.012, z + height * 0.6), (0.02, out + 0.06, z + height * 0.95),
                            (-0.02, out + 0.06, z + height * 0.95), (-0.038, out + 0.012, z + height * 0.6)]
                    inside = [(x, r - 0.03, h) for x, r, h in leaf]
                    place = lambda q: (q[1] * c - q[0] * s, y + q[1] * s + q[0] * c, q[2])
                    p.solid([place(q) for q in leaf + inside], [(0, 1, 2, 5), (5, 2, 3, 4), (11, 8, 7, 6), (10, 9, 8, 11), (1, 0, 6, 7), (2, 1, 7, 8), (3, 2, 8, 9),
                                                               (4, 3, 9, 10), (5, 4, 10, 11), (0, 5, 11, 6)], "paint")
    else:
        p.box(-0.2, 0.2, -0.12, 0.05, 0.42, 3.05, "paint", 0.015)
        for x in (-0.085, 0.085):
            p.box(x - 0.045, x + 0.045, -0.135, 0, 0.62, 2.9, "paint", 0.015)
        p.moulding([(0.13, 3.05), (0.16, 3.08), (0.16, 3.11), (0.12, 3.13), (0.12, 3.24), (0.15, 3.28), (0.2, 3.34)], -0.215, 0.215, "paint", back=0.05)
    p.box(-0.25, 0.25, -0.24, 0.05, 3.34, 3.42, "paint", 0.012)
    p.box(-0.23, 0.23, -0.2, 0.05, 3.42, UPPER, "paint", 0.01)
    return p


def sashes(p, half, bottom, top, y, curve=None):
    """A double-hung window, two panes over two. curve(x) is the height of its top."""
    middle, wide = (bottom + top) / 2, 0.055
    curve = curve or (lambda x: top)
    p.box(-half, -half + wide, y, y + 0.1, bottom, curve(half), "frame", 0.008)
    p.box(half - wide, half, y, y + 0.1, bottom, curve(half), "frame", 0.008)
    p.box(-half, half, y, y + 0.1, bottom, bottom + 0.09, "frame", 0.008)
    p.box(-half, half, y - 0.02, y + 0.06, middle - 0.03, middle + 0.03, "frame", 0.008)
    if curve(half) == top:
        p.box(-half, half, y, y + 0.06, top - 0.07, top, "frame", 0.008)
    p.box(-0.016, 0.016, y + 0.04, y + 0.075, bottom, middle, "frame")
    p.box(-0.016, 0.016, y, y + 0.035, middle, curve(0), "frame")
    p.quad([(-half, y + 0.06, bottom), (half, y + 0.06, bottom), (half, y + 0.06, middle), (-half, y + 0.06, middle)], "glass")
    p.quad([(-half, y + 0.02, middle), (half, y + 0.02, middle), (half, y + 0.02, top), (-half, y + 0.02, top)], "glass")


def room(p, half, bottom, top, y, deep=1.6):
    """What is seen through an upper window: a dim room, open to the front."""
    x0, x1, y1 = -half, half, y + deep
    p.quad([(x0, y1, bottom), (x1, y1, bottom), (x1, y1, top), (x0, y1, top)], "dark")
    p.quad([(x0, y, bottom), (x1, y, bottom), (x1, y1, bottom), (x0, y1, bottom)], "dark")
    p.quad([(x0, y1, top), (x1, y1, top), (x1, y, top), (x0, y, top)], "ceiling")
    p.quad([(x0, y, bottom), (x0, y1, bottom), (x0, y1, top), (x0, y, top)], "dark")
    p.quad([(x1, y1, bottom), (x1, y, bottom), (x1, y, top), (x1, y1, top)], "dark")


def window(name, rise):
    """A bay's window. rise is how high its head curves: 0 is flat, and OPEN - 0.1 is a half circle."""
    p = Part(name)
    half, top, apron, y = OPEN - 0.1, 3.3, 0.55, 0.24
    p.box(-OPEN, OPEN, -0.02, y + 0.2, 0, apron - 0.1, "paint")
    p.box(-half + 0.08, half - 0.08, -0.045, 0, 0.1, apron - 0.19, "paint", 0.022)
    p.moulding([(0.03, apron - 0.12), (0.08, apron - 0.1), (0.1, apron - 0.06), (0.1, apron - 0.01), (0.05, apron)], -OPEN, OPEN, "paint", back=y + 0.1)
    steps = sides(20, 8) if rise else 1
    inner = [(x, z if z else apron) for x, z in (arch(half, top - rise, top, steps) if rise else [(half, 0), (half, top), (-half, top), (-half, 0)])]
    outer = [(math.copysign(OPEN, x) if i in (0, len(inner) - 1) else max(-OPEN, min(OPEN, x * 1.35)), z if i in (0, len(inner) - 1) else UPPER)
             for i, (x, z) in enumerate(inner)]
    if rise:
        outer[1], outer[-2] = (OPEN, UPPER), (-OPEN, UPPER)
    p.band(inner, outer, 0.02, y + 0.1, "paint")
    if rise and Detail.full:  # a raised rim round the arch, and a keystone
        mid, ring = top - rise, []
        for grow in (0.0, 0.09):
            ring.append([(x * (1 + grow / half), mid + (z - mid) * (1 + grow / max(rise, 0.3)) if z > mid else z) for x, z in inner[1:-1]])
        p.band(ring[0], [(max(-OPEN, min(OPEN, x)), min(UPPER, z)) for x, z in ring[1]], -0.035, 0.04, "paint")
    if Detail.full:
        p.prism([(-0.1, top - 0.03), (0.06, top - 0.03), (0.06, UPPER), (-0.13, UPPER)], -0.09, 0.09, "paint", 0.012)
    curve = (lambda x: top - rise + rise * math.sqrt(max(0, 1 - (x / half) ** 2))) if rise else None
    sashes(p, half, apron, top, y, curve)
    room(p, half, apron, top, y + 0.11)
    return p


def blind(name, share):
    """A roller blind that is part of the way down."""
    p = Part(name)
    half, top, bottom = OPEN - 0.14, 3.28, 3.28 - 2.7 * share
    p.quad([(-half, 0.37, bottom), (half, 0.37, bottom), (half, 0.37, top), (-half, 0.37, top)], "blind")
    p.box(-half, half, 0.36, 0.38, bottom - 0.03, bottom, "blind")
    return p


def belt():
    """The cornice between two floors, one bay long."""
    p = Part("belt")
    p.moulding(MOULDINGS["belt"], -HALF, HALF, "paint")
    if Detail.full:
        for i in range(16):
            x = -HALF + (i + 0.5) * BAY / 16
            p.box(x - 0.042, x + 0.042, -0.26, -0.15, 0.445, 0.52, "paint")
    return p


def corner(name, side):
    """What a moulding needs beyond the end of its wall to meet the one round a square corner. side: -1 for the left end, 1 for the right."""
    p = Part(f"{name}_{'left' if side < 0 else 'right'}")
    steps = MOULDINGS[name]
    outline = [(0.1, steps[0][1])] + [(-out, z) for out, z in steps] + [(0.1, steps[-1][1])]
    n = len(outline)
    corners = [(0, y, z) for y, z in outline] + [(side * max(0, -y), y, z) for y, z in outline]
    p.solid(corners, [tuple(reversed(range(n))), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], "paint")
    return p


def scroll(depth, height):
    """The side of a bracket, as (y, z): deep at the top, and curling back to the wall below."""
    points = [(0.1, 0), (-0.05, 0)]
    steps = sides(12, 5)
    for i in range(steps + 1):
        t = i / steps
        points.append((-(0.07 + (depth - 0.07) * (t ** 1.7) + 0.05 * math.sin(t * 2 * math.pi)), height * (0.05 + 0.87 * t)))
    return points + [(-depth, height), (0.1, height)]


def crown():
    """The cornice at the top of a building, one bay long. 1.5 m high."""
    p = Part("crown")
    p.moulding(MOULDINGS["crown"], -HALF, HALF, "paint", back=0.35)
    for i in range(-1, 2):  # panels in the frieze
        p.box(i * 0.72 - 0.25, i * 0.72 + 0.25, -0.125, -0.05, 0.33, 0.8, "paint", 0.018)
    for i in range(8 if Detail.full else 0):
        x = -HALF + (i + 0.5) * BAY / 8
        p.box(x - 0.07, x + 0.07, -0.62, -0.15, 0.94, 1.045, "paint", 0.01)
    return p


def bracket():
    """A bracket under the crown, for each side of a bay."""
    p = Part("bracket")
    p.prism(scroll(0.72, 1.0), -0.13, 0.13, "paint", 0.014)
    p.prism([(y - 0.03, z) for y, z in scroll(0.7, 0.94)[2:]] + [(0, 0.94), (0, 0.1)], -0.05, 0.05, "paint")
    p.box(-0.16, 0.16, -0.76, 0, 1.0, 1.05, "paint", 0.01)
    return p


def pier():
    """The end of a front, from its edge to the first column. 0.5 m wide, with blocks like stone."""
    p = Part("pier")
    p.box(-0.25, 0.25, -0.02, 0.45, 0, UPPER, "paint")
    rows = 7
    for i in range(rows):
        z = i * UPPER / rows
        p.box(-0.25, 0.25, -0.07, 0.05, z + 0.02, z + UPPER / rows - 0.02, "paint", 0.018)
    return p


def spandrel():
    """A plain band between floors, for tall fronts where the cornice would be too much."""
    p = Part("spandrel")
    p.moulding(MOULDINGS["spandrel"], -HALF, HALF, "paint")
    p.box(-0.85, 0.85, -0.03, 0.02, 0.18, 0.51, "paint", 0.02)
    return p


def strip():
    """A broad flat pillar that runs on over the floors of a tall front. 1 m high."""
    p = Part("strip")
    p.box(-0.42, 0.42, -0.16, 0.45, 0, 1, "paint")
    p.box(-0.3, 0.3, -0.2, -0.1, 0, 1, "paint")
    return p


def brick_window():
    """A window in a brick wall: a hole of 1.15 x 2.25 m, with its stone sill and lintel."""
    p = Part("brick_window")
    half, top = 0.575, 2.25
    p.box(-half - 0.14, half + 0.14, -0.1, 0.25, -0.16, 0, "stone", 0.015)
    p.box(-half - 0.18, half + 0.18, -0.05, 0.25, top, top + 0.3, "stone", 0.012)
    p.moulding([(0.05, top + 0.26), (0.13, top + 0.3), (0.16, top + 0.36), (0.16, top + 0.39)], -half - 0.24, half + 0.24, "stone")
    for side in (-1, 1):
        x = side * half
        edge = [(x, 0, 0), (x, 0.25, 0), (x, 0.25, top), (x, 0, top)]
        p.quad(edge if side < 0 else edge[::-1], "brick")
    sashes(p, half, 0, top, 0.16)
    room(p, half, 0, top, 0.27)
    return p


# --- The ground floor ---

def shop_column():
    p = Part("shop_column")
    p.box(-0.24, 0.24, 0, 0.5, 0, GROUND, "paint", 0.01)
    p.box(-0.25, 0.25, -0.2, 0.05, -0.01, 0.16, "granite", 0.012)
    p.box(-0.23, 0.23, -0.18, 0.05, 0.16, 0.8, "paint", 0.012)
    p.box(-0.16, 0.16, -0.2, 0, 0.27, 0.69, "paint", 0.02)
    p.moulding([(0.18, 0.8), (0.2, 0.82), (0.2, 0.86), (0.14, 0.89)], -0.24, 0.24, "paint", back=0.05)
    p.box(-0.19, 0.19, -0.13, 0.05, 0.89, 3.75, "paint", 0.012)
    if Detail.full:
        for i in range(4):
            x = -0.12 + i * 0.08
            p.lathe([(0.026, 1.02), (0.026, 3.55)], "paint", x=x, y=-0.13, count=10, half=True)
    p.moulding([(0.13, 3.72), (0.17, 3.76), (0.17, 3.8), (0.13, 3.83), (0.13, 4.02), (0.16, 4.08), (0.22, 4.16), (0.24, 4.18), (0.24, 4.26), (0.2, 4.28), (0.2, GROUND)], -0.25, 0.25, "paint", back=0.05)
    p.box(-0.1, 0.1, -0.15, 0, 3.87, 3.98, "paint", 0.02)
    return p


def transom(p, y):
    """Small panes above the shop window or door."""
    p.box(-OPEN, OPEN, y - 0.07, y + 0.1, 3.1, 3.24, "frame", 0.012)
    for x in (-0.33, 0.33):
        p.box(x - 0.022, x + 0.022, y, y + 0.06, 3.24, GROUND - 0.08, "frame")
    p.quad([(-OPEN, y + 0.03, 3.24), (OPEN, y + 0.03, 3.24), (OPEN, y + 0.03, GROUND), (-OPEN, y + 0.03, GROUND)], "glass")
    p.box(-OPEN, OPEN, y, y + 0.08, GROUND - 0.08, GROUND - 0.006, "frame", 0.01)
    for x in (-1, 1):
        p.box(x * OPEN - 0.055, x * OPEN + 0.055, y, y + 0.08, 0.1, GROUND - 0.006, "frame", 0.01)


def shop_window():
    p = Part("shop_window")
    y = 0.2
    p.box(-OPEN, OPEN, y - 0.1, y + 0.3, 0, 0.14, "granite", 0.01)
    p.box(-OPEN, OPEN, y - 0.04, y + 0.3, 0.14, 0.52, "frame")
    for x in (-0.47, 0.47):
        p.box(x - 0.4, x + 0.4, y - 0.065, y, 0.2, 0.46, "frame", 0.018)
    p.box(-OPEN, OPEN, y - 0.09, y + 0.12, 0.52, 0.58, "frame", 0.012)
    p.quad([(-OPEN, y + 0.03, 0.58), (OPEN, y + 0.03, 0.58), (OPEN, y + 0.03, 3.1), (-OPEN, y + 0.03, 3.1)], "glass")
    transom(p, y)
    return p


def shop_door():
    """A pair of glass doors set back from the street, with slanting windows beside them."""
    p = Part("shop_door")
    y, back, half = 0.2, 1.15, 0.8
    p.box(-OPEN, OPEN, 0, back + 0.2, -0.02, 0.025, "granite")
    for side in (-1, 1):
        x0, x1 = side * OPEN, side * half
        def slant(z0, z1, material, thick):
            a, b = (x0, y), (x1, back)
            corners = [(x, yy + d, z) for z in (z0, z1) for (x, yy), d in ((a, 0), (b, 0), (b, thick), (a, thick))]
            p.solid(corners, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], material)

        slant(0.02, 0.5, "frame", 0.1)
        slant(3.0, 3.1, "frame", 0.1)
        glass = [(x0, y + 0.03, 0.5), (x1, back + 0.03, 0.5), (x1, back + 0.03, 3.0), (x0, y + 0.03, 3.0)]
        p.quad(glass if side < 0 else glass[::-1], "glass")
        p.box(min(x1, x1 - side * 0.06), max(x1, x1 - side * 0.06), back, back + 0.08, 0, 3.1, "frame", 0.01)
        c = side * 0.37  # the door
        for a, b, z0, z1 in ((-0.365, -0.27, 0.03, 2.35), (0.27, 0.365, 0.03, 2.35), (-0.27, 0.27, 0.03, 0.33), (-0.27, 0.27, 2.24, 2.35)):
            p.box(c + a, c + b, back + 0.01, back + 0.06, z0, z1, "frame", 0.008)
        p.quad([(c - 0.28, back + 0.035, 0.3), (c + 0.28, back + 0.035, 0.3), (c + 0.28, back + 0.035, 2.26), (c - 0.28, back + 0.035, 2.26)], "glass")
        p.tube([(side * 0.05, back + 0.01, 0.95), (side * 0.05, back - 0.06, 0.97), (side * 0.05, back - 0.06, 1.38), (side * 0.05, back + 0.01, 1.4)], 0.013, "brass")
    p.box(-half, half, back, back + 0.08, 2.36, 2.44, "frame", 0.01)
    p.quad([(-half, back + 0.03, 2.44), (half, back + 0.03, 2.44), (half, back + 0.03, 3.1), (-half, back + 0.03, 3.1)], "glass")
    p.quad([(-OPEN, back + 0.1, 3.11), (OPEN, back + 0.1, 3.11), (OPEN, y, 3.11), (-OPEN, y, 3.11)], "ceiling")  # a little above the edge of the frame
    transom(p, y)
    return p


def entry():
    """The door to the floors above: panelled wood, with a letter slot and bells."""
    p = Part("entry")
    y = 0.3
    p.box(-OPEN + 0.006, OPEN - 0.006, 0.006, 0.7, -0.02, 0.03, "granite")
    for side in (-1, 1):
        p.box(min(side * OPEN, side * 0.62), max(side * OPEN, side * 0.62), y - 0.12, y + 0.3, 0, GROUND, "paint")
        p.box(min(side * 0.9, side * 0.69), max(side * 0.9, side * 0.69), y - 0.145, y, 0.3, 2.9, "paint", 0.015)
    p.box(-0.62, 0.62, y - 0.08, y + 0.3, 3.05, 3.2, "paint", 0.015)
    p.box(-0.62, 0.62, y, y + 0.3, 2.45, 2.55, "frame", 0.01)
    p.quad([(-0.62, y + 0.04, 2.55), (0.62, y + 0.04, 2.55), (0.62, y + 0.04, 3.05), (-0.62, y + 0.04, 3.05)], "glass")
    p.quad([(-0.62, y + 0.3, 2.55), (0.62, y + 0.3, 2.55), (0.62, y + 0.3, 3.05), (-0.62, y + 0.3, 3.05)], "dark")
    p.box(-0.62, 0.62, y - 0.04, y + 0.3, 3.2, GROUND, "paint")
    p.box(-0.5, 0.5, y - 0.07, y, 3.35, GROUND - 0.2, "paint", 0.02)
    for side in (-1, 1):
        c = side * 0.31
        p.box(c - 0.305, c + 0.305, y + 0.06, y + 0.11, 0.03, 2.45, "door", 0.008)
        for z0, z1 in ((0.15, 0.62), (0.76, 1.3), (1.44, 2.32)):
            p.box(c - 0.2, c + 0.2, y + 0.035, y + 0.07, z0, z1, "door", 0.022)
    p.tube([(0.06, y + 0.07, 1.02), (0.06, y + 0.02, 1.02), (0.06, y, 1.02), (0.06, y - 0.03, 1.02), (0.06, y - 0.04, 1.02)], [0.012, 0.012, 0.03, 0.03, 0.01], "brass", count=12)
    p.box(-0.85, -0.74, y - 0.16, y - 0.12, 1.2, 1.55, "brass", 0.006)
    return p


def shutter():
    """A shop that is closed: a steel roller shutter."""
    p = Part("shutter")
    y, rows = 0.16, sides(44, 11)
    for i in range(rows):
        z0, z1 = 0.08 + i * 3.1 / rows, 0.08 + (i + 1) * 3.1 / rows
        p.prism([(y + 0.05, z0), (y + 0.02, z0), (y, (z0 * 2 + z1) / 3), (y, (z0 + z1 * 2) / 3), (y + 0.02, z1), (y + 0.05, z1)], -OPEN, OPEN, "steel")
    p.box(-OPEN, OPEN, y - 0.02, y + 0.06, 0, 0.09, "steel", 0.01)
    p.box(-OPEN, OPEN, y - 0.12, y + 0.3, 3.18, 3.62, "steel", 0.02)
    p.box(-OPEN, OPEN, y, y + 0.3, 3.62, GROUND, "frame")
    for x in (-1, 1):
        p.box(x * 0.93 - 0.04, x * 0.93 + 0.04, y - 0.05, y + 0.08, 0, 3.2, "steel", 0.008)
    return p


def sign_board():
    """A board for the shop's name, one bay long. It hangs over the cornice of the ground floor."""
    p = Part("sign_board")
    p.box(-HALF, HALF, -0.29, 0.0, 0.02, 0.5, "board", 0.01)
    return p


def awning():
    p = Part("awning")
    out, low, high, steps = 1.25, 2.62, 3.3, sides(8, 2)
    line = [(-0.02 - out * i / steps, high + (low - high) * i / steps - 0.05 * math.sin(math.pi * i / steps)) for i in range(steps + 1)]
    under = [(y, z - 0.008) for y, z in line]
    for a, b, c, d in zip(line, line[1:], under, under[1:]):
        p.quad([(-HALF, b[0], b[1]), (HALF, b[0], b[1]), (HALF, a[0], a[1]), (-HALF, a[0], a[1])], "cloth")
        p.quad([(-HALF, c[0], c[1]), (HALF, c[0], c[1]), (HALF, d[0], d[1]), (-HALF, d[0], d[1])], "cloth")
    y = line[-1][0]
    p.box(-HALF, HALF, y - 0.006, y + 0.002, low - 0.24, low, "cloth")
    p.tube([(-HALF, y + 0.02, low - 0.01), (HALF, y + 0.02, low - 0.01)], 0.014, "steel")
    for x in (-HALF + 0.06, HALF - 0.06):
        p.tube([(x, 0, low - 0.12), (x, y + 0.02, low - 0.02)], 0.012, "steel")
    return p


def fire_escape(name, stair):
    """One floor of a fire escape: a grating with a railing, and a stair down to the one below. 4.2 m from floor to floor."""
    p = Part(name)
    wide, out, rail = 1.75, 1.05, 0.92
    for i in range(sides(22, 6)):
        y = -out + (i + 0.5) * out / sides(22, 6)
        if Detail.full or i % 2 == 0:
            p.box(-wide, wide if y < -0.55 else 0.75, y - 0.014, y + 0.014, 0, 0.03, "iron")
    for x in (-wide, -0.6, 0.75, wide):
        p.box(x - 0.02, x + 0.02, -out, 0.05, -0.05, 0.0, "iron")
    for z in (0.1, rail):
        p.tube([(-wide, 0.02, z), (-wide, -out, z), (wide, -out, z), (wide, 0.02, z)], 0.016, "iron", count=6)
    bars = sides(28, 9)
    for i in range(bars + 1):
        x = -wide + 2 * wide * i / bars
        p.box(x - 0.007, x + 0.007, -out - 0.007, -out + 0.007, 0.0, rail, "iron")
    for i in range(1, sides(8, 3)):
        y = -out * i / sides(8, 3)
        for x in (-wide, wide):
            p.box(x - 0.007, x + 0.007, y - 0.007, y + 0.007, 0.0, rail, "iron")
    for x in (-wide + 0.1, wide - 0.1):  # struts to the wall
        p.tube([(x, -out + 0.1, -0.03), (x, 0.03, -0.85)], 0.016, "iron", count=6)
    if not stair:
        return p
    for y in (-0.48, -0.08):
        p.prism([(y - 0.015, 0), (y + 0.015, 0), (y + 0.015, 0.14), (y - 0.015, 0.14)], 0, 0.01, "iron")
        p.solid([(x, yy, z) for yy in (y - 0.01, y + 0.01) for x, z in ((wide - 0.05, 0.0), (wide + 0.1, 0.0), (-0.35, -4.2), (-0.5, -4.2))],
                [(0, 1, 2, 3), (4, 5, 6, 7), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], "iron")
    for i in range(1, sides(17, 9)):
        t = i / sides(17, 9)
        x, z = wide - 2.15 * t, -4.2 * t
        p.box(x - 0.08, x + 0.08, -0.48, -0.08, z - 0.01, z + 0.01, "iron")
    return p


# --- Parts for the real fronts, whose walls and mouldings the generator makes itself: see generator/city/portrait.py ---

WIDE, HIGH = 1.2, 2.4  # a sash; the generator scales it to its opening


def column_tall():
    """A column over two storeys, 8 m high, whose foot and capital keep their size."""
    p, y = Part("column_tall"), -0.03
    p.box(-0.24, 0.24, 0, 0.25, 0, 8, "paint", 0.01)
    p.box(-0.24, 0.24, -0.21, 0.05, 0, 0.3, "paint", 0.012)
    p.lathe([(0.2, 0.3), (0.215, 0.35), (0.2, 0.4), (0.17, 0.43), (0.185, 0.47), (0.165, 0.51)], "paint", y=y, half=True)
    p.lathe([(0.165, 0.51), (0.165, 3), (0.145, 7.3)], "paint", y=y, half=True)
    p.lathe([(0.145, 7.3), (0.165, 7.33), (0.14, 7.37), (0.15, 7.5), (0.18, 7.64), (0.22, 7.76)], "paint", y=y, half=True)
    if Detail.full:
        for z, out in ((7.38, 0.16), (7.52, 0.18)):  # leaves
            for i in range(5):
                a = math.pi * (1 + (i + 0.5) / 5)
                x, yy = out * math.cos(a), y + out * math.sin(a)
                p.box(x - 0.03, x + 0.03, yy - 0.03, yy + 0.03, z, z + 0.16, "paint", 0.012)
    p.box(-0.25, 0.25, -0.25, 0.05, 7.76, 7.88, "paint", 0.012)
    p.box(-0.23, 0.23, -0.2, 0.05, 7.88, 8, "paint", 0.01)
    return p


def sash(name, across, panes, high=0.5, middle=True):
    """Windows side by side in one opening. panes: how many across and up each half is divided. high: where the halves meet. The room behind is part of it."""
    p, y, top = Part(name), 0.17, HIGH
    half, step, rail = WIDE / 2, WIDE / across, 0.045
    for i in range(across):
        x0, x1 = -half + i * step, -half + (i + 1) * step
        cut = top * high
        for a, b, back in ((0, cut, 0.045), (cut, top, 0.0)):
            f = y + (back if middle else 0)
            p.box(x0, x0 + rail, f, f + 0.06, a, b, "frame", 0.006)
            p.box(x1 - rail, x1, f, f + 0.06, a, b, "frame", 0.006)
            p.box(x0, x1, f, f + 0.06, a, a + (0.07 if a == 0 else rail), "frame", 0.006)
            p.box(x0, x1, f, f + 0.06, b - rail, b, "frame", 0.006)
            for k in range(1, panes[0]):
                x = x0 + step * k / panes[0]
                p.box(x - 0.011, x + 0.011, f + 0.01, f + 0.045, a, b, "frame")
            for k in range(1, panes[1]):
                z = a + (b - a) * k / panes[1]
                p.box(x0, x1, f + 0.01, f + 0.045, z - 0.011, z + 0.011, "frame")
            p.quad([(x0, f + 0.03, a), (x1, f + 0.03, a), (x1, f + 0.03, b), (x0, f + 0.03, b)], "glass")
    room(p, half, 0, top, y + 0.13)
    return p


def shade(name, share):
    """A roller blind behind a sash."""
    p, half, bottom = Part(name), WIDE / 2 - 0.04, HIGH * (1 - share)
    p.quad([(-half, 0.285, bottom), (half, 0.285, bottom), (half, 0.285, HIGH), (-half, 0.285, HIGH)], "blind")
    return p


def balusters():
    """One metre of balustrade, 0.6 m high."""
    p = Part("balusters")
    p.box(-0.5, 0.5, -0.19, 0.0, 0, 0.08, "paint", 0.01)
    p.box(-0.5, 0.5, -0.21, 0.02, 0.5, 0.6, "paint", 0.012)
    for i in range(5):
        p.lathe([(0.035, 0.08), (0.055, 0.14), (0.07, 0.22), (0.035, 0.34), (0.03, 0.42), (0.05, 0.5)], "paint", x=-0.4 + i * 0.2, y=-0.095, count=12)
    return p


def real_parts():
    return [column_tall(), sash("sash_one", 1, (1, 1)), sash("sash_two", 1, (2, 1)), sash("sash_six", 1, (3, 2)), sash("sash_pair", 2, (1, 1)), sash("sash_three", 3, (1, 1)),
            sash("sash_grid", 2, (4, 2), 0.72), sash("sash_plain", 1, (1, 1), 0.2, False), sash("sash_bronze", 3, (1, 1), 0.68, False), shade("shade_low", 0.7), shade("shade_high", 0.3), balusters()]


def parts():
    half_circle = OPEN - 0.1
    return [column(True), column(False), window("window_flat", 0), window("window_low", 0.35), window("window_round", half_circle), blind("blind_low", 0.75), blind("blind_high", 0.3),
            *(corner(name, side) for name in MOULDINGS for side in (-1, 1)), belt(), crown(), bracket(), pier(), spandrel(), strip(), brick_window(), shop_column(), shop_window(), shop_door(), entry(), shutter(), sign_board(), awning(),
            fire_escape("fire_escape", True), fire_escape("fire_landing", False), *real_parts()]
