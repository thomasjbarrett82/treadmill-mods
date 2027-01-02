"""What stands in the street. z = 0 is the sidewalk, and the road is towards -y."""
import math
import random

from mathutils import Vector

from shapes import Detail, Part, sides


def lamp():
    """A cast-iron lamp post with a crook, 7.3 m high. The lantern hangs over the road."""
    p = Part("lamp")
    p.lathe([(0.27, 0), (0.27, 0.1), (0.235, 0.14), (0.235, 0.2), (0.2, 0.26), (0.19, 0.75), (0.21, 0.8), (0.21, 0.85), (0.15, 0.92), (0.13, 1.1), (0.14, 1.14), (0.1, 1.2)], "iron", count=sides(32, 24), flutes=8)
    p.lathe([(0.088, 1.2), (0.062, 5.6)], "iron", count=sides(40, 24), flutes=10)
    for z in (2.4, 5.6):
        p.lathe([(0.06, z - 0.05), (0.1, z - 0.02), (0.1, z + 0.03), (0.06, z + 0.07)], "iron", count=20)
    crook = [(0, 0, 5.6)] + [(0, -0.62 + 0.62 * math.cos(a), 6.45 + 0.68 * math.sin(a)) for a in [math.pi * i / 16 for i in range(17)]] + [(0, -1.24, 6.3)]
    p.tube(crook, [0.055 - 0.0012 * i for i in range(len(crook))], "iron", count=10)
    if Detail.full:
        p.tube([(0, -0.05 - 0.26 * (1 - t) * math.cos(6 * t) - 0.24, 6.3 + 0.28 * (1 - t) * math.sin(6 * t)) for t in [i / 24 for i in range(23)]], 0.018, "iron", count=6)
    p.lathe([(0.03, 6.34), (0.07, 6.28), (0.08, 6.2), (0.2, 6.1), (0.25, 6.02), (0.25, 5.97)][::-1], "iron", y=-1.24, count=24)
    p.lathe([(0.02, 5.72), (0.13, 5.78), (0.2, 5.88), (0.215, 5.965)], "lantern", y=-1.24, count=20)
    return p


def signal():
    """A traffic light on a post at a corner, with its arm over the road."""
    p = Part("signal")
    p.lathe([(0.24, 0), (0.24, 0.35), (0.2, 0.42), (0.1, 0.5), (0.1, 0.55)], "steel", count=8)
    p.lathe([(0.085, 0.5), (0.065, 5.9), (0.03, 5.95)], "steel", count=14)
    p.tube([(0, 0, 5.3), (0, -1.5, 5.75), (0, -4.2, 5.85)], [0.05, 0.042, 0.034], "steel")
    for x, y, z, yaw in ((0, -4.1, 5.05, 0), (0.0, -0.16, 2.9, 1)):
        p.box(x - 0.17, x + 0.17, y - 0.12, y + 0.12, z - 0.5, z + 0.5, "yellow", 0.02)
        for i, lit in enumerate(("light_off", "light_off", "light_green")):
            c = z + 0.32 - 0.32 * i
            for front in (-1, 1):  # towards both ends of the street
                hood = [(x + front * (0.17 + d), y + 0.125 * math.cos(a), c + 0.125 * math.sin(a)) for d in (0.0, 0.17) for a in [math.pi * k / 8 for k in range(9)]]
                faces = [(k, k + 1, 10 + k, 9 + k) for k in range(8)]
                p.solid(hood, faces, "yellow")  # seen from both sides
                p.solid(hood, [f[::-1] for f in faces], "yellow")
                disc = [(x + front * 0.175, y + 0.1 * math.cos(a), c + 0.1 * math.sin(a)) for a in [2 * math.pi * k / 14 for k in range(14)]]
                p.quad(disc if front > 0 else disc[::-1], lit)
    p.box(-0.5, 0.5, -0.012, 0.012, 3.55, 3.8, "green")
    return p


def hydrant():
    p = Part("hydrant")
    p.lathe([(0.17, 0), (0.17, 0.05), (0.115, 0.06), (0.11, 0.1), (0.1, 0.12), (0.1, 0.5), (0.135, 0.52), (0.135, 0.56), (0.11, 0.58)], "iron", count=20)
    p.lathe([(0.11, 0.58), (0.115, 0.62), (0.1, 0.69), (0.06, 0.74), (0.03, 0.755), (0.03, 0.8)], "silver", count=20)
    p.tube([(-0.17, 0, 0.42), (0.17, 0, 0.42)], 0.045, "iron", count=14)
    p.tube([(-0.2, 0, 0.42), (-0.15, 0, 0.42)], 0.058, "silver", count=6)
    p.tube([(0.15, 0, 0.42), (0.2, 0, 0.42)], 0.058, "silver", count=6)
    p.tube([(0, 0, 0.36), (0, -0.16, 0.36)], 0.07, "iron", count=16)
    p.tube([(0, -0.15, 0.36), (0, -0.21, 0.36)], 0.085, "silver", count=6)
    return p


