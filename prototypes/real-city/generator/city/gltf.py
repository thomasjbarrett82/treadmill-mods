"""Writes meshes as binary glTF, which has y up: x stays east, and north becomes -z."""
import json
import os
import struct

import numpy as np


def turn(vectors):
    """From x east, y north, z up to glTF's axes."""
    return np.column_stack([vectors[:, 0], vectors[:, 2], -vectors[:, 1]])


def write(path, meshes, extras=None):
    """meshes: {name: Mesh}. Each becomes one node, and one material with the same name."""
    views, accessors, nodes, gltf_meshes, materials, blob = [], [], [], [], [], bytearray()

    def accessor(array, kind, component, target, limits=False):
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": array.nbytes, "target": target})
        blob.extend(array.tobytes())
        blob.extend(b"\0" * (-len(blob) % 4))
        entry = {"bufferView": len(views) - 1, "componentType": component, "count": len(array), "type": kind}
        if limits:
            entry |= {"min": array.min(axis=0).tolist(), "max": array.max(axis=0).tolist()}
        accessors.append(entry)
        return len(accessors) - 1

    for name, mesh in meshes.items():
        positions, normals, uv = mesh.arrays()
        if not len(positions):
            continue
        # Corners that are the same are shared.
        # Our v grows upwards, and glTF's downwards.
        rows = np.column_stack([turn(positions), turn(normals), uv[:, 0], 1 - uv[:, 1]]).astype("<f4")
        rows, index = np.unique(rows.round(4) + 0.0, axis=0, return_inverse=True)
        attributes = {
            "POSITION": accessor(np.ascontiguousarray(rows[:, :3]), "VEC3", 5126, 34962, limits=True),
            "NORMAL": accessor(np.ascontiguousarray(rows[:, 3:6]), "VEC3", 5126, 34962),
            "TEXCOORD_0": accessor(np.ascontiguousarray(rows[:, 6:]), "VEC2", 5126, 34962),
        }
        indices = accessor(index.reshape(-1).astype("<u4"), "SCALAR", 5125, 34963)
        materials.append({"name": name})
        gltf_meshes.append({"name": name, "primitives": [{"attributes": attributes, "indices": indices, "material": len(materials) - 1}]})
        nodes.append({"name": name, "mesh": len(gltf_meshes) - 1})

    document = {
        "asset": {"version": "2.0", "generator": "real-city", "extras": extras or {}}, "scene": 0, "scenes": [{"nodes": list(range(len(nodes)))}],
        "nodes": nodes, "meshes": gltf_meshes, "materials": materials, "accessors": accessors, "bufferViews": views, "buffers": [{"byteLength": len(blob)}],
    }
    text = json.dumps(document, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    part = path.with_name(path.name + ".part")  # so that an interrupted run leaves no half a city
    with open(part, "wb") as file:
        file.write(struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(text) + 8 + len(blob)))
        file.write(struct.pack("<I4s", len(text), b"JSON") + text)
        file.write(struct.pack("<I4s", len(blob), b"BIN\0") + blob)
    os.replace(part, path)
