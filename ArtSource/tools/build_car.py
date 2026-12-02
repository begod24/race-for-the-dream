"""Player / rival car built to the 2026 F1 regulation package, front faces -Y.

2026 envelope used here: wheelbase 3.40 m, overall width 1.90 m, 18" wheels without rim covers
(front tyre ~280 mm, rear ~375 mm wide), halo, nose reaching the front wing main plane,
3-element front wing (2 active flaps), 3-element rear wing (2 active flaps) on twin pylons,
no beam wing, simplified rounded rear endplates with LED rain lights, partial flat floor.

Hierarchy (Unity-friendly):
PLD_Car (empty root)
 ├─ Car_Body, Car_FrontWing, Car_RearWing, Car_Halo, Car_Driver, Car_SteeringWheel
 ├─ SteeringWheel_Screen / SteeringWheel_LEDs (live display), Paddle_Up/Down, Paddle_Clutch_L/R
 ├─ FrontWing_Flaps / RearWing_Flaps   (active aero elements, pivot on hinge line: rotate local X)
 ├─ Wheel_FL / Wheel_FR / Wheel_RL / Wheel_RR   (origin at hub, spin around local X)
 └─ Socket_* empties: jack points, wheel-change positions, camera target, cockpit camera (eye point)
"""
import math, os
import bmesh, bpy
from mathutils import Matrix, Vector
from pld_lib import (box, seg, loft2, loft_profile, mk_obj, wing, plate, plate_xy, cyl, sphere, uv_map, solid, make_mat, set_mat, join,
                     empty, parent, set_origin, collection, clear_collection, set_coll, link, TEX_DIR, FBX_DIR,
                     tri_count, export_fbx, hierarchy)
from pld_textures import CAR_ATLAS as A, CAR_BOUNDS, TYRE_ATLAS as TA, DISC_R

FRONT_AXLE, REAR_AXLE = -1.75, 1.65          # 3.40 m wheelbase
WHEELS = {  # name: (x, y, radius, width) — outer tyre faces at |x| = 0.95 (1.90 m car width)
    "Wheel_FL": (-0.81, FRONT_AXLE, 0.355, 0.28),
    "Wheel_FR": (0.81, FRONT_AXLE, 0.355, 0.28),
    "Wheel_RL": (-0.7625, REAR_AXLE, 0.36, 0.375),
    "Wheel_RR": (0.7625, REAR_AXLE, 0.36, 0.375),
}
FRONT_JACK = (0, -2.70, 0.13)
REAR_JACK = (0, 2.40, 0.20)

LIVERY = {"side": ("proj", "side"), "side_l": ("proj", "side_l"), "top": ("proj", "top"),
          "bottom": ("solid", "carbon"), "front": ("solid", "primary_dark"), "back": ("solid", "primary_dark")}


def livery(ob, side_bias=1.6):
    return uv_map(ob, A, LIVERY, bounds=CAR_BOUNDS, side_bias=side_bias)


def both(fn):
    return [fn(s) for s in (1, -1)]


def tube(name, pts, size):
    """Chain of segments through pts (halo hoop, pushrods)."""
    return [seg(f"{name}{i}", a, b, size) for i, (a, b) in enumerate(zip(pts, pts[1:]))]


# --------------------------------------------------------------------------- body
def nose_profile(hw, z0, z1):
    """2026 nose section: broad flat top, flanks tapering in toward a narrower rounded underside."""
    h = z1 - z0
    return [(0, z0), (0.40 * hw, z0), (0.70 * hw, z0 + 0.12 * h), (0.92 * hw, z0 + 0.35 * h),
            (hw, z0 + 0.60 * h), (hw, z0 + 0.78 * h), (0.96 * hw, z0 + 0.90 * h),
            (0.85 * hw, z0 + 0.97 * h), (0.50 * hw, z1), (0, z1)]


def body_profile(cwb, cwt, z0, rim, pw, pbz, ptz, ux, tub=False, hw=None, hz=None):
    """Survival cell + sidepod + (optional) cockpit tub or airbox hump in one half-profile.

    cwb/cwt: chassis half-width at floor / at the rim, z0: underside, rim: chassis top edge,
    pw: sidepod outer half-width, pbz/ptz: sidepod underside / shoulder height, ux: undercut inner x.
    tub: dip the centre down to form the cockpit opening around the driver.
    hw/hz: airbox hump half-width / height — the engine cover grows straight out of the body.
    """
    d = min(0.05, (pw - cwt) / 3)
    span = ptz - pbz
    pts = [(0, z0), (cwb, z0), (ux, pbz), (pw, pbz + 0.30 * span), (pw, ptz - 0.18 * span),
           (pw - d, ptz), (cwt + d, ptz + 0.4 * d)]
    if hz is not None:
        pts += [(cwt, rim), (hw, hz - 0.06), (0, hz)]
    elif tub:
        # a real cockpit opening: rounded lip, near-vertical inner walls, the floor well out of sight
        pts += [(cwt, rim), (cwt - 0.022, rim - 0.24), (0, rim - 0.26)]     # same point count as the others
    else:
        pts += [(cwt, rim - 0.02), (0.8 * cwt, rim), (0, rim + 0.01)]
    return pts


