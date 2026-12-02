"""Pit crew mechanic: PS1-style rigid-skinned low-poly figure (~500 tris), T-pose, faces -Y.

Bones use Mixamo-style names so Unity's Humanoid auto-mapper picks them up.
Every body part is weighted 100% to one bone (classic segmented retro look, no skin stretching).
Actions: Idle, WheelGun_Kneel, Jack_Pull, Tyre_Carry, Celebrate.
"""
import math, os
import bpy
from mathutils import Vector, Matrix
from pld_lib import (seg, sphere, box, uv_map, solid, make_mat, set_mat, join, vgroup_all, collection,
                     clear_collection, set_coll, link, TEX_DIR, FBX_DIR, export_fbx, tri_count)
from pld_textures import MECH_ATLAS as A

BONES = [  # name, head, tail, parent
    ("Hips", (0, 0, 0.95), (0, 0, 1.05), None),
    ("Spine", (0, 0, 1.05), (0, 0, 1.22), "Hips"),
    ("Spine1", (0, 0, 1.22), (0, 0, 1.48), "Spine"),
    ("Neck", (0, 0, 1.48), (0, 0, 1.56), "Spine1"),
    ("Head", (0, 0, 1.56), (0, 0, 1.88), "Neck"),
    ("LeftArm", (0.23, 0, 1.43), (0.50, 0, 1.43), "Spine1"),
    ("LeftForeArm", (0.50, 0, 1.43), (0.75, 0, 1.43), "LeftArm"),
    ("LeftHand", (0.75, 0, 1.43), (0.87, 0, 1.43), "LeftForeArm"),
    ("RightArm", (-0.23, 0, 1.43), (-0.50, 0, 1.43), "Spine1"),
    ("RightForeArm", (-0.50, 0, 1.43), (-0.75, 0, 1.43), "RightArm"),
    ("RightHand", (-0.75, 0, 1.43), (-0.87, 0, 1.43), "RightForeArm"),
    ("LeftUpLeg", (0.11, 0, 0.92), (0.11, 0, 0.50), "Hips"),
    ("LeftLeg", (0.11, 0, 0.50), (0.11, 0, 0.09), "LeftUpLeg"),
    ("LeftFoot", (0.11, 0, 0.09), (0.11, -0.16, 0.03), "LeftLeg"),
    ("RightUpLeg", (-0.11, 0, 0.92), (-0.11, 0, 0.50), "Hips"),
    ("RightLeg", (-0.11, 0, 0.50), (-0.11, 0, 0.09), "RightUpLeg"),
    ("RightFoot", (-0.11, 0, 0.09), (-0.11, -0.16, 0.03), "RightLeg"),
]

TORSO = {"front": ("proj", "torso_front"), "back": ("proj", "torso_back"), "side": ("proj", "torso_side"),
         "default": ("solid", "primary")}


def body_parts():
    """Return [(object, bone)]."""
    P = []

    def add(ob, bone):
        P.append((ob, bone))

    add(uv_map(seg("pelvis", (0, 0, 0.86), (0, 0, 1.04), (0.34, 0.20), (0.36, 0.21)), A,
               {"default": ("proj", "pelvis")}), "Hips")
    add(uv_map(seg("belly", (0, 0, 1.04), (0, 0, 1.24), (0.34, 0.20), (0.38, 0.22)), A,
               {"side": ("proj", "torso_side"), "default": ("solid", "primary")}), "Spine")
    add(uv_map(seg("chest", (0, 0, 1.24), (0, 0, 1.50), (0.38, 0.22), (0.46, 0.25)), A, TORSO), "Spine1")
    add(solid(seg("neck", (0, 0, 1.49), (0, 0, 1.57), (0.11, 0.11)), A, "black"), "Neck")
    helmet = sphere("helmet", (0, 0.0, 1.70), 0.155, seg=8, rings=6, scale=(1.0, 1.1, 1.05))
    add(uv_map(helmet, A, {"front": ("proj", "helmet_front"), "default": ("proj", "helmet")}), "Head")
    add(solid(box("visor", (0, -0.155, 1.70), (0.20, 0.04, 0.08)), A, "visor"), "Head")
    add(solid(box("ear_l", (0.155, 0, 1.69), (0.03, 0.08, 0.08)), A, "black"), "Head")
    add(solid(box("ear_r", (-0.155, 0, 1.69), (0.03, 0.08, 0.08)), A, "black"), "Head")
    for s, side in ((1, "Left"), (-1, "Right")):
        add(uv_map(seg("uarm", (s * 0.21, 0, 1.43), (s * 0.50, 0, 1.43), (0.13, 0.13), (0.11, 0.11)), A,
                   {"default": ("proj", "arm")}), f"{side}Arm")
        add(uv_map(seg("farm", (s * 0.50, 0, 1.43), (s * 0.75, 0, 1.43), (0.105, 0.105), (0.085, 0.085)), A,
                   {"default": ("proj", "arm")}), f"{side}ForeArm")
        add(solid(seg("hand", (s * 0.75, 0, 1.43), (s * 0.87, 0, 1.43), (0.09, 0.10), (0.07, 0.09)), A, "black"),
            f"{side}Hand")
        add(uv_map(seg("thigh", (s * 0.11, 0, 0.92), (s * 0.11, 0, 0.50), (0.17, 0.19), (0.13, 0.14)), A,
                   {"default": ("proj", "upper_leg")}), f"{side}UpLeg")
        add(uv_map(seg("shin", (s * 0.11, 0, 0.50), (s * 0.11, 0, 0.10), (0.13, 0.14), (0.11, 0.12)), A,
                   {"default": ("proj", "lower_leg")}), f"{side}Leg")
        add(solid(box("boot", (s * 0.11, -0.045, 0.05), (0.12, 0.27, 0.10)), A, "black"), f"{side}Foot")
    return P


