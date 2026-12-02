"""Preview renders: studio lighting + camera helpers. Not exported to Unity."""
import math, os
import bpy
from mathutils import Vector
from pld_lib import collection, clear_collection, set_coll, box, flat_mat, set_mat, PREVIEW_DIR


def setup_render(res=(1280, 720)):
    sc = bpy.context.scene
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
        try:
            sc.render.engine = eng
            break
        except TypeError:
            pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.render.filter_size = 0.6
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    if sc.world is None:
        sc.world = bpy.data.worlds.new("World")
    w = sc.world
    try:
        w.use_nodes = True
    except Exception:
        pass
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.32, 0.36, 0.45, 1)
    bg.inputs["Strength"].default_value = 0.9


def stage(ground_rgb=(48, 50, 56), size=40):
    """Lights + ground in a 'Preview' collection (excluded from exports)."""
    clear_collection("Preview")
    c = collection("Preview")
    set_coll(c)
    g = box("Preview_Ground", (0, 0, -0.05), (size, size, 0.1))
    set_mat(g, flat_mat("M_Preview_Ground", ground_rgb))
    sun_d = bpy.data.lights.new("Preview_Sun", "SUN")
    sun_d.energy = 4.0
    sun_d.angle = math.radians(8)
    sun = bpy.data.objects.new("Preview_Sun", sun_d)
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(35))
    c.objects.link(sun)
    fill_d = bpy.data.lights.new("Preview_Fill", "SUN")
    fill_d.energy = 1.0
    fill = bpy.data.objects.new("Preview_Fill", fill_d)
    fill.rotation_euler = (math.radians(60), 0, math.radians(-150))
    c.objects.link(fill)
    set_coll(None)
    return c


def camera(loc, target, lens=40, name="Preview_Cam"):
    cam = bpy.data.objects.get(name)
    if cam is None:
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        collection("Preview").objects.link(cam)
    cam.data.lens = lens
    cam.location = loc
    d = Vector(target) - Vector(loc)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    return cam


def render(name, loc, target, lens=40, res=(1280, 720)):
    setup_render(res)
    camera(loc, target, lens)
    path = os.path.join(PREVIEW_DIR, name + ".png")
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path