BODY_STATIONS = [
    # nose: tip rests on the front-wing neutral section, broad flat top rising to the chassis bulkhead
    # high nose: wide and thick at the bulkhead, thinning as it drops in a convex curve to a blunt tip;
    # the front wing hangs from the tip (raised neutral section, ground clearance under it)
    (-2.845, nose_profile(0.040, 0.200, 0.240)),
    (-2.830, nose_profile(0.055, 0.192, 0.252)),
    (-2.790, nose_profile(0.065, 0.186, 0.268)),
    (-2.680, nose_profile(0.072, 0.188, 0.300)),
    (-2.400, nose_profile(0.090, 0.210, 0.375)),
    (-2.050, nose_profile(0.110, 0.240, 0.455)),
    (-1.750, nose_profile(0.130, 0.262, 0.520)),
    (-1.450, nose_profile(0.152, 0.248, 0.568)),
    # survival cell; cockpit tub (dip) sits further back, behind a longer chassis nose section
    (-1.12, body_profile(0.150, 0.180, 0.190, 0.600, 0.250, 0.250, 0.545, 0.165)),
    (-0.92, body_profile(0.158, 0.195, 0.140, 0.625, 0.265, 0.220, 0.575, 0.172)),
    (-0.78, body_profile(0.165, 0.205, 0.110, 0.640, 0.280, 0.200, 0.590, 0.180, tub=True)),
    (-0.55, body_profile(0.172, 0.222, 0.080, 0.660, 0.300, 0.170, 0.610, 0.190, tub=True)),
    # sidepod front face (inlet) -> long flat shoulders, deep undercut
    (-0.50, body_profile(0.180, 0.230, 0.070, 0.668, 0.560, 0.300, 0.615, 0.260, tub=True)),
    (-0.30, body_profile(0.185, 0.232, 0.070, 0.680, 0.660, 0.250, 0.620, 0.285, tub=True)),
    (-0.14, body_profile(0.190, 0.235, 0.070, 0.705, 0.700, 0.220, 0.620, 0.300, tub=True)),
    # headrest / halo-mount fairing behind the driver
    (-0.08, body_profile(0.190, 0.235, 0.070, 0.755, 0.700, 0.215, 0.620, 0.300)),
    (0.04, body_profile(0.190, 0.235, 0.070, 0.765, 0.700, 0.210, 0.615, 0.300)),
    # airbox grows out of the fairing further back, then a long engine cover over the long sidepods
    (0.14, body_profile(0.190, 0.235, 0.070, 0.760, 0.700, 0.205, 0.612, 0.300, hw=0.105, hz=0.925)),
    (0.32, body_profile(0.190, 0.230, 0.070, 0.720, 0.700, 0.200, 0.605, 0.300, hw=0.075, hz=0.975)),
    (0.65, body_profile(0.185, 0.225, 0.075, 0.685, 0.700, 0.190, 0.600, 0.300, hw=0.070, hz=0.940)),
    (1.10, body_profile(0.170, 0.190, 0.085, 0.640, 0.640, 0.170, 0.530, 0.270, hw=0.055, hz=0.820)),
    (1.45, body_profile(0.150, 0.160, 0.100, 0.570, 0.480, 0.160, 0.420, 0.220, hw=0.045, hz=0.700)),
    (1.75, body_profile(0.120, 0.120, 0.125, 0.490, 0.300, 0.150, 0.310, 0.160, hw=0.035, hz=0.580)),
    (2.00, body_profile(0.090, 0.090, 0.150, 0.410, 0.150, 0.160, 0.270, 0.110, hw=0.028, hz=0.470)),
    (2.22, body_profile(0.065, 0.065, 0.180, 0.330, 0.085, 0.190, 0.270, 0.070, hw=0.020, hz=0.370)),
    (2.38, body_profile(0.045, 0.045, 0.190, 0.285, 0.055, 0.210, 0.260, 0.050, hw=0.015, hz=0.300)),
]


