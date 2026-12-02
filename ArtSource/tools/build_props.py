"""Pit-stop equipment. Each prop is one mesh (one material, T_Props) exported to its own FBX.

Pivot conventions
- Hand tools (WheelGun): pivot at the grip.
- Jacks: pivot on the ground under the lifting cradle; the handle runs away from the car
  (FrontJack -> -Y, RearJack -> +Y), so placing the pivot on Car Socket_*Jack lines it up.
- Everything else: pivot on the ground at the base centre.
"""
import os
import bpy
from pld_lib import (box, seg, cyl, uv_map, solid, make_mat, set_mat, join, empty, parent, collection,
                     clear_collection, set_coll, TEX_DIR, FBX_DIR, export_fbx, tri_count, hierarchy, set_origin)
from pld_textures import PROP_ATLAS as A


def _finish(parts, name, mat, origin=(0, 0, 0)):
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, name)
    set_origin(ob, origin)
    return ob


def wheel_gun(mat):
    parts = [
        solid(cyl("body", (0, 0.02, 0.10), 0.055, 0.26, axis="Y", n=8), A, "darkmetal"),
        solid(cyl("band", (0, -0.08, 0.10), 0.058, 0.04, axis="Y", n=8), A, "primary"),
        solid(cyl("socket", (0, -0.15, 0.10), 0.035, 0.08, axis="Y", n=6), A, "chrome"),
        solid(seg("grip", (0, 0.06, 0.06), (0, 0.09, -0.08), (0.04, 0.05)), A, "rubber"),
        solid(seg("handle", (0, -0.04, 0.06), (0.10, -0.04, 0.02), (0.035, 0.035)), A, "rubber"),
        solid(cyl("hose", (0, 0.20, 0.10), 0.018, 0.12, axis="Y", n=6), A, "rubber"),
    ]
    return _finish(parts, "PLD_WheelGun", mat)


def jack(mat, name, d, handle_len, top_z):
    parts = [
        solid(box("cradle", (0, 0, top_z), (0.38, 0.09, 0.03)), A, "primary"),
        solid(box("cradle_l", (0.17, 0, top_z + 0.04), (0.03, 0.09, 0.06)), A, "primary"),
        solid(box("cradle_r", (-0.17, 0, top_z + 0.04), (0.03, 0.09, 0.06)), A, "primary"),
        solid(box("column", (0, d * 0.03, (top_z + 0.06) / 2), (0.07, 0.07, top_z - 0.04)), A, "metal"),
        solid(seg("chassis", (0, 0, 0.06), (0, d * 0.55, 0.06), (0.12, 0.06)), A, "darkmetal"),
        uv_map(box("plate", (0, d * 0.30, 0.10), (0.26, 0.36, 0.02)), A,
               {"top": ("proj", "plate"), "default": ("solid", "darkmetal")}),
        solid(seg("handle", (0, d * 0.50, 0.10), (0, d * (0.50 + handle_len * 0.8), 0.10 + handle_len * 0.6), (0.045, 0.045)), A, "primary"),
        solid(box("grip", (0, d * (0.50 + handle_len * 0.8), 0.10 + handle_len * 0.6), (0.46, 0.05, 0.05)), A, "rubber"),
        uv_map(box("warn", (0, d * 0.05, 0.12), (0.13, 0.02, 0.08)), A, {"default": ("proj", "hazard")}),
    ]
    for s in (1, -1):
        parts.append(solid(cyl("wheel", (s * 0.12, d * 0.48, 0.06), 0.06, 0.04, axis="X", n=8), A, "rubber"))
        parts.append(solid(cyl("caster", (s * 0.08, d * 0.04, 0.04), 0.04, 0.03, axis="X", n=6), A, "rubber"))
    return _finish(parts, name, mat)


def tyre_blanketed(mat, compound="Soft", r=0.36, w=0.375):
    """A tyre in its black heating blanket (garage / pit wall), lying on its side."""
    parts = [uv_map(cyl("tyre", (0, 0, w / 2), r + 0.01, w + 0.01, axis="Z", n=16), A,
                    {"top": ("proj", f"blanket_{compound}"), "bottom": ("proj", f"blanket_{compound}"),
                     "default": ("proj", f"blanket_side_{compound}")}),
             solid(cyl("cable", (r * 0.7, 0, w * 0.75), 0.012, 0.25, axis="X", n=4), A, "rubber")]
    return _finish(parts, f"PLD_Tyre_Blanketed_{compound}", mat)


def tyre_stack(mat, compound="Soft"):
    """Four blanketed tyres stacked on a trolley — compound readable from the coloured band."""
    parts = []
    for i in range(4):
        z = 0.10 + 0.19 + i * 0.385
        parts.append(uv_map(cyl("tyre", (0, 0, z), 0.37, 0.375, axis="Z", n=16), A,
                            {"top": ("proj", f"blanket_{compound}"), "bottom": ("proj", f"blanket_{compound}"),
                             "default": ("proj", f"blanket_side_{compound}")}))
    parts.append(solid(box("trolley", (0, 0, 0.07), (0.80, 0.80, 0.04)), A, "darkmetal"))
    for sx in (1, -1):
        for sy in (1, -1):
            parts.append(solid(cyl("caster", (sx * 0.32, sy * 0.32, 0.035), 0.035, 0.03, axis="X", n=6), A, "rubber"))
    parts.append(solid(seg("handle", (0, 0.40, 0.09), (0, 0.48, 1.0), (0.03, 0.03)), A, "metal"))
    return _finish(parts, f"PLD_TyreStack_{compound}", mat)


