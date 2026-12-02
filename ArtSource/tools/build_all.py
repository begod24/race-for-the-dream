"""Rebuild every asset, export FBX to Unity, render previews, save ArtSource/blend/PLD_Assets.blend.

Run inside the open Blender (MCP / Text Editor) or headless:
  Blender -b ArtSource/blend/PLD_Assets.blend --python ArtSource/tools/build_all.py
"""
import importlib, math, os, sys
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pld_lib, pld_textures, pld_env_textures, pld_livery, pld_preview, build_car, build_mechanic, build_props, build_env, build_circuit
for _m in (pld_lib, pld_textures, pld_env_textures, pld_livery, pld_preview, build_car, build_mechanic, build_props, build_env, build_circuit):
    importlib.reload(_m)
from mathutils import Vector
from pld_lib import collection, clear_collection, set_coll, box, flat_mat, set_mat, TEAMS, BLEND_DIR


def show_only(*names):
    for c in bpy.context.scene.collection.children:
        c.hide_render = c.name not in names + ("Preview",)
        c.hide_viewport = c.hide_render


def copy_tree(ob, coll, mapping=None):
    mapping = {} if mapping is None else mapping
    new = ob.copy()
    coll.objects.link(new)
    mapping[ob] = new
    for ch in ob.children:
        c2 = copy_tree(ch, coll, mapping)
        c2.parent = new
        c2.matrix_parent_inverse = ch.matrix_parent_inverse.copy()
    return new


def retint(root, team):
    mat = build_car.make_mat(f"M_Car_{team}", os.path.join(pld_lib.TEX_DIR, f"T_Car_{team}.png"))
    for o in pld_lib.hierarchy(root):
        if o.type == "MESH" and o.material_slots and o.material_slots[0].material.name.startswith("M_Car_"):
            o.material_slots[0].link = "OBJECT"
            o.material_slots[0].material = mat


def place_mechanic(src_arm, coll, pose_name, loc, yaw_deg, key=0):
    arm = src_arm.copy()
    arm.animation_data_clear()
    coll.objects.link(arm)
    mesh = src_arm.children[0].copy()
    coll.objects.link(mesh)
    mesh.parent = arm
    mesh.modifiers["Armature"].object = arm
    arm.location = loc
    arm.rotation_euler = (0, 0, math.radians(yaw_deg))
    build_mechanic.pose(arm, pose_name, key)
    bpy.context.view_layer.update()
    return arm


def hands(arm, which=("LeftHand", "RightHand")):
    pts = [arm.matrix_world @ arm.pose.bones[b].tail for b in which]
    return sum(pts, Vector()) / len(pts)


def place_prop(src, coll, loc, yaw_deg=0):
    ob = copy_tree(src, coll)
    ob.location = loc
    ob.rotation_euler = (0, 0, math.radians(yaw_deg))
    return ob