def build_body(mat):
    parts = []
    body = loft_profile("body", BODY_STATIONS)
    parts.append(livery(body, side_bias=1.0))

    # airbox intake on the front face of the hump, right behind the helmet
    mouth = loft2("airbox_mouth", [(0.055, 0, 0.022, 0.090, 0.790, 0.900), (0.095, 0, 0.022, 0.090, 0.790, 0.900)],
                  n=12, power=2.2)
    parts.append(uv_map(mouth, A, {"front": ("proj", "airbox_front"), "default": ("solid", "cockpit")}))
    parts.append(solid(box("tcam", (0, 0.31, 0.99), (0.16, 0.05, 0.035)), A, "yellow"))
    parts.append(solid(box("tcam_pod", (0, 0.31, 0.98), (0.045, 0.10, 0.05)), A, "cockpit"))
    parts.append(livery(plate("shark_fin", [(1.00, 0.81), (1.85, 0.52), (1.90, 0.49), (1.90, 0.55), (1.20, 0.85)], 0, 0.012)))
    # central exhaust above the crash structure + rain light below
    parts.append(solid(cyl("exhaust", (0, 2.30, 0.31), 0.04, 0.14, axis="Y", n=10), A, "exhaust"))
    parts.append(solid(cyl("exhaust_in", (0, 2.371, 0.31), 0.028, 0.01, axis="Y", n=10), A, "cockpit"))
    parts.append(solid(box("rainlight", (0, 2.385, 0.225), (0.10, 0.02, 0.04)), A, "rearlight"))

    # sidepod inlets: narrow high slots on the pod front face
    for s in (1, -1):
        parts.append(solid(box("pod_inlet", (s * 0.42, -0.525, 0.505), (0.24, 0.03, 0.15)), A, "cockpit"))
        parts.append(solid(box("pod_inlet_lip", (s * 0.42, -0.535, 0.43), (0.26, 0.02, 0.012)), A, "carbon"))
    # in-washing wheel wake boards ahead of the sidepods (tall vertical panel + top vane)
    for s in (1, -1):
        parts.append(solid(plate("wake_board", [(-1.28, 0.07), (-0.82, 0.07), (-0.78, 0.40), (-0.98, 0.46), (-1.25, 0.34)],
                                 s * 0.70, 0.012), A, "carbon"))
        parts.append(solid(wing("wake_vane", [(s * 0.58, -1.26, 0.45, 0.30, 4), (s * 0.71, -1.24, 0.46, 0.28, 4)]), A, "primary"))

    # floor: partial flat floor with edge wing, fences and diffuser
    floor_poly = [(-0.24, -1.45), (0.24, -1.45), (0.74, -1.05), (0.74, 1.10), (0.54, 1.35), (-0.54, 1.35),
                  (-0.74, 1.10), (-0.74, -1.05)]
    parts.append(solid(plate_xy("floor", floor_poly, 0.06, 0.022), A, "carbon_weave"))
    parts.append(solid(plate_xy("plank", [(-0.15, -1.40), (0.15, -1.40), (0.15, 1.30), (-0.15, 1.30)], 0.042, 0.016), A, "gold"))
    for s in (1, -1):
        parts.append(solid(wing("edge_wing", [(s * 0.74, -0.40, 0.08, 0.36, 8), (s * 0.82, -0.38, 0.09, 0.34, 8)]), A, "carbon"))
        for x, top in ((0.30, 0.17), (0.42, 0.16), (0.54, 0.15)):
            parts.append(solid(plate("floor_fence", [(-1.45, 0.05), (-0.95, 0.05), (-0.95, top - 0.03), (-1.35, top)], s * x, 0.01), A, "carbon"))
        parts.append(solid(wing("floor_winglet", [(s * 0.40, 1.60, 0.21, 0.14, 18), (s * 0.58, 1.60, 0.21, 0.14, 18)]), A, "carbon"))
    parts.append(solid(plate_xy("diffuser", [(-0.52, 1.35), (0.52, 1.35), (0.54, 2.25), (-0.54, 2.25)], 0.11, 0.02), A, "carbon"))
    for x in (-0.52, -0.22, 0.22, 0.52):
        parts.append(solid(plate("diff_fence", [(1.35, 0.06), (2.25, 0.06), (2.25, 0.25), (1.55, 0.13)], x, 0.012), A, "carbon"))

    # mirrors on the sidepod shoulders beside the halo
    for s in (1, -1):
        parts.append(solid(seg("mirror_stalk", (s * 0.40, -0.34, 0.62), (s * 0.47, -0.39, 0.70), (0.03, 0.012)), A, "carbon"))
        mir = loft2("mirror", [(-0.45, s * 0.49, 0.065, 0.065, 0.690, 0.742), (-0.40, s * 0.49, 0.070, 0.070, 0.686, 0.746),
                               (-0.36, s * 0.49, 0.065, 0.065, 0.690, 0.742)], n=8, power=2.4)
        parts.append(livery(mir))
        parts.append(solid(box("mirror_glass", (s * 0.49, -0.335, 0.716), (0.11, 0.006, 0.042)), A, "metal"))

    # suspension: high front wishbones + pushrod, rear pullrod, uprights, brake ducts, wheel bodywork
    def susp(s):
        out = []
        fx, fy = s * 0.64, FRONT_AXLE
        for z_in, z_out in ((0.47, 0.52), (0.18, 0.21)):
            out.append(seg("f_arm_a", (s * 0.12, fy - 0.24, z_in), (fx, fy, z_out), (0.045, 0.012)))
            out.append(seg("f_arm_b", (s * 0.12, fy + 0.26, z_in), (fx, fy, z_out), (0.045, 0.012)))
        out.append(seg("f_push", (s * 0.60, fy + 0.02, 0.22), (s * 0.12, fy + 0.14, 0.45), (0.028, 0.028)))
        out.append(seg("f_steer", (s * 0.12, fy - 0.10, 0.34), (fx, fy - 0.10, 0.36), (0.035, 0.012)))
        rx, ry = s * 0.56, REAR_AXLE
        for z_in, z_out in ((0.44, 0.48), (0.17, 0.21)):
            out.append(seg("r_arm_a", (s * 0.10, ry - 0.34, z_in), (rx, ry, z_out), (0.045, 0.012)))
            out.append(seg("r_arm_b", (s * 0.10, ry + 0.14, z_in), (rx, ry, z_out), (0.045, 0.012)))
        out.append(seg("r_pull", (s * 0.54, ry + 0.02, 0.46), (s * 0.12, ry - 0.10, 0.18), (0.028, 0.028)))
        out.append(cyl("f_upright", (s * 0.66, fy, 0.355), 0.09, 0.05, axis="X", n=10))
        out.append(cyl("r_upright", (s * 0.57, ry, 0.36), 0.09, 0.05, axis="X", n=10))
        res = [solid(o, A, "carbon") for o in out]
        res.append(solid(box("f_duct", (s * 0.645, fy + 0.13, 0.40), (0.05, 0.14, 0.12)), A, "carbon"))
        res.append(solid(wing("f_wheel_body", [(s * 0.60, fy - 0.30, 0.56, 0.22, -8), (s * 0.68, fy - 0.29, 0.56, 0.20, -8)]), A, "carbon"))
        res.append(solid(box("r_duct", (s * 0.555, ry - 0.14, 0.40), (0.05, 0.16, 0.16)), A, "carbon"))
        res.append(solid(wing("r_duct_winglet", [(s * 0.50, ry + 0.18, 0.56, 0.14, 15), (s * 0.58, ry + 0.18, 0.56, 0.14, 15)]), A, "carbon"))
        return res
    for s in (1, -1):
        parts += susp(s)
    parts += cockpit_surround()

    for p in parts:
        set_mat(p, mat)
    return join(parts, "Car_Body")


