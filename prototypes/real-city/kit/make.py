"""Makes the kit of parts: blender -b --factory-startup --python make.py -- OUTPUT_FOLDER

Writes kit.glb with every part twice ("lamp" and "lamp_far"), the pictures of the shop interiors, and far.jpg, a picture of one
bay that stands in for whole fronts further away."""
from pathlib import Path
import math
import sys

sys.path.insert(0, str(Path(__file__).parent))

import bpy
from mathutils import Vector

import facade
import inside
from shapes import Detail
import street

COLOURS = {  # of the interiors, for working out their light
    "in_white": (0.82, 0.81, 0.78), "in_floor": (0.33, 0.21, 0.12), "in_wood": (0.38, 0.24, 0.13), "in_black": (0.03, 0.03, 0.035), "in_brass": (0.55, 0.4, 0.17),
    "in_red": (0.45, 0.06, 0.05), "in_navy": (0.05, 0.09, 0.24), "in_ochre": (0.62, 0.38, 0.08), "in_green": (0.1, 0.24, 0.14), "in_grey": (0.35, 0.36, 0.38), "in_cream": (0.78, 0.7, 0.55),
}
FAR = {"paint": (0.8, 0.8, 0.8), "frame": (0.06, 0.06, 0.06), "glass": None, "dark": (0.02, 0.022, 0.025), "ceiling": (0.1, 0.1, 0.1), "blind": (0.6, 0.57, 0.5), "granite": (0.35, 0.35, 0.35)}


def shade(name, colour, light=0.0):
    material = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    end = nodes.new("ShaderNodeOutputMaterial")
    if colour is None:  # a dim mirror: this is how windows look from far
        surface = nodes.new("ShaderNodeEmission")
        surface.inputs["Color"].default_value = (0.1, 0.12, 0.145, 1)
    elif light:
        surface = nodes.new("ShaderNodeEmission")
        surface.inputs["Color"].default_value, surface.inputs["Strength"].default_value = (*colour, 1), light
    else:
        surface = nodes.new("ShaderNodeBsdfPrincipled")
        surface.inputs["Base Color"].default_value, surface.inputs["Roughness"].default_value = (*colour, 1), 0.7
    material.node_tree.links.new(surface.outputs[0], end.inputs["Surface"])
    return material


def cycles(samples):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples, scene.cycles.use_denoising = samples, True
    scene.view_settings.view_transform = "Standard"
    scene.world = scene.world or bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    sky = scene.world.node_tree.nodes.get("Background") or scene.world.node_tree.nodes.new("ShaderNodeBackground")
    preferences = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            preferences.compute_device_type = kind
            preferences.get_devices()
            for device in preferences.devices:
                device.use = device.type == kind
            if any(d.use for d in preferences.devices):
                scene.cycles.device = "GPU"
                break
        except TypeError:
            continue
    return scene, sky


def bake(thing, folder):
    """Works out the light in a shop, and keeps it as a picture on a single material."""
    scene, sky = cycles(160)
    sky.inputs["Color"].default_value, sky.inputs["Strength"].default_value = (0.75, 0.85, 1, 1), 0.35
    for name, colour in COLOURS.items():
        shade(name, colour)
    shade("in_lamp", (1, 0.86, 0.68), 24)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = thing
    thing.select_set(True)
    uv = thing.data.uv_layers["UVMap"]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.002)
    bpy.ops.object.mode_set(mode="OBJECT")
    uv.active_render = True
    picture = bpy.data.images.new(thing.name, 2048, 2048)
    for slot in thing.material_slots:
        node = slot.material.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = picture
        slot.material.node_tree.nodes.active = node
    others = [o for o in scene.objects if o is not thing and not o.hide_render]
    for other in others:
        other.hide_render = True
    scene.render.bake.margin = 4
    bpy.ops.object.bake(type="COMBINED")
    for other in others:
        other.hide_render = False
    scene.render.image_settings.file_format, scene.render.image_settings.quality = "JPEG", 90
    picture.save_render(str(folder / f"{thing.name}.jpg"))
    lit = bpy.data.materials.new(thing.name)
    thing.data.materials.clear()
    thing.data.materials.append(lit)
    for face in thing.data.polygons:
        face.material_index = 0


def picture_of_a_bay(things, folder):
    """Two floors of four bays from straight ahead. The lower one is a shop."""
    scene, sky = cycles(64)
    sky.inputs["Color"].default_value, sky.inputs["Strength"].default_value = (1, 1, 1, 1), 0.45
    for name, colour in FAR.items():
        shade(name, colour)
    for thing in things.values():
        thing.hide_render = True
    made = []
    def put(name, x, z, tall=1.0):
        copy = bpy.data.objects.new("copy", things[name].data)
        copy.location, copy.scale = (x, 0, z), (1, 1, tall)
        scene.collection.objects.link(copy)
        made.append(copy)
    for i in range(-1, 5):
        for side in ((0, 1) if i == 4 else (0,)):
            put("shop_column", (i + side) * 2.4, 0)
            put("column_flat", (i + side) * 2.4, 5.1)
        put("shop_door" if i == 2 else "shop_window", i * 2.4 + 1.2, 0)
        put("window_low", i * 2.4 + 1.2, 5.1)
        if i % 3 == 1:
            put("blind_low", i * 2.4 + 1.2, 5.1)
        put("belt", i * 2.4 + 1.2, 4.4)
        put("belt", i * 2.4 + 1.2, 8.6)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.rotation_euler = 1.3, (math.radians(50), 0, math.radians(-35))
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", 9.6
    camera.location, camera.rotation_euler = (4.8, -20, 0), (math.radians(90), 0, 0)
    for extra in (sun, camera):
        scene.collection.objects.link(extra)
    scene.camera = camera
    scene.render.image_settings.file_format, scene.render.image_settings.quality = "JPEG", 90
    for name, bottom, tall in (("far_shop", 0, 5.1), ("far", 5.1, 4.2)):
        camera.location.z = bottom + tall / 2
        scene.render.resolution_x, scene.render.resolution_y = 1024, round(1024 * tall / 9.6)
        scene.render.filepath = str(folder / f"{name}.jpg")
        bpy.ops.render.render(write_still=True)
    for thing in made + [sun, camera]:
        bpy.data.objects.remove(thing)
    for thing in things.values():
        thing.hide_render = False


def main():
    folder = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
    (folder / "textures").mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    collection = bpy.context.scene.collection
    things = {}
    for full in (True, False):
        Detail.full = full
        for module in (facade, street, inside):
            if module is inside and not full:
                continue
            for part in module.parts():
                part.name += "" if full else "_far"
                things[part.name] = part.finish(collection)
    picture_of_a_bay(things, folder / "textures")
    for name, thing in things.items():
        if name.startswith("inside_"):
            bake(thing, folder / "textures")
    for material in bpy.data.materials:  # the viewer gives them their looks, by name
        material.use_nodes = False
    part = folder / "kit-part.glb"  # so that an interrupted run leaves no half a kit
    bpy.ops.export_scene.gltf(filepath=str(part), export_format="GLB", export_apply=True, export_yup=True, export_materials="EXPORT", export_animations=False)
    part.replace(folder / "kit.glb")
    for name, thing in sorted(things.items()):
        print(f"{name}: {sum(len(f.vertices) - 2 for f in thing.data.polygons)} triangles")


main()