def tool_cart(mat):
    parts = [
        uv_map(box("cab", (0, 0, 0.50), (0.72, 0.46, 0.82)), A,
               {"front": ("proj", "drawers"), "top": ("proj", "plate"), "default": ("solid", "primary")}),
        solid(box("rim", (0, 0, 0.93), (0.74, 0.48, 0.04)), A, "darkmetal"),
        solid(seg("handle", (0.38, -0.15, 0.85), (0.38, 0.15, 0.85), (0.03, 0.03)), A, "metal"),
        solid(box("mon_stand", (0, 0.12, 1.02), (0.05, 0.05, 0.14)), A, "darkmetal"),
        uv_map(box("monitor", (0, 0.12, 1.20), (0.40, 0.03, 0.26)), A,
               {"front": ("proj", "screen_tex"), "default": ("solid", "rubber")}),
        solid(box("laptop", (-0.18, -0.08, 0.96), (0.26, 0.18, 0.02)), A, "darkmetal"),
    ]
    for sx in (1, -1):
        for sy in (1, -1):
            parts.append(solid(cyl("caster", (sx * 0.30, sy * 0.18, 0.045), 0.045, 0.04, axis="X", n=6), A, "rubber"))
    return _finish(parts, "PLD_ToolCart", mat)


def light_gantry(mat):
    parts = [
        uv_map(box("housing", (0, 0, -0.13), (0.72, 0.16, 0.26)), A,
               {"front": ("proj", "gantry"), "default": ("solid", "rubber")}),
        solid(seg("mount", (0, 0, 0), (0, 0, 0.7), (0.06, 0.06)), A, "darkmetal"),
        solid(box("hood", (0, -0.10, 0.0), (0.74, 0.06, 0.02)), A, "darkmetal"),
    ]
    ob = _finish(parts, "PLD_PitLightGantry", mat)
    for x, nm, sw in ((-0.22, "Lamp_Red", "lit_red"), (0.0, "Lamp_Amber", "lit_amber"), (0.22, "Lamp_Green", "lit_green")):
        lamp = solid(cyl(nm, (0, 0, 0), 0.06, 0.03, axis="Y", n=10), A, sw)
        set_mat(lamp, mat)
        lamp.location = (x, -0.09, -0.13)
        parent(lamp, ob)
    return ob


def air_bottle(mat):
    parts = [
        uv_map(cyl("bottle", (0, 0, 0.62), 0.12, 0.90, axis="Z", n=10), A,
               {"top": ("solid", "darkmetal"), "bottom": ("solid", "darkmetal"), "default": ("proj", "bottle")}),
        solid(cyl("valve", (0, 0, 1.12), 0.035, 0.10, axis="Z", n=6), A, "chrome"),
        solid(box("base", (0, 0.05, 0.10), (0.34, 0.30, 0.04)), A, "darkmetal"),
        solid(seg("frame", (0, 0.15, 0.10), (0, 0.15, 1.15), (0.04, 0.03)), A, "darkmetal"),
        solid(box("handle", (0, 0.17, 1.15), (0.36, 0.04, 0.04)), A, "rubber"),
    ]
    for s in (1, -1):
        parts.append(solid(cyl("wheel", (s * 0.18, 0.12, 0.08), 0.08, 0.04, axis="X", n=8), A, "rubber"))
    return _finish(parts, "PLD_AirBottle", mat)


BUILDERS = {
    "PLD_WheelGun": wheel_gun,
    "PLD_FrontJack": lambda m: jack(m, "PLD_FrontJack", -1, 1.45, 0.13),
    "PLD_RearJack": lambda m: jack(m, "PLD_RearJack", 1, 1.05, 0.20),
    "PLD_Tyre_Blanketed_Soft": lambda m: tyre_blanketed(m, "Soft"),
    "PLD_Tyre_Blanketed_Medium": lambda m: tyre_blanketed(m, "Medium"),
    "PLD_Tyre_Blanketed_Hard": lambda m: tyre_blanketed(m, "Hard"),
    "PLD_TyreStack_Soft": lambda m: tyre_stack(m, "Soft"),
    "PLD_TyreStack_Medium": lambda m: tyre_stack(m, "Medium"),
    "PLD_TyreStack_Hard": lambda m: tyre_stack(m, "Hard"),
    "PLD_ToolCart": tool_cart,
    "PLD_PitLightGantry": light_gantry,
    "PLD_AirBottle": air_bottle,
}


def build():
    clear_collection("Props")
    set_coll(collection("Props"))
    mat = make_mat("M_Props", os.path.join(TEX_DIR, "T_Props.png"))
    return {name: fn(mat) for name, fn in BUILDERS.items()}


def export(props):
    paths = []
    for name, ob in props.items():
        loc = ob.location.copy()
        ob.location = (0, 0, 0)
        paths.append(export_fbx(os.path.join(FBX_DIR, f"{name}.fbx"), hierarchy(ob)))
        ob.location = loc
    return paths


def stats(props):
    return {n: sum(tri_count(o) for o in hierarchy(ob) if o.type == "MESH") for n, ob in props.items()}