def cockpit_surround():
    """Raised, padded cockpit sides (the driver sees them as thick rounded shoulders that hide the front tyres,
    like every F1 onboard), dark inner padding, and the dash cowl in front of the steering wheel."""
    parts = []
    for s in (1, -1):
        # (y, centre x, half-width top, half-width bottom, z bottom, z top)
        # broad, flat-topped shoulders: from the cockpit their red tops fill the lower corners of the view
        rail = [(-0.90, 0.210, 0.044, 0.052, 0.570, 0.648), (-0.74, 0.244, 0.076, 0.074, 0.572, 0.688),
                (-0.54, 0.260, 0.086, 0.082, 0.578, 0.700), (-0.34, 0.262, 0.088, 0.084, 0.585, 0.700),
                (-0.16, 0.258, 0.084, 0.080, 0.595, 0.708), (-0.04, 0.240, 0.068, 0.066, 0.610, 0.735)]
        parts.append(solid(loft2("cockpit_side", [(y, s * x, a, b, z0, z1) for y, x, a, b, z0, z1 in rail], n=16, power=3.2),
                           A, "primary"))
    # dash cowl / instrument shroud ahead of the wheel and the front coaming of the opening
    parts.append(solid(loft2("dash_cowl", [(-0.90, 0, 0.165, 0.175, 0.575, 0.640), (-0.80, 0, 0.170, 0.180, 0.575, 0.662),
                                           (-0.77, 0, 0.165, 0.175, 0.580, 0.650)], n=16, power=2.2), A, "carbon"))
    return parts


# --------------------------------------------------------------------------- wings
FW_SPAN = 0.90   # 1.80 m front wing


def build_front_wing(mat):
    """Main plane (fixed; low outboard, raised neutral section under the nose) + large endplates."""
    main_st = [(-FW_SPAN, -2.86, 0.080, 0.40, 2), (-0.65, -2.88, 0.070, 0.42, 3), (-0.38, -2.87, 0.090, 0.41, 4),
               (-0.22, -2.85, 0.140, 0.38, 5), (-0.10, -2.84, 0.168, 0.36, 5), (0.0, -2.84, 0.172, 0.35, 5)]
    main_st = main_st + [(-x, y, z, c, a) for x, y, z, c, a in reversed(main_st[:-1])]
    parts = [uv_map(wing("fw_main", main_st), A, {"top": ("projx", "fw_top"), "default": ("solid", "carbon")})]
    for s in (1, -1):
        ep = plate("fw_endplate", [(-2.90, 0.03), (-2.30, 0.03), (-2.20, 0.10), (-2.20, 0.36), (-2.30, 0.40),
                                   (-2.66, 0.38), (-2.86, 0.20)], s * (FW_SPAN + 0.008), 0.016)
        parts.append(uv_map(ep, A, {"side": ("proj", "endplate_f"), "side_l": ("proj", "endplate_f"),
                                    "default": ("solid", "carbon")}))
        curl = plate("fw_curl", [(-2.66, 0.0), (-2.28, 0.0), (-2.30, 0.085), (-2.62, 0.085)], 0.0, 0.014)
        curl.data.transform(Matrix.Rotation(math.radians(-38 * s), 4, "Y"))     # lean the top edge inboard
        curl.data.transform(Matrix.Translation((s * (FW_SPAN + 0.008), 0, 0.375)))
        parts.append(solid(curl, A, "carbon"))
        parts.append(solid(box("fw_foot", (s * (FW_SPAN + 0.03), -2.56, 0.035), (0.06, 0.62, 0.012)), A, "carbon"))
        parts.append(solid(wing("fw_canard", [(s * (FW_SPAN + 0.01), -2.70, 0.20, 0.18, 18),
                                              (s * (FW_SPAN + 0.08), -2.68, 0.21, 0.13, 22)]), A, "primary"))
        for x in (0.40, 0.62):
            parts.append(solid(plate("fw_strake", [(-2.84, 0.045), (-2.50, 0.045), (-2.50, 0.075), (-2.80, 0.075)], s * x, 0.01), A, "carbon"))
    for p in parts:
        set_mat(p, mat)
    return join(parts, "Car_FrontWing")


def build_front_flaps(mat):
    """Two active flaps sweeping up outboard into the endplates. Pivot on the hinge line (rotate local X)."""
    parts = []
    for s in (1, -1):
        f1 = wing("fw_flap1", [(s * 0.13, -2.52, 0.210, 0.15, 22), (s * 0.24, -2.53, 0.165, 0.17, 22), (s * 0.40, -2.54, 0.115, 0.19, 22),
                               (s * 0.65, -2.55, 0.115, 0.19, 24), (s * 0.78, -2.55, 0.160, 0.18, 32),
                               (s * 0.86, -2.55, 0.215, 0.16, 42), (s * (FW_SPAN - 0.005), -2.55, 0.265, 0.14, 50)])
        parts.append(uv_map(f1, A, {"top": ("projx", "fw_flap"), "default": ("solid", "carbon")},
                            bounds=((-FW_SPAN, -2.6, 0), (FW_SPAN, -2.3, 1))))
        f2 = wing("fw_flap2", [(s * 0.15, -2.37, 0.265, 0.10, 34), (s * 0.26, -2.38, 0.215, 0.12, 36), (s * 0.45, -2.39, 0.170, 0.13, 38),
                               (s * 0.68, -2.40, 0.180, 0.13, 40), (s * 0.80, -2.40, 0.230, 0.12, 48),
                               (s * 0.86, -2.40, 0.285, 0.11, 58), (s * (FW_SPAN - 0.005), -2.40, 0.330, 0.10, 66)])
        parts.append(uv_map(f2, A, {"top": ("projx", "fw_flap2"), "default": ("solid", "carbon")},
                            bounds=((-FW_SPAN, -2.45, 0), (FW_SPAN, -2.2, 1))))
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, "FrontWing_Flaps")
    set_origin(ob, (0, -2.54, 0.12))
    return ob