def bin_():
    """A wire basket."""
    p = Part("bin")
    bars = sides(40, 14)
    for i in range(bars):
        a = 2 * math.pi * i / bars
        p.tube([(0.22 * math.cos(a), 0.22 * math.sin(a), 0.03), (0.3 * math.cos(a), 0.3 * math.sin(a), 0.9)], 0.006, "green", count=4)
    for r, z, thick in ((0.22, 0.04, 0.012), (0.255, 0.35, 0.009), (0.282, 0.66, 0.009), (0.3, 0.9, 0.018)):
        p.tube([(r * math.cos(a), r * math.sin(a), z) for a in [2 * math.pi * k / 24 for k in range(25)]], thick, "green", count=6)
    p.lathe([(0.19, 0.05), (0.215, 0.3), (0.235, 0.56), (0.18, 0.62)], "bag", count=16)
    return p


def rack():
    """A round bicycle stand."""
    p = Part("rack")
    p.tube([(0.36 * math.cos(a), 0, 0.5 + 0.36 * math.sin(a)) for a in [2 * math.pi * k / 32 for k in range(33)]], 0.03, "steel", count=10)
    p.tube([(-0.36, 0, 0.5), (0.36, 0, 0.5)], 0.022, "steel")
    p.box(-0.06, 0.06, -0.04, 0.04, 0, 0.16, "steel", 0.008)
    return p


def mailbox():
    p = Part("mailbox")
    curve = [(-0.27 * math.cos(a), 1.0 + 0.27 * math.sin(a)) for a in [math.pi * i / 14 for i in range(15)]]
    p.prism([(-0.27, 0.16), (0.27, 0.16)] + [(y, z) for y, z in reversed(curve)], -0.27, 0.27, "blue", 0.01)
    for x in (-0.22, 0.22):
        for y in (-0.22, 0.22):
            p.box(x - 0.03, x + 0.03, y - 0.03, y + 0.03, 0, 0.17, "blue")
    p.box(-0.2, 0.2, 0.2, 0.3, 1.02, 1.1, "blue", 0.01)
    return p


def pit():
    """The square of earth around a street tree, with a low fence. 1.5 x 1.5 m."""
    p = Part("pit")
    p.quad([(-0.72, -0.72, 0.015), (0.72, -0.72, 0.015), (0.72, 0.72, 0.015), (-0.72, 0.72, 0.015)], "earth")
    for a, b in (((-0.75, -0.75), (-0.75, 0.75)), ((-0.75, 0.75), (0.75, 0.75)), ((0.75, 0.75), (0.75, -0.75))):  # open towards the road
        for z in (0.12, 0.44):
            p.tube([(*a, z), (*b, z)], 0.011, "iron", count=6)
        count = sides(9, 5)
        for i in range(count + 1):
            x, y = a[0] + (b[0] - a[0]) * i / count, a[1] + (b[1] - a[1]) * i / count
            p.box(x - 0.008, x + 0.008, y - 0.008, y + 0.008, 0, 0.5, "iron")
    return p


def manhole():
    p = Part("manhole")
    p.lathe([(0.4, -0.02), (0.4, 0.02)], "iron", count=36)  # clear of a sloping road
    if Detail.full:
        for r in (0.1, 0.2, 0.3):
            p.lathe([(r + 0.03, 0.02), (r + 0.026, 0.026)], "iron", count=28)
    return p


def hatch():
    """Steel doors over a cellar stair, flat in the sidewalk against the wall. 1.6 x 1.3 m."""
    p = Part("hatch")
    for side in (-1, 1):
        p.box(min(side * 0.01, side * 0.78), max(side * 0.01, side * 0.78), -1.3, -0.04, 0, 0.03, "steel", 0.006)
        if Detail.full:
            for i in range(9):
                for j in range(15):
                    x, y = side * (0.06 + i * 0.083), -1.25 + j * 0.083
                    d = 0.022 if (i + j) % 2 else -0.022
                    p.solid([(x - 0.022, y - d, 0.03), (x + 0.003, y - 0.003, 0.03), (x + 0.022, y + d, 0.03), (x - 0.003, y + 0.003, 0.03), (x, y, 0.035)],
                            [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)] if d > 0 else [(0, 4, 3), (3, 4, 2), (2, 4, 1), (1, 4, 0)], "steel")
        p.box(side * 0.12 - 0.05, side * 0.12 + 0.05, -0.7, -0.67, 0.03, 0.05, "steel")
    return p