def pit_scene(car, mech, props):
    clear_collection("PitScene")
    sc = collection("PitScene")
    set_coll(sc)
    # pit box markings + garage backdrop (preview dressing only)
    yel = flat_mat("M_Preview_Yellow", (235, 196, 30))
    wht = flat_mat("M_Preview_White", (230, 230, 230))
    for x in (-2.1, 2.1):
        set_mat(box("box_line", (x, -0.4, 0.003), (0.10, 10.0, 0.01)), yel)
    for y in (-5.4, 4.6):
        set_mat(box("box_line", (0, y, 0.003), (4.3, 0.10, 0.01)), yel)
    set_mat(box("lane_line", (4.0, 0, 0.003), (0.12, 30, 0.01)), wht)
    wall = flat_mat("M_Preview_Wall", (58, 60, 68))
    dark = flat_mat("M_Preview_Dark", (20, 20, 24))
    team = flat_mat("M_Preview_Team", TEAMS["Red"]["primary"])
    set_mat(box("garage_wall", (-5.2, 0, 2.0), (0.3, 14, 4.0)), wall)
    set_mat(box("garage_door", (-5.0, 0, 1.5), (0.1, 6.0, 3.0)), dark)
    set_mat(box("garage_band", (-5.0, 0, 3.4), (0.12, 14, 0.35)), team)
    set_mat(box("roof", (-2.6, 0, 4.0), (5.5, 14, 0.15)), wall)
    set_coll(None)

    c = place_prop(car, sc, (0, 0, 0.05))
    fa, ra = build_car.FRONT_AXLE, build_car.REAR_AXLE
    # wheel gunners kneeling at each wheel, gun in hands
    for sx, sy in ((1, fa), (-1, fa), (1, ra), (-1, ra)):
        yaw = -90 if sx > 0 else 90
        m = place_mechanic(mech, sc, "WheelGun_Kneel", (sx * 1.50, sy, 0), yaw)
        place_prop(props["PLD_WheelGun"], sc, hands(m) + Vector((0, 0, -0.08)), yaw)
    # tyre carriers holding the fresh wheel (blanket already off, ready to fit)
    wheel_src = bpy.data.objects["Wheel_RR"]
    for sx, sy in ((1, ra + 0.80), (-1, fa + 0.85)):
        yaw = -90 if sx > 0 else 90
        m = place_mechanic(mech, sc, "Tyre_Carry", (sx * 2.20, sy, 0), yaw)
        w = place_prop(wheel_src, sc, hands(m) + Vector((sx * -0.10, 0, -0.04)), 0)
        w.parent = None
        w.location = hands(m) + Vector((sx * -0.10, 0, -0.04))
    # jacks + jack men (front jack lifts the nose tip ahead of the front wing)
    fx, fy, _ = build_car.FRONT_JACK
    place_prop(props["PLD_FrontJack"], sc, (fx, fy, 0))
    place_mechanic(mech, sc, "Jack_Pull", (0, fy - 2.05, 0), 180, key=1)
    rx, ry, _ = build_car.REAR_JACK
    place_prop(props["PLD_RearJack"], sc, (rx, ry, 0))
    place_mechanic(mech, sc, "Jack_Pull", (0, ry + 1.75, 0), 0, key=1)
    # gantry, garage props, blanketed tyre sets by compound
    place_prop(props["PLD_PitLightGantry"], sc, (0, -0.9, 2.9), 0)
    place_prop(props["PLD_ToolCart"], sc, (-4.1, 2.8, 0), 90)
    for i, comp in enumerate(("Soft", "Medium", "Hard")):
        place_prop(props[f"PLD_TyreStack_{comp}"], sc, (-4.2, -3.4 + i * 0.95, 0))
    for i, comp in enumerate(("Soft", "Soft", "Medium")):
        place_prop(props[f"PLD_Tyre_Blanketed_{comp}"], sc, (-3.2, -4.3 + i * 0.85, 0))
    place_prop(props["PLD_AirBottle"], sc, (2.7, 0.0, 0), -90)
    return sc


def livery_lineup(car):
    clear_collection("Liveries")
    lc = collection("Liveries")
    for i, team in enumerate(TEAMS):
        c = place_prop(car, lc, (i * 2.4 - 3.6, i * -1.2 + 1.8, 0), -18)
        retint(c, team)
    return lc


def main(render=True):
    pld_textures.build_all()
    pld_env_textures.build_all()
    livery = pld_livery.export_all()
    for img in bpy.data.images:
        img.reload()
    car = build_car.build("Red")
    mech = build_mechanic.build("Red")
    props = build_props.build()

    env = build_env.build()
    circuit = build_circuit.build()
    exported = [build_car.export(car), build_mechanic.export(mech)] + build_props.export(props) + build_env.export(env) + [build_circuit.export(circuit)]

    stats = {"car": sum(build_car.stats(car).values()), "mechanic": build_mechanic.stats(mech), "props": build_props.stats(props)}
    previews = []
    if render:
        clear_collection("MechLineup")
        pld_preview.stage()
        show_only("Car")
        previews.append(pld_preview.render("car_front34", (4.8, -6.0, 2.1), (0, -0.4, 0.4), 40))
        previews.append(pld_preview.render("car_rear34", (-4.6, 5.4, 2.2), (0, 0.2, 0.45), 40))
        previews.append(pld_preview.render("car_side", (7.2, -0.2, 0.9), (0, -0.2, 0.45), 45))
        livery_lineup(car)
        show_only("Liveries")
        previews.append(pld_preview.render("car_liveries", (7.5, -9.5, 4.5), (0, 0, 0.3), 35))
        pit_scene(car, mech, props)
        show_only("PitScene")
        previews.append(pld_preview.render("pitstop_scene", (7.4, -8.0, 5.0), (-0.4, -0.6, 0.5), 30))
        previews.append(pld_preview.render("pitstop_scene_low", (3.6, -6.4, 1.1), (-0.2, 0.0, 0.6), 28))
        previews.append(pld_preview.render("pitstop_front_closeup", (2.2, -5.6, 1.6), (-0.4, -2.6, 0.6), 32))
    # leave the source assets visible for editing
    for c in bpy.context.scene.collection.children:
        c.hide_viewport = c.name not in ("Car", "Mechanic", "Props")
        c.hide_render = c.hide_viewport
    bpy.data.collections["Props"].hide_viewport = True
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLEND_DIR, "PLD_Assets.blend"))
    return {"exported": [os.path.basename(p) for p in exported], "stats": stats, "livery": livery,
            "previews": [os.path.basename(p) for p in previews]}


if __name__ == "__main__":
    print(main())