RW_SPAN = 0.55


def _rolled_tips(stations, drop=0.10):
    """Extend a span-wise station list so both wing tips roll down into the endplates."""
    x_end, y, z, c, ang = stations[-1]
    tip = [(x_end + 0.020, y + 0.004, z - 0.30 * drop, c * 0.97, ang + 4),
           (x_end + 0.032, y + 0.010, z - 0.65 * drop, c * 0.92, ang + 10),
           (x_end + 0.038, y + 0.016, z - drop, c * 0.85, ang + 18)]
    right = stations + tip
    left = [(-x, y, z, c, a) for x, y, z, c, a in reversed(right)]
    return left + [st for st in right if st[0] > 0] if right[0][0] == 0 else left + right


RW_SPAN = 0.51   # straight span; rolled tips add ~4 cm each side


def build_rear_wing(mat):
    """Spoon main plane rolling down into the endplates, twin pylons, waisted endplates with LED lights."""
    main = _rolled_tips([(0.0, 2.02, 0.690, 0.26, 8), (0.30, 2.02, 0.702, 0.26, 8), (RW_SPAN, 2.02, 0.722, 0.26, 8)], 0.12)
    parts = [uv_map(wing("rw_main", main), A, {"top": ("projx_rear", "rw_top"), "back": ("projx_rear", "rw_top"),
                                                "default": ("solid", "carbon")})]
    for x in (0.07, -0.07):
        parts.append(solid(plate("rw_pylon", [(2.12, 0.29), (2.28, 0.29), (2.24, 0.52), (2.16, 0.66), (2.06, 0.70), (2.10, 0.50)],
                                 x, 0.016), A, "carbon"))
    parts.append(solid(box("rw_brace", (0, 2.33, 0.40), (2 * (RW_SPAN + 0.04), 0.05, 0.02)), A, "carbon"))
    ex = RW_SPAN + 0.048
    upper = [(1.97, 0.60), (2.46, 0.60), (2.47, 0.86), (2.44, 0.92), (2.38, 0.96), (2.28, 0.985), (2.16, 0.985),
             (2.06, 0.96), (2.00, 0.92), (1.97, 0.86)]
    lower = [(2.24, 0.32), (2.46, 0.32), (2.46, 0.61), (2.12, 0.61)]   # waisted lower section
    for s in (1, -1):
        for nm, poly in (("rw_endplate", upper), ("rw_endplate_low", lower)):
            ep = plate(nm, poly, s * ex, 0.016)
            parts.append(uv_map(ep, A, {"side": ("proj", "endplate_r"), "side_l": ("proj", "endplate_r"),
                                        "default": ("solid", "carbon")}, bounds=((s * ex - 0.01, 1.97, 0.32), (s * ex + 0.01, 2.47, 0.985))))
        parts.append(solid(box("rw_led", (s * (ex + 0.010), 2.462, 0.56), (0.008, 0.012, 0.36)), A, "rearlight"))
    for p in parts:
        set_mat(p, mat)
    return join(parts, "Car_RearWing")


def build_rear_flaps(mat):
    """Two active upper flaps (open in X-mode), tips rolled into the endplates. Pivot on the leading hinge."""
    flap1 = _rolled_tips([(0.0, 2.27, 0.755, 0.17, 30), (RW_SPAN, 2.27, 0.765, 0.17, 30)], 0.10)
    flap2 = _rolled_tips([(0.0, 2.39, 0.845, 0.10, 48), (RW_SPAN, 2.39, 0.850, 0.10, 48)], 0.08)
    parts = [
        uv_map(wing("rw_flap1", flap1), A, {"top": ("projx_rear", "rw_flap"), "back": ("projx_rear", "rw_flap"),
                                            "default": ("solid", "carbon")}),
        uv_map(wing("rw_flap2", flap2), A, {"top": ("projx_rear", "rw_flap2"), "back": ("projx_rear", "rw_flap2"),
                                            "default": ("solid", "carbon")}),
        solid(box("rw_gurney", (0, 2.455, 0.925), (2 * RW_SPAN, 0.006, 0.02)), A, "carbon"),
        solid(box("rw_actuator", (0, 2.30, 0.855), (0.05, 0.16, 0.075)), A, "carbon"),
    ]
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, "RearWing_Flaps")
    set_origin(ob, (0, 2.27, 0.765))
    return ob


# --------------------------------------------------------------------------- halo
EYE = (0, -0.38, 0.75)    # driver eye point -> Socket_CockpitCam


def build_halo(mat):
    """Halo with a flattened aero cross-section: slim centre pillar, horseshoe hoop at helmet-top height,
    rear legs beside the driver's shoulders. Separate object so the cockpit camera can cull it."""
    hoop = []
    for i in range(10):            # front apex over the pillar -> widest point beside the driver's head
        a = (math.pi / 2) * i / 9
        k = 1 - math.cos(a)
        hoop.append((0.25 * math.sin(a), -0.88 + 0.70 * k, 0.850 + 0.012 * math.sin(math.pi * k / 2)))
    parts = tube("halo_pillar", [(0, -1.04, 0.52), (0, -0.97, 0.70), hoop[0]], (0.028, 0.042))
    for s in (1, -1):
        pts = [(s * x, y, z) for x, y, z in hoop]
        # rear legs: a smooth downward curve that sinks into the headrest fairing behind the driver
        pts += [(s * 0.247, -0.12, 0.850), (s * 0.243, -0.07, 0.825), (s * 0.238, -0.03, 0.790),
                (s * 0.232, 0.005, 0.750), (s * 0.226, 0.03, 0.700)]
        parts += tube("halo_hoop", pts, (0.050, 0.030))
    parts = [solid(p, A, "accent") for p in parts]
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, "Car_Halo")
    set_origin(ob, (0, -0.60, 0.66))
    return ob


