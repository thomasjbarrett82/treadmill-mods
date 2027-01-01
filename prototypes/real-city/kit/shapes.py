"""Simple solids for the kit, as lists of corners and faces. x is right along the wall, y goes into the building, z is up; metres.

Everything is made twice: in full, and again with Detail.full = False for use further away."""
import math

import bmesh
import bpy


class Detail:
    full = True


def sides(full, far):
    return full if Detail.full else far


class Part:
    """Collects solids, and becomes one Blender object with a material for each name used."""

    def __init__(self, name):
        self.name, self.mesh, self.materials, self.cards = name, bmesh.new(), [], []

    def slot(self, material):
        if material not in self.materials:
            self.materials.append(material)
        return self.materials.index(material)

    def solid(self, corners, faces, material, bevel=0.0):
        """Adds a closed shape. bevel rounds its edges, which is what catches the light close by."""
        bm = bmesh.new()
        points = [bm.verts.new(c) for c in corners]
        for face in faces:
            if len(set(face)) >= 3:
                bm.faces.new([points[i] for i in face])
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        if all(len(e.link_faces) == 2 for e in bm.edges):
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)  # a closed shape needs no care about the order of its corners
        if bevel and Detail.full:
            sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(40)]
            bmesh.ops.bevel(bm, geom=sharp, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
        self._take(bm, material)

    def _take(self, bm, material):
        index, copies = self.slot(material), {}
        for vertex in bm.verts:
            copies[vertex] = self.mesh.verts.new(vertex.co)
        for face in bm.faces:
            try:
                self.mesh.faces.new([copies[v] for v in face.verts]).material_index = index
            except ValueError:
                pass
        bm.free()

    def box(self, x0, x1, y0, y1, z0, z1, material, bevel=0.0):
        corners = [(x, y, z) for z in (z0, z1) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]
        self.solid(corners, [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], material, bevel)

    def quad(self, corners, material):
        """One face, seen from the side on which its corners run anticlockwise."""
        self.solid(corners, [tuple(range(len(corners)))], material)

    def card(self, corners, normal, material):
        """A flat picture that is seen from both sides, such as leaves. normal is used for its light, so that a crown looks round."""
        vertices = [self.mesh.verts.new(c) for c in corners]
        face = self.mesh.faces.new(vertices)
        face.material_index = self.slot(material)
        self.cards.append((face, normal))

    def prism(self, outline, x0, x1, material, bevel=0.0):
        """An outline of (y, z) points drawn out along x. Seen from the right (+x) it runs anticlockwise."""
        n = len(outline)
        corners = [(x, y, z) for x in (x0, x1) for y, z in outline]
        faces = [tuple(reversed(range(n))), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        self.solid(corners, faces, material, bevel)

    def moulding(self, steps, x0, x1, material, back=0.3):
        """A moulding along x from (how far it sticks out, height) points, listed from the bottom up."""
        self.prism([(back, steps[0][1])] + [(-out, z) for out, z in steps] + [(back, steps[-1][1])], x0, x1, material)

    def lathe(self, steps, material, x=0.0, y=0.0, count=24, flutes=0, half=False):
        """A round shape from (radius, height) points, listed from the bottom up. With half, only the side that faces the street."""
        count = count if Detail.full else max(6, count // 3)
        turn = math.pi if half else 2 * math.pi
        around = count + 1 if half else count
        corners = []
        for radius, z in steps:
            for i in range(around):
                a = math.pi + turn * i / count
                r = radius * (1 - 0.07 * (0.5 + 0.5 * math.cos(a * flutes))) if flutes and Detail.full else radius
                corners.append((x + r * math.cos(a), y + r * math.sin(a), z))
        faces = []
        for s in range(len(steps) - 1):
            for i in range(count):
                j = (i + 1) % around
                faces.append((s * around + i, s * around + j, (s + 1) * around + j, (s + 1) * around + i))
        if not half:
            faces.append(tuple(reversed(range(around))))
            faces.append(tuple(range((len(steps) - 1) * around, len(steps) * around)))
        self.solid(corners, faces, material)

    def tube(self, points, radius, material, count=8):
        """A round bar through the points. radius may be one number or one for each point."""
        from mathutils import Vector
        points = [Vector(p) for p in points]
        radii = radius if isinstance(radius, (list, tuple)) else [radius] * len(points)
        count = count if Detail.full else max(3, count // 2)
        corners, up = [], Vector((0.123, 0.456, 0.882)).normalized()
        for i, p in enumerate(points):
            along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            side = along.cross(up).normalized()
            other = side.cross(along)
            corners += [tuple(p + (side * math.cos(a) + other * math.sin(a)) * radii[i]) for a in (2 * math.pi * k / count for k in range(count))]
        faces = [(s * count + (k + 1) % count, s * count + k, (s + 1) * count + k, (s + 1) * count + (k + 1) % count)
                 for s in range(len(points) - 1) for k in range(count)]
        faces += [tuple(range(count)), tuple(reversed(range((len(points) - 1) * count, len(points) * count)))]
        self.solid(corners, faces, material)

    def band(self, inner, outer, y0, y1, material):
        """The space between two lines of (x, z) points with as many points each, from y0 (front) back to y1. Both run anticlockwise as seen from the street."""
        n = len(inner)
        corners = [(x, y, z) for y in (y0, y1) for line in (inner, outer) for x, z in line]
        faces = []
        for i in range(n - 1):
            a, b, c, d = i, i + 1, n + i + 1, n + i
            faces += [(a, d, c, b), (2 * n + b, 2 * n + c, 2 * n + d, 2 * n + a), (a, b, 2 * n + b, 2 * n + a), (c, d, 2 * n + d, 2 * n + c)]
        faces += [(0, 2 * n, 3 * n, n), (n - 1, 2 * n - 1, 4 * n - 1, 3 * n - 1)]
        self.solid(corners, faces, material)

    def finish(self, collection, smooth=32):
        """Makes the Blender object, with uv in metres from the side that each face is turned to."""
        bm = self.mesh
        if not self.cards:
            bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
        layer = bm.loops.layers.uv.new("UVMap")
        for face in bm.faces:
            n = [abs(v) for v in face.normal]
            for loop in face.loops:
                x, y, z = loop.vert.co
                loop[layer].uv = (x, y) if n[2] >= max(n[0], n[1]) else (y, z) if n[0] > n[1] else (x, z)
            face.smooth = True
        bm.faces.index_update()
        lit = {face.index: normal for face, normal in self.cards}
        for face, _ in self.cards:
            for loop, uv in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
                loop[layer].uv = uv
        data = bpy.data.meshes.new(self.name)
        bm.to_mesh(data)
        bm.free()
        for name in self.materials:
            data.materials.append(bpy.data.materials.get(name) or bpy.data.materials.new(name))
        data.set_sharp_from_angle(angle=math.radians(smooth))
        if lit:
            normals = [tuple(n.vector) for n in data.corner_normals]
            for face in data.polygons:
                if face.index in lit:
                    for loop in face.loop_indices:
                        normals[loop] = tuple(lit[face.index])
            data.normals_split_custom_set(normals)
        thing = bpy.data.objects.new(self.name, data)
        collection.objects.link(thing)
        return thing


def arch(half, spring, top, steps):
    """Points from right to left over an opening: straight up the sides, and a curve from spring to top."""
    points = [(half, 0.0)]
    for i in range(steps + 1):
        a = math.pi * i / steps
        points.append((half * math.cos(a), spring + (top - spring) * math.sin(a)))
    return points + [(-half, 0.0)]