def tank():
    """A wooden water tank on a steel frame, for a roof. 7 m high."""
    p = Part("tank")
    for x in (-1.2, 1.2):
        for y in (-1.2, 1.2):
            p.box(x - 0.08, x + 0.08, y - 0.08, y + 0.08, 0, 2.6, "iron")
    for a, b in (((-1.2, -1.2), (1.2, -1.2)), ((1.2, -1.2), (1.2, 1.2)), ((1.2, 1.2), (-1.2, 1.2)), ((-1.2, 1.2), (-1.2, -1.2))):
        p.tube([(*a, 0.3), (*b, 2.4)], 0.03, "iron", count=4)
        p.tube([(*b, 0.3), (*a, 2.4)], 0.03, "iron", count=4)
    p.box(-1.7, 1.7, -1.7, 1.7, 2.5, 2.75, "wood")
    p.lathe([(1.75, 2.75), (1.65, 5.7)], "wood", count=28)
    for i in range(7):
        p.lathe([(1.765 - 0.014 * i, 2.95 + i * 0.4), (1.765 - 0.014 * i, 2.99 + i * 0.4)], "iron", count=28)
    p.lathe([(1.8, 5.68), (0.06, 6.9)], "tar", count=28)
    return p


def tree(name, seed, height=8.5):
    """A street tree, 8.5 m high, with an open crown that starts above people's heads."""
    p, rng = Part(name), random.Random(seed)
    cards = []

    def grow(start, way, length, radius, level):
        points, radii, place, steps = [start], [radius], Vector(start), 7 if level == 0 else 5
        for i in range(steps):
            wander = (0.05, 0.16, 0.24, 0.3)[level]
            way = (way + Vector((rng.uniform(-wander, wander), rng.uniform(-wander, wander), rng.uniform(-wander, wander) + (0.1 if level else 0)))).normalized()
            place = place + way * length / steps
            points.append(tuple(place))
            radii.append(radius * (1 - 0.62 * (i + 1) / steps))
        if level < 2 or (Detail.full and level < 3 and radius > 0.012):
            p.tube(points, radii, "bark", count=(12, 8, 5, 4)[level])
        if level == 3 or (level == 2 and not Detail.full):
            return points
        children = (9, 5, 3)[level]
        for c in range(children):
            t = (0.36 + 0.62 * c / (children - 1)) if level == 0 else 0.3 + 0.68 * (c + rng.random() * 0.5) / children
            at = Vector(points[min(steps, int(t * steps))]).lerp(Vector(points[min(steps, int(t * steps) + 1)]), t * steps % 1)
            turn, lean = c * 2.4 + rng.uniform(-0.4, 0.4), rng.uniform(0.7, 1.05) if level == 0 else rng.uniform(0.5, 1.0)
            side = way.orthogonal().normalized()
            other = way.cross(side)
            out = (way * math.cos(lean) + (side * math.cos(turn) + other * math.sin(turn)) * math.sin(lean)).normalized()
            reach = (height * 0.36 * (1.12 - 0.55 * max(0, t - 0.4)), length * 0.52, length * 0.55)[level]
            line = grow(tuple(at), out, reach, radius * (0.42, 0.45, 0.5)[level], level + 1)
            if level >= 1:
                for q in (line[len(line) // 2], line[-1]) if level == 2 else (line[-1],):
                    cards.append(Vector(q))
        return points

    grow((0, 0, -0.1), Vector((0, 0, 1)), height * 0.8, 0.13, 0)
    middle = Vector((0, 0, height * 0.62))
    for place in cards:
        for _ in range(2 if Detail.full else 3):
            size = rng.uniform(0.36, 0.6) * (1 if Detail.full else 1.5)
            facing = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0.8, 0.8))).normalized()
            side = facing.orthogonal().normalized()
            other = facing.cross(side)
            turn = rng.uniform(0, 6.28)
            a, b = side * math.cos(turn) + other * math.sin(turn), other * math.cos(turn) - side * math.sin(turn)
            c = place + Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), rng.uniform(-0.15, 0.2)))
            p.card([c - a * size - b * size, c + a * size - b * size, c + a * size + b * size, c - a * size + b * size], (c - middle).normalized(), "leaves")
    return p


def parts():
    return [lamp(), signal(), hydrant(), bin_(), rack(), mailbox(), pit(), manhole(), hatch(), tank(), tree("tree_a", 11), tree("tree_b", 23), tree("tree_c", 37)]