# --------------------------------------------------------------------------- driver, steering
def build_driver(mat):
    helmet = sphere("helmet", (0, -0.28, 0.725), 0.13, seg=12, rings=8, scale=(0.95, 1.1, 1.0))
    uv_map(helmet, A, {"front": ("proj", "visor_tex"), "default": ("proj", "helmet")})
    peak = solid(box("helmet_peak", (0, -0.28, 0.863), (0.06, 0.16, 0.012)), A, "secondary")
    shoulders = box("shoulders", (0, -0.18, 0.57), (0.36, 0.22, 0.10))
    uv_map(shoulders, A, {"default": ("proj", "suit")})
    hans = solid(box("hans", (0, -0.18, 0.635), (0.26, 0.12, 0.04)), A, "cockpit")
    parts = [helmet, peak, shoulders, hans]
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, "Car_Driver")
    set_origin(ob, (0, -0.20, 0.57))
    return ob


WHEEL_C = (0.0, -0.635, 0.585)    # steering-wheel centre; the driver looks along -Y, so its face points +Y
STEER_TILT = 24.0                  # degrees the wheel face leans back toward the driver (column angle)
SHOULDER = (0.160, -0.48, 0.560)   # elbow (x mirrored), low and outboard: short forearms enter the view beside the wheel


def plate_xz(name, poly, y, thick):
    """Convex (x, z) polygon extruded along Y (steering-wheel parts facing the driver)."""
    n = len(poly)
    v = [(x, y - thick / 2, z) for x, z in poly] + [(x, y + thick / 2, z) for x, z in poly]
    f = [tuple(range(n)), tuple(range(n, 2 * n))] + [(j, (j + 1) % n, n + (j + 1) % n, n + j) for j in range(n)]
    return mk_obj(name, v, f)


def build_steering(mat):
    """Detailed 2026-style wheel: carbon body, rubber grips, LCD + shift-light strip (separate objects so Unity can
    drive them), buttons, rotaries, quick-release hub, shift and clutch paddles (pivot on their hinge)."""
    cx, cy, cz = WHEEL_C
    body = [(-0.100, -0.060), (0.100, -0.060), (0.130, -0.020), (0.130, 0.040), (0.105, 0.068),
            (-0.105, 0.068), (-0.130, 0.040), (-0.130, -0.020)]
    parts = [solid(plate_xz("sw_body", [(cx + x, cz + z) for x, z in body], cy, 0.03), A, "carbon"),
             solid(box("sw_bezel", (cx, cy + 0.016, cz + 0.020), (0.105, 0.004, 0.066)), A, "cockpit"),
             solid(box("sw_led_bar", (cx, cy + 0.016, cz + 0.057), (0.165, 0.004, 0.014)), A, "cockpit"),
             solid(cyl("sw_hub", (cx, cy - 0.05, cz), 0.028, 0.07, axis="Y", n=10), A, "metal"),
             solid(cyl("sw_column", (cx, cy - 0.16, cz - 0.02), 0.018, 0.16, axis="Y", n=8), A, "carbon")]
    for s in (1, -1):
        parts.append(solid(seg("sw_grip", (cx + s * 0.128, cy, cz - 0.055), (cx + s * 0.142, cy, cz + 0.050),
                               (0.042, 0.046), (0.038, 0.040)), A, "cockpit"))
        parts.append(solid(box("sw_grip_cap", (cx + s * 0.142, cy, cz + 0.058), (0.040, 0.044, 0.012)), A, "primary"))
    for (x, z, sw) in ((-0.078, 0.025, "yellow"), (0.078, 0.025, "blue"), (-0.078, -0.008, "rearlight"),
                       (0.078, -0.008, "white"), (-0.055, -0.042, "orange"), (0.055, -0.042, "secondary")):
        parts.append(solid(cyl("sw_button", (cx + x, cy + 0.0175, cz + z), 0.0072, 0.005, axis="Y", n=12), A, sw))
    for (x, z) in ((-0.025, -0.044), (0.025, -0.044), (-0.108, 0.008), (0.108, 0.008)):
        parts.append(solid(cyl("sw_rotary", (cx + x, cy + 0.019, cz + z), 0.0085, 0.009, axis="Y", n=12), A, "metal"))
        parts.append(solid(box("sw_rotary_mark", (cx + x, cy + 0.0238, cz + z + 0.005), (0.0025, 0.002, 0.006)), A, "white"))
    for p in parts:
        set_mat(p, mat)
    wheel = join(parts, "Car_SteeringWheel")
    set_origin(wheel, WHEEL_C)

    def quad(name, x0, x1, z0, z1, y):
        ob = mk_obj(name, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], [(0, 1, 2, 3)])
        uvl = ob.data.uv_layers.new(name="UVMap")
        # +Y faces the driver: u runs from the driver's left (+X) to right (-X)
        for li, loop in enumerate(ob.data.loops):
            v = ob.data.vertices[loop.vertex_index].co
            uvl.data[li].uv = ((x1 - v.x) / (x1 - x0), (v.z - z0) / (z1 - z0))
        ob.data.flip_normals() if ob.data.polygons[0].normal.y < 0 else None
        set_mat(ob, mat)
        set_origin(ob, WHEEL_C)
        return ob
    screen = quad("SteeringWheel_Screen", cx - 0.045, cx + 0.045, cz - 0.008, cz + 0.046, cy + 0.0185)
    leds = quad("SteeringWheel_LEDs", cx - 0.078, cx + 0.078, cz + 0.052, cz + 0.062, cy + 0.0185)

    def paddle(name, s, z0, z1, x_out):
        # s = +1 driver's left (+X), -1 driver's right (-X); blades sit behind the wheel (-Y side)
        poly = [(cx + s * 0.06, cz + z0), (cx + s * x_out, cz + z0 + 0.008), (cx + s * x_out, cz + z1), (cx + s * 0.06, cz + z1)]
        if s < 0:
            poly = list(reversed(poly))
        ob = solid(plate_xz(name, poly, cy - 0.022, 0.006), A, "carbon")
        set_mat(ob, mat)
        set_origin(ob, (cx + s * 0.06, cy - 0.022, cz + (z0 + z1) / 2))
        return ob
    extras = [screen, leds,
              paddle("Paddle_Up", -1, -0.005, 0.050, 0.165), paddle("Paddle_Down", 1, -0.005, 0.050, 0.165),
              paddle("Paddle_Clutch_R", -1, -0.062, -0.030, 0.140), paddle("Paddle_Clutch_L", 1, -0.062, -0.030, 0.140)]
    gloves = [build_glove(s, mat) for s in (1, -1)]
    tilted = [wheel] + extras + gloves
    tilt_about_wheel(tilted)
    return tilted + [build_arm(s, mat, gloves[0 if s > 0 else 1]) for s in (1, -1)]