def build_armature():
    arm_d = bpy.data.armatures.new("PLD_Mechanic_Rig")
    arm = link(bpy.data.objects.new("PLD_Mechanic", arm_d))
    arm.show_in_front = True
    vl = bpy.context.view_layer
    for o in list(bpy.context.selected_objects):
        o.select_set(False)
    arm.select_set(True)
    vl.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_d.edit_bones
    for name, h, t, par in BONES:
        b = eb.new(name)
        b.head, b.tail = h, t
        b.roll = 0
        if par:
            b.parent = eb[par]
            b.use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
    return arm


# --------------------------------------------------------------------------- posing
def reset_pose(arm):
    for pb in arm.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
    bpy.context.view_layer.update()


def aim(arm, bone, direction):
    """Rotate `bone` (armature space) so it points along `direction`, keeping its head in place."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones[bone]
    m = pb.matrix.copy()
    cur = (m.to_3x3() @ Vector((0, 1, 0))).normalized()
    R = cur.rotation_difference(Vector(direction).normalized()).to_matrix().to_4x4()
    h = m.translation.copy()
    pb.matrix = Matrix.Translation(h) @ R @ Matrix.Translation(-h) @ m
    bpy.context.view_layer.update()


def hips_offset(arm, world_vec):
    pb = arm.pose.bones["Hips"]
    pb.location = pb.bone.matrix_local.to_3x3().inverted() @ Vector(world_vec)
    bpy.context.view_layer.update()


ORDER = ["Hips", "Spine", "Spine1", "Neck", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm",
         "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"]

STAND = {"LeftUpLeg": (0, 0, -1), "LeftLeg": (0, 0, -1), "LeftFoot": (0, -1, -0.35),
         "RightUpLeg": (0, 0, -1), "RightLeg": (0, 0, -1), "RightFoot": (0, -1, -0.35)}
ARMS_DOWN = {"LeftArm": (0.22, 0, -1), "LeftForeArm": (0.12, -0.12, -1), "LeftHand": (0.1, -0.1, -1),
             "RightArm": (-0.22, 0, -1), "RightForeArm": (-0.12, -0.12, -1), "RightHand": (-0.1, -0.1, -1)}


def merge(*ds):
    out = {}
    for d in ds:
        out.update(d)
    return out


POSES = {
    "Idle": [
        (1, (0, 0, 0), merge(STAND, ARMS_DOWN, {"Spine1": (0, 0, 1)})),
        (30, (0, 0, -0.01), merge(STAND, ARMS_DOWN, {"Spine1": (0, 0.03, 1), "Head": (0, -0.04, 1)})),
        (60, (0, 0, 0), merge(STAND, ARMS_DOWN, {"Spine1": (0, 0, 1)})),
    ],
    "WheelGun_Kneel": [(f, (0, 0, -0.42), {
        "Spine": (0, -0.35, 1), "Spine1": (0, -0.5, 1), "Head": (0, -0.35, 1),
        "LeftArm": (0.18, -1, -0.65 + k), "LeftForeArm": (-0.35, -1, 0.0 + k), "LeftHand": (-0.2, -1, 0),
        "RightArm": (-0.18, -1, -0.65 + k), "RightForeArm": (0.35, -1, 0.0 + k), "RightHand": (0.2, -1, 0),
        "RightUpLeg": (0, -1, 0.05), "RightLeg": (0, 0.05, -1), "RightFoot": (0, -1, -0.3),
        "LeftUpLeg": (0, 0.1, -1), "LeftLeg": (0, 1, -0.06), "LeftFoot": (0, 0.35, -1),
    }) for f, k in ((1, 0.0), (6, 0.08), (12, 0.0))],
    "Jack_Pull": [(f, (0, 0.02 * k, -0.04 - 0.03 * k), merge(STAND, {
        "Spine": (0, 0.12 + 0.1 * k, 1), "Spine1": (0, 0.15 + 0.1 * k, 1), "Head": (0, -0.1, 1),
        "LeftArm": (0.25, -1, -0.85), "LeftForeArm": (0.05, -1, -0.35 - 0.2 * k), "LeftHand": (0, -1, -0.3),
        "RightArm": (-0.25, -1, -0.85), "RightForeArm": (-0.05, -1, -0.35 - 0.2 * k), "RightHand": (0, -1, -0.3),
        "LeftUpLeg": (0.05, -0.3, -1), "LeftLeg": (0, -0.05, -1),
        "RightUpLeg": (-0.05, 0.35, -1), "RightLeg": (0, 0.2, -1), "RightFoot": (0, -1, -0.6),
    })) for f, k in ((1, 0.0), (10, 1.0), (20, 0.0))],
    "Tyre_Carry": [(f, (0, 0, -0.02 - 0.02 * k), merge(STAND, {
        "Spine": (0, 0.08, 1), "Spine1": (0, 0.12, 1),
        "LeftArm": (0.45, -1, -0.5), "LeftForeArm": (-0.55, -1, 0.05 + 0.05 * k), "LeftHand": (-0.6, -0.6, 0),
        "RightArm": (-0.45, -1, -0.5), "RightForeArm": (0.55, -1, 0.05 + 0.05 * k), "RightHand": (0.6, -0.6, 0),
    })) for f, k in ((1, 0.0), (10, 1.0), (20, 0.0))],
    "Celebrate": [(f, (0, 0, h), merge(STAND, {
        "Spine1": (0, 0.1, 1), "Head": (0, 0.25, 1),
        "LeftArm": (0.5, 0, 1), "LeftForeArm": (0.25, 0, 1), "LeftHand": (0.2, 0, 1),
        "RightArm": (-0.5, 0, 1), "RightForeArm": (-0.25, 0, 1), "RightHand": (-0.2, 0, 1),
    })) for f, h in ((1, 0.0), (8, 0.12), (16, 0.0))],
}


def apply_pose(arm, hips, dirs):
    reset_pose(arm)
    hips_offset(arm, hips)
    for b in ORDER:
        if b in dirs:
            aim(arm, b, dirs[b])


def pose(arm, action_name, key=0):
    _, hips, dirs = POSES[action_name][key]
    apply_pose(arm, hips, dirs)


def make_actions(arm):
    arm.animation_data_create()
    made = []
    for name, keys in POSES.items():
        old = bpy.data.actions.get(name)
        if old:
            bpy.data.actions.remove(old)
        act = bpy.data.actions.new(name)
        act.use_fake_user = True
        arm.animation_data.action = act
        for frame, hips, dirs in keys:
            apply_pose(arm, hips, dirs)
            for pb in arm.pose.bones:
                pb.keyframe_insert("rotation_quaternion", frame=frame)
            arm.pose.bones["Hips"].keyframe_insert("location", frame=frame)
        made.append(act)
    arm.animation_data.action = None
    reset_pose(arm)
    return made


# --------------------------------------------------------------------------- build
def build(team="Red"):
    clear_collection("Mechanic")
    set_coll(collection("Mechanic"))
    mat = make_mat(f"M_Mechanic_{team}", os.path.join(TEX_DIR, f"T_Mechanic_{team}.png"))
    parts = []
    for ob, bone in body_parts():
        set_mat(ob, mat)
        vgroup_all(ob, bone)
        parts.append(ob)
    mesh = join(parts, "Mechanic_Mesh")
    arm = build_armature()
    mesh.parent = arm
    mod = mesh.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    make_actions(arm)
    return arm


def export(arm):
    objs = [arm] + list(arm.children)
    return export_fbx(os.path.join(FBX_DIR, "PLD_Mechanic.fbx"), objs, anim=True, bake_space=False)


def stats(arm):
    return {c.name: tri_count(c) for c in arm.children}