def build_driver_body(mat):
    """What the driver sees of himself: race suit from the chest down to the lap under the wheel, with the
    harness straps and buckle. Always visible (the head/helmet object is hidden in the cockpit camera)."""
    secs = [(-0.26, 0, 0.150, 0.165, 0.470, 0.640), (-0.40, 0, 0.158, 0.168, 0.470, 0.618),
            (-0.54, 0, 0.160, 0.168, 0.470, 0.588), (-0.66, 0, 0.150, 0.160, 0.470, 0.560)]
    parts = [solid(loft2("suit", secs, n=14, power=3.0), A, "primary")]
    for s in (1, -1):
        parts.append(solid(seg("belt", (s * 0.105, -0.27, 0.645), (s * 0.035, -0.47, 0.610), (0.045, 0.012)), A, "cockpit"))
        parts.append(solid(seg("lap_belt", (s * 0.15, -0.55, 0.590), (s * 0.03, -0.50, 0.606), (0.040, 0.012)), A, "cockpit"))
    parts.append(solid(box("buckle", (0, -0.49, 0.612), (0.07, 0.05, 0.016)), A, "metal"))
    parts.append(solid(box("hans_front", (0, -0.27, 0.655), (0.22, 0.05, 0.02)), A, "cockpit"))
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, "Driver_Body")
    set_origin(ob, (0, -0.45, 0.55))
    return ob


def tilt_about_wheel(objs):
    """Lean the wheel assembly back by STEER_TILT around the wheel centre (meshes rotate, origins follow)."""
    C = Vector(WHEEL_C)
    R = Matrix.Rotation(math.radians(STEER_TILT), 4, "X")
    for ob in objs:
        ob.data.transform(R)
        ob.location = C + (R.to_3x3() @ (Vector(ob.location) - C))


def build_glove(s, mat):
    """Gloved hand gripping the wheel: palm block round the grip, knuckle row behind it, thumb on the face,
    cuff toward the arm. s = +1 driver's left (+X). Origin at the grip so Unity can parent it to the wheel."""
    cx, cy, cz = WHEEL_C
    gx, gz = cx + s * 0.136, cz - 0.002
    parts = [solid(box("glove_palm", (gx + s * 0.008, cy - 0.002, gz), (0.050, 0.060, 0.080)), A, "secondary"),
             solid(box("glove_knuckles", (gx - s * 0.004, cy - 0.034, gz + 0.004), (0.044, 0.018, 0.070)), A, "cockpit"),
             solid(box("glove_thumb", (gx - s * 0.020, cy + 0.024, gz + 0.020), (0.036, 0.016, 0.018), rot=(0, s * 25, 0)), A, "secondary"),
             solid(box("glove_cuff", (gx + s * 0.014, cy + 0.026, gz - 0.034), (0.040, 0.030, 0.026)), A, "cockpit")]
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, f"Driver_Glove_{'L' if s > 0 else 'R'}")
    set_origin(ob, (gx, cy, gz))
    return ob


def build_arm(s, mat, glove):
    """Arm in the race suit, modelled straight along local -Y (Unity +Z) from the shoulder with its rest length
    equal to the shoulder -> glove distance; Unity aims and stretches it at the glove every frame."""
    sh = Vector((s * SHOULDER[0], SHOULDER[1], SHOULDER[2]))
    target = Vector(glove.location)
    L = (target - sh).length
    fore = seg("forearm", (0, 0, 0), (0, -L, 0), (0.058, 0.058), (0.048, 0.046))
    stripe = seg("forearm_stripe", (0, -L * 0.1, 0.025), (0, -L * 0.8, 0.021), (0.02, 0.01), (0.016, 0.008))
    parts = [solid(fore, A, "primary"), solid(stripe, A, "secondary")]
    for p in parts:
        set_mat(p, mat)
    ob = join(parts, f"Driver_Arm_{'L' if s > 0 else 'R'}")
    set_origin(ob, (0, 0, 0))
    # pose it at the shoulder pointing at the glove (Unity re-aims it anyway)
    ob.location = sh
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = (target - sh).to_track_quat("-Y", "Z")
    return ob


# --------------------------------------------------------------------------- wheels
def build_wheel(name, x, y, r, w, mat, compound="Soft", n=20):
    """18" low-profile tyre + exposed rim (no covers, 2026). Origin at hub, outer face away from the car."""
    outer = 1 if x > 0 else -1
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")
    ang = [2 * math.pi * j / n for j in range(n)]
    prof = [(r * 0.90, -w / 2, 0.0), (r, -w / 2 * 0.78, 0.15), (r, w / 2 * 0.78, 0.85), (r * 0.90, w / 2, 1.0)]
    rings = [[bm.verts.new((px, rr * math.cos(a), rr * math.sin(a))) for a in ang] for rr, px, _ in prof]
    tu0, tv0, tu1, tv1 = TA.uv("tread")
    for k in range(3):
        for j in range(n):
            j2 = (j + 1) % n
            f = bm.faces.new((rings[k][j], rings[k][j2], rings[k + 1][j2], rings[k + 1][j]))
            for l, (uu, kk) in zip(f.loops, ((j, k), (j + 1, k), (j + 1, k + 1), (j, k + 1))):
                l[uvl].uv = (tu0 + (tu1 - tu0) * uu / n, tv0 + (tv1 - tv0) * prof[kk][2])

    du0, dv0, du1, dv1 = TA.uv(f"disc_{compound}")
    dcx, dcy = (du0 + du1) / 2, (dv0 + dv1) / 2

    def disc_uv(l, xside):
        co = l.vert.co
        sy = co.y / (r * 0.90) * (1 if xside * outer > 0 else -1)
        l[uvl].uv = (dcx + sy * DISC_R / TA.w, dcy + co.z / (r * 0.90) * DISC_R / TA.h)

    def recessed_cap(edge, xside):
        """Sidewall ring -> rim lip -> recessed spoke face (rim is set 5 cm into the wheel)."""
        sgn = 1 if xside > 0 else -1
        lip = [bm.verts.new((xside, r * 0.64 * math.cos(a), r * 0.64 * math.sin(a))) for a in ang]
        deep = [bm.verts.new((xside - sgn * 0.05, r * 0.62 * math.cos(a), r * 0.62 * math.sin(a))) for a in ang]
        hub = bm.verts.new((xside - sgn * 0.05, 0, 0))
        for j in range(n):
            j2 = (j + 1) % n
            for quad in ((edge[j], edge[j2], lip[j2], lip[j]), (lip[j], lip[j2], deep[j2], deep[j])):
                f = bm.faces.new(quad)
                for l in f.loops:
                    disc_uv(l, xside)
            f = bm.faces.new((deep[j], deep[j2], hub))
            for l in f.loops:
                disc_uv(l, xside)

    recessed_cap(rings[0], -w / 2)
    recessed_cap(rings[3], w / 2)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # centre-lock wheel nut, sits in the recess
    nut_r = 0.05
    base_x = outer * (w / 2 - 0.05)
    nv = [[bm.verts.new((xx, nut_r * math.cos(2 * math.pi * j / 6), nut_r * math.sin(2 * math.pi * j / 6))) for j in range(6)]
          for xx in (base_x, base_x + outer * 0.07)]
    nf = [bm.faces.new((nv[0][j], nv[0][(j + 1) % 6], nv[1][(j + 1) % 6], nv[1][j])) for j in range(6)]
    nf.append(bm.faces.new(nv[1]))
    bmesh.ops.recalc_face_normals(bm, faces=nf)
    nu0, nv0, nu1, nv1 = TA.uv("nut_red", 0.5)
    for f in nf:
        for l in f.loops:
            l[uvl].uv = ((nu0 + nu1) / 2, (nv0 + nv1) / 2)
    bm.to_mesh(me)
    bm.free()
    ob = link(bpy.data.objects.new(name, me))
    ob.location = (x, y, r)
    set_mat(ob, mat)
    return ob


# --------------------------------------------------------------------------- assemble
def build(team="Red"):
    clear_collection("Car")
    set_coll(collection("Car"))
    mat = make_mat(f"M_Car_{team}", os.path.join(TEX_DIR, f"T_Car_{team}.png"))
    tmat = make_mat("M_Tyres", os.path.join(TEX_DIR, "T_Tyres.png"))

    root = empty("PLD_Car", size=0.5, kind="ARROWS")
    objs = [build_body(mat), build_front_wing(mat), build_front_flaps(mat), build_rear_wing(mat),
            build_rear_flaps(mat), build_halo(mat), build_driver(mat)] + build_steering(mat)
    for name, (x, y, r, w) in WHEELS.items():
        objs.append(build_wheel(name, x, y, r, w, tmat))
    sockets = {
        "Socket_FrontJack": FRONT_JACK, "Socket_RearJack": REAR_JACK, "Socket_CameraTarget": (0, 0.2, 0.7),
        "Socket_CockpitCam": EYE,
        "Socket_Crew_FL": (-1.50, FRONT_AXLE, 0), "Socket_Crew_FR": (1.50, FRONT_AXLE, 0),
        "Socket_Crew_RL": (-1.50, REAR_AXLE, 0), "Socket_Crew_RR": (1.50, REAR_AXLE, 0),
        "Socket_Crew_FrontJack": (0, -5.05, 0), "Socket_Crew_RearJack": (0, 4.20, 0),
    }
    for n, p in sockets.items():
        objs.append(empty(n, p, 0.15))
    for o in objs:
        parent(o, root)
    return root


def export(root):
    return export_fbx(os.path.join(FBX_DIR, "PLD_Car.fbx"), hierarchy(root))


def stats(root):
    return {o.name: tri_count(o) for o in hierarchy(root) if o.type == "MESH"}
