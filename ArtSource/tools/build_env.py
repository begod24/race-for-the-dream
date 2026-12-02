"""Environment kit: snap-together track modules, pit straight with pit lane, team garage, pit-wall stand,
and trackside props. Track pieces run along -Y (Unity +Z); every piece has Socket_End where the next one snaps.

Material slot names match Unity materials (M_Asphalt, M_Grass, ...); PLDAssetBuilder remaps them by name.
"""
import math, os
import bmesh, bpy
from mathutils import Vector, Matrix
from pld_lib import (box, seg, cyl, sphere, plate, uv_map, solid, make_mat, set_mat, join, empty, parent,
                     collection, clear_collection, set_coll, link, mk_obj, FBX_DIR, export_fbx, hierarchy, tri_count,
                     set_origin)
from pld_env_textures import ENV_DIR, TS_ATLAS as TA, GA_ATLAS as GA
import pld_textures as T

ENV_FBX = os.path.join(FBX_DIR, "Environment")
os.makedirs(ENV_FBX, exist_ok=True)

ROAD_HALF = 6.0      # 12 m track
VERGE = 6.0
TILE = 4.0           # one 64 px surface tile = 4 m


def mats():
    def tex(n):
        return os.path.join(ENV_DIR, n)
    from pld_lib import TEX_DIR
    return {
        "asphalt": make_mat("M_Asphalt", tex("T_Asphalt.png")),
        "asphalt_pit": make_mat("M_AsphaltPit", tex("T_AsphaltPit.png")),
        "grass": make_mat("M_Grass", tex("T_Grass.png")),
        "gravel": make_mat("M_Gravel", tex("T_Gravel.png")),
        "concrete": make_mat("M_Concrete", tex("T_Concrete.png")),
        "kerb": make_mat("M_Kerb", tex("T_Kerb.png")),
        "trackside": make_mat("M_Trackside", tex("T_Trackside.png")),
        "garage": make_mat("M_Garage", os.path.join(os.path.dirname(ENV_DIR), "..", "Livery", "T_GarageBase.png")),
        "props": make_mat("M_Props", os.path.join(os.path.dirname(ENV_DIR), "..", "Livery", "T_PropsBase.png")),
    }


# --------------------------------------------------------------------------- path sampling
def straight_path(length, step=5.0):
    n = max(1, int(round(length / step)))
    return [(Vector((0, -length * i / n, 0)), Vector((0, -1, 0)), length * i / n) for i in range(n + 1)]


def arc_path(radius, angle_deg, turn, step_deg=5.0):
    """turn=+1 right (toward -X when driving along -Y), -1 left."""
    n = max(2, int(round(abs(angle_deg) / step_deg)))
    centre = Vector((-turn * radius, 0, 0))
    out = []
    for i in range(n + 1):
        a = math.radians(angle_deg) * i / n
        # start heading -Y at origin, rotate around centre
        pos = centre + Vector((turn * radius * math.cos(a), -radius * math.sin(a), 0))
        tan = Vector((-turn * math.sin(a), -math.cos(a), 0)).normalized()
        out.append((pos, tan, radius * math.radians(angle_deg) * i / n))
    return out


def right_of(tan):
    return tan.cross(Vector((0, 0, 1))).normalized()     # driver's right


def ribbon(name, path, a, b, z, mat, uv="tile", rect=None, tile=TILE):
    """Flat strip between lateral offsets a(s)..b(s) (positive = driver's right)."""
    fa = a if callable(a) else (lambda s, v=a: v)
    fb = b if callable(b) else (lambda s, v=b: v)
    verts, faces, uvs = [], [], []
    for pos, tan, s in path:
        r = right_of(tan)
        for off in (fa(s), fb(s)):
            verts.append(pos + r * off + Vector((0, 0, z)))
    for i in range(len(path) - 1):
        k = i * 2
        faces.append((k, k + 1, k + 3, k + 2))
    ob = mk_obj(name, verts, faces)
    me = ob.data
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            i, side = divmod(vi, 2)
            s = path[i][2]
            off = (fa(s), fb(s))[side]
            if uv == "tile":
                uvl.data[li].uv = (off / tile, s / tile)
            elif uv == "along":        # texture runs along the strip (kerbs)
                uvl.data[li].uv = (s / tile, side)
            else:                       # solid swatch from the trackside atlas
                u0, v0, u1, v1 = TA.uv(rect, 0.5)
                uvl.data[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
    me.polygons.foreach_set("use_smooth", [False] * len(me.polygons))
    bm = bmesh.new()                      # flat strips: make every face point up
    bm.from_mesh(me)
    bm.normal_update()
    down = [f for f in bm.faces if f.normal.z < 0]
    if down:
        bmesh.ops.reverse_faces(bm, faces=down)
    bm.to_mesh(me)
    bm.free()
    set_mat(ob, mat)
    return ob


def sweep(name, path, offset, profile, mat, atlas_rect=None, along_rect=None, closed=True):
    """Extrude a (lateral, z) profile along the path at a lateral offset (barriers, walls)."""
    n = len(profile)
    verts, faces = [], []
    for pos, tan, s in path:
        r = right_of(tan)
        for dx, z in profile:
            verts.append(pos + r * (offset + dx) + Vector((0, 0, z)))
    for i in range(len(path) - 1):
        for j in range(n if closed else n - 1):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n))
    ob = mk_obj(name, verts, faces)
    me = ob.data
    uvl = me.uv_layers.new(name="UVMap")
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            i, j = divmod(vi, n)
            if along_rect:
                u0, v0, u1, v1 = TA.uv(along_rect)
                t = (path[i][2] / TILE) % 1.0
                hz = profile[j][1] / max(1e-3, max(p[1] for p in profile))
                uvl.data[li].uv = (u0 + (u1 - u0) * t, v0 + (v1 - v0) * hz)
            else:
                u0, v0, u1, v1 = TA.uv(atlas_rect, 0.5)
                uvl.data[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
    set_mat(ob, mat)
    return ob


ARMCO = [(-0.05, 0.45), (0.05, 0.45), (0.05, 0.75), (-0.05, 0.75)]
TYRES = [(-0.6, 0.0), (0.6, 0.0), (0.6, 1.0), (-0.6, 1.0)]
WALL = [(-0.25, 0.0), (0.25, 0.0), (0.2, 1.0), (-0.2, 1.0)]


def end_socket(path, name="Socket_End"):
    pos, tan, _ = path[-1]
    e = empty(name, pos, 0.8, "ARROWS")
    e.rotation_euler = (0, 0, math.atan2(tan.x, -tan.y))   # local -Y aligned with the exit tangent
    return e


def surface(path, M, kerbs=(None, None), gravel=(False, False), lines=True, barrier=("armco", "armco"), verges=(VERGE, VERGE)):
    parts = [ribbon("road", path, -ROAD_HALF, ROAD_HALF, 0.0, M["asphalt"])]
    if lines:
        for sgn in (-1, 1):
            parts.append(ribbon("edge_line", path, sgn * (ROAD_HALF - 0.45), sgn * (ROAD_HALF - 0.25), 0.004,
                                M["trackside"], uv="solid", rect="white_line"))
    for side, sgn in ((0, -1), (1, 1)):
        k = kerbs[side]
        edge = ROAD_HALF
        if k:
            parts.append(ribbon("kerb", path, sgn * ROAD_HALF if sgn > 0 else -ROAD_HALF - 1.2,
                                sgn * (ROAD_HALF + 1.2) if sgn > 0 else -ROAD_HALF, 0.03, M["kerb"], uv="along"))
            edge = ROAD_HALF + 1.2
        if gravel[side]:
            parts.append(ribbon("gravel", path, (edge, edge + 14) if sgn > 0 else (-edge - 14, -edge)) if False else
                         ribbon("gravel", path, edge if sgn > 0 else -edge - 14, edge + 14 if sgn > 0 else -edge, -0.01, M["gravel"]))
            outer = edge + 14
        else:
            vg = verges[side]
            parts.append(ribbon("grass", path, edge if sgn > 0 else -edge - vg, edge + vg if sgn > 0 else -edge,
                                -0.01, M["grass"]))
            outer = edge + vg
        kind = barrier[side]
        if kind == "armco":
            parts.append(sweep("armco", path, sgn * outer, ARMCO, M["trackside"], atlas_rect="armco"))
        elif kind == "tyres":
            parts.append(sweep("tyre_wall", path, sgn * (outer + 0.6), TYRES, M["trackside"], along_rect="tyre_wall"))
        elif kind == "wall":
            parts.append(sweep("wall", path, sgn * (outer + 0.25), WALL, M["concrete"], atlas_rect="wall"))
    return parts


def piece(name, path, parts, extra=()):
    ob = join(parts, name)
    sock = end_socket(path)
    parent(sock, ob)
    for e in extra:
        parent(e, ob)
    return ob


# --------------------------------------------------------------------------- track modules
def track_pieces(M):
    out = {}
    p = straight_path(20); out["Track_Straight_20"] = piece("Track_Straight_20", p, surface(p, M))
    p = straight_path(40, 10); out["Track_Straight_40"] = piece("Track_Straight_40", p, surface(p, M))
    for turn, tag in ((1, "R"), (-1, "L")):
        inner, outer = (1, 0) if turn > 0 else (0, 1)

        def corner(r, ang, nm):
            path = arc_path(r, ang, turn)
            kerbs = [None, None]; kerbs[inner] = True; kerbs[outer] = True
            grav = [False, False]; grav[outer] = True
            bar = ["armco", "armco"]; bar[outer] = "tyres"
            out[nm] = piece(nm, path, surface(path, M, kerbs=tuple(kerbs), gravel=tuple(grav), barrier=tuple(bar)))
        corner(30, 90, f"Track_Corner90_{tag}")
        corner(50, 45, f"Track_Corner45_{tag}")
        corner(15, 180, f"Track_Hairpin_{tag}")
    out["Track_StartFinish_40"] = start_finish(M)
    out["Track_PitStraight_40"] = pit_straight(M)
    out["Track_PitEntry_40"] = pit_branch(M, entry=True)
    out["Track_PitExit_40"] = pit_branch(M, entry=False)
    return out


def start_finish(M):
    path = straight_path(40, 10)
    parts = surface(path, M)
    # start line, chequered finish strip and staggered grid boxes (lines from the atlas)
    parts.append(ribbon("start_line", straight_path(0.4, 0.4), -ROAD_HALF + 0.3, ROAD_HALF - 0.3, 0.005, M["trackside"], uv="solid", rect="white_line"))
    for i in range(8):
        y = -4.0 - i * 4.5
        x = -2.6 if i % 2 == 0 else 2.6
        for (bx0, by0, bx1, by1) in ((-1.6, 0, 1.6, -0.25), (-1.6, 0, -1.4, -2.2), (1.4, 0, 1.6, -2.2)):
            b = box("grid", (x + (bx0 + bx1) / 2, y + (by0 + by1) / 2, 0.005), (abs(bx1 - bx0), abs(by1 - by0), 0.01))
            parts.append(solid(b, TA, "white_line")); set_mat(parts[-1], M["trackside"])
    gantry = start_gantry(M)
    gantry.location = (0, 2.0, 0)
    return piece("Track_StartFinish_40", path, parts, extra=[gantry])


def start_gantry(M):
    parts = []
    for sgn in (-1, 1):
        parts.append(solid(box("pillar", (sgn * 7.5, 0, 3.5), (0.5, 0.5, 7.0)), TA, "post"))
    parts.append(solid(box("beam", (0, 0, 6.6), (15.5, 0.6, 0.8)), TA, "dark"))
    panel = box("lights", (0, -0.32, 5.6), (3.2, 0.1, 1.4))
    uv_map(panel, TA, {"front": ("proj", "start_lights"), "default": ("solid", "dark")})
    parts.append(panel)
    for p in parts:
        set_mat(p, M["trackside"])
    ob = join(parts, "StartGantry")
    for i in range(5):        # individual lamps so the race start can light them one by one
        for j in range(2):
            lamp = solid(cyl(f"StartLamp_{i}_{j}", (0, 0, 0), 0.13, 0.06, axis="Y", n=10), TA, "red")
            set_mat(lamp, M["trackside"])
            lamp.location = (-1.25 + i * 0.625, -0.39, 5.95 - j * 0.7)
            parent(lamp, ob)
    return ob


PIT_WALL = 9.0         # lateral offset of the pit wall (driver's right)
PIT_LANE = (10.0, 22.0)  # fast lane 10..16, working lane 16..22, garages from 22


def pit_straight(M):
    path = straight_path(40, 10)
    parts = surface(path, M, barrier=("armco", None), verges=(VERGE, PIT_WALL - 0.4 - ROAD_HALF))
    parts.append(sweep("pit_wall", path, PIT_WALL, [(-0.4, 0.0), (0.4, 0.0), (0.4, 1.1), (-0.4, 1.1)], M["concrete"], atlas_rect="wall"))
    parts.append(sweep("pit_fence", path, PIT_WALL - 0.4, [(-0.02, 1.1), (0.02, 1.1), (0.02, 4.0), (-0.02, 4.0)], M["trackside"], along_rect="fence_tex"))
    parts.append(ribbon("pit_lane", path, PIT_LANE[0], PIT_LANE[1], 0.0, M["asphalt_pit"]))
    parts.append(ribbon("pit_gap", path, PIT_WALL + 0.4, PIT_LANE[0], 0.0, M["concrete"]))
    parts.append(ribbon("fast_lane_line", path, 15.9, 16.1, 0.004, M["trackside"], uv="solid", rect="white_line"))
    socks = []
    for i in range(4):      # 4 pit boxes per 40 m piece, garage sockets behind them
        y = -5.0 - i * 10.0
        for (x0, y0, x1, y1) in ((16.2, y + 4.8, 21.8, y + 4.6), (16.2, y - 4.6, 21.8, y - 4.8)):
            b = box("box_line", ((x0 + x1) / 2 * -1, (y0 + y1) / 2, 0.005), (abs(x1 - x0), abs(y1 - y0), 0.01))
            parts.append(solid(b, TA, "yellow_line")); set_mat(parts[-1], M["trackside"])
        s = empty(f"Socket_Garage_{i}", (-PIT_LANE[1], y, 0), 1.0, "ARROWS")
        s.rotation_euler = (0, 0, math.radians(90))
        socks.append(s)
        b = empty(f"Socket_PitBox_{i}", (-19.0, y, 0), 0.8, "ARROWS")
        socks.append(b)
    s = empty("Socket_PitWallStand", (-(PIT_WALL + 1.5), -20.0, 0), 1.0, "ARROWS")
    s.rotation_euler = (0, 0, math.radians(90))      # strategists look over the wall at the track
    socks.append(s)
    return piece("Track_PitStraight_40", path, parts, extra=socks)


def pit_branch(M, entry=True):
    """Main road + pit lane that peels off (entry) or merges back (exit) on the driver's right."""
    path = straight_path(40, 2.5)
    parts = surface(path, M, barrier=("armco", None))

    def lane_inner(s):
        k = s / 40.0 if entry else 1 - s / 40.0
        return ROAD_HALF + (PIT_LANE[0] - ROAD_HALF) * k * k * (3 - 2 * k)

    parts.append(ribbon("pit_lane", path, lane_inner, lambda s: lane_inner(s) + 6.0, 0.001, M["asphalt_pit"]))
    parts.append(ribbon("pit_line", path, lambda s: lane_inner(s) - 0.2, lane_inner, 0.005, M["trackside"], uv="solid", rect="white_line"))
    return piece("Track_PitEntry_40" if entry else "Track_PitExit_40", path, parts)


# --------------------------------------------------------------------------- garage
def garage(M):
    g = M["garage"]
    W, D, H = 12.0, 16.0, 5.5          # opening faces -Y, origin at the front centre of the floor
    parts = []
    fl = box("floor", (0, D / 2, 0.02), (W, D, 0.04))
    uv_map(fl, GA, {"top": ("proj", "floor_tex"), "default": ("solid", "floor")}); parts.append(fl)
    for sgn in (-1, 1):
        w = box("side_wall", (sgn * (W / 2 + 0.15), D / 2, H / 2), (0.3, D, H))
        uv_map(w, GA, {"side": ("proj", "wall_panel"), "side_l": ("proj", "wall_panel"), "default": ("solid", "wall")})
        parts.append(w)
    back = box("back_wall", (0, D + 0.15, H / 2), (W + 0.6, 0.3, H))
    uv_map(back, GA, {"front": ("proj", "wall_panel"), "default": ("solid", "wall")}); parts.append(back)
    ban = box("banner", (0, D - 0.02, 3.3), (6.0, 0.04, 2.6))
    uv_map(ban, GA, {"front": ("proj", "banner"), "default": ("solid", "primary")}); parts.append(ban)
    parts.append(solid(box("ceiling", (0, D / 2, H + 0.1), (W + 0.6, D + 0.3, 0.2)), GA, "dark"))
    for i in range(3):
        parts.append(solid(box("light", (0, 3 + i * 5, H - 0.05), (3.0, 0.6, 0.08)), GA, "light"))
    hdr = box("header", (0, -0.15, H - 0.4), (W + 0.6, 0.3, 0.8))
    uv_map(hdr, GA, {"front": ("proj", "door"), "default": ("solid", "dark")}); parts.append(hdr)
    parts.append(solid(cyl("roller_door", (0, 0.2, H - 0.5), 0.35, W, axis="X", n=10), GA, "grey"))
    # work areas
    for sgn in (-1, 1):
        bench = box("bench", (sgn * (W / 2 - 0.5), 9.0, 0.45), (0.9, 3.0, 0.9))
        uv_map(bench, GA, {"top": ("proj", "bench"), "default": ("proj", "bench")}); parts.append(bench)
        peg = box("pegboard", (sgn * (W / 2 - 0.02), 9.0, 1.8), (0.04, 3.0, 1.4))
        uv_map(peg, GA, {"default": ("proj", "pegboard")}); parts.append(peg)
        shelf = box("shelves", (sgn * (W / 2 - 0.4), 13.5, 1.4), (0.7, 2.6, 2.8))
        uv_map(shelf, GA, {"default": ("proj", "boxes")}); parts.append(shelf)
    # tyre rack with sets
    rack = box("tyre_rack", (-3.5, D - 0.6, 1.2), (3.0, 0.9, 2.4))
    uv_map(rack, GA, {"front": ("proj", "rack"), "default": ("solid", "dark")}); parts.append(rack)
    # engineer desk (back right): desk, 3 monitors, 2 chairs
    parts.append(solid(box("desk", (3.6, D - 1.2, 0.75), (3.2, 1.0, 0.06)), GA, "grey"))
    for x in (2.4, 4.8):
        parts.append(solid(box("desk_leg", (x, D - 1.2, 0.37), (0.06, 0.9, 0.74)), GA, "dark"))
    for i, x in enumerate((2.6, 3.6, 4.6)):
        mon = box("monitor", (x, D - 1.45, 1.15), (0.9, 0.05, 0.55), rot=(-8, 0, 0))
        uv_map(mon, GA, {"front": ("proj", "screens"), "default": ("solid", "dark")}); parts.append(mon)
    for x in (3.0, 4.2):
        parts.append(solid(box("chair_seat", (x, D - 2.0, 0.5), (0.5, 0.5, 0.08)), GA, "primary"))
        parts.append(solid(box("chair_back", (x, D - 1.78, 0.85), (0.5, 0.06, 0.6)), GA, "primary"))
        parts.append(solid(cyl("chair_post", (x, D - 2.0, 0.25), 0.04, 0.5, n=6), GA, "dark"))
    # car stands (front/rear) where the car sits in the garage
    for y, w in ((3.6, 0.5), (7.2, 0.6)):
        parts.append(solid(box("stand", (0, y, 0.12), (w, 0.3, 0.24)), GA, "primary"))
    for p in parts:
        set_mat(p, g)
    ob = join(parts, "PLD_Garage")
    for nm, loc, rot in (("Socket_CarInGarage", (0, 5.5, 0), 180), ("Socket_EngineerDesk", (3.6, D - 2.2, 0), 180),
                         ("Socket_Crew_Bench_L", (-4.8, 9.0, 0), -90), ("Socket_Crew_Bench_R", (4.8, 9.0, 0), 90),
                         ("Socket_GarageCamera", (5.0, -3.0, 2.2), 0)):
        e = empty(nm, loc, 0.6, "ARROWS")
        e.rotation_euler = (0, 0, math.radians(rot))
        parent(e, ob)
    return ob


def pit_wall_stand(M):
    g = M["garage"]
    parts = [solid(box("deck", (0, 0, 0.6), (6.0, 2.0, 0.1)), GA, "dark"),
             solid(box("roof", (0, 0.2, 3.0), (6.4, 2.6, 0.12)), GA, "primary"),
             solid(box("roof_edge", (0, -1.1, 2.9), (6.4, 0.06, 0.25)), GA, "secondary")]
    for sgn in (-1, 1):
        parts.append(solid(box("post", (sgn * 3.0, 0.9, 1.8), (0.12, 0.12, 2.4)), GA, "grey"))
        parts.append(solid(box("leg", (sgn * 2.8, 0, 0.3), (0.2, 1.8, 0.6)), GA, "grey"))
    parts.append(solid(box("counter", (0, -0.6, 1.3), (5.6, 0.7, 0.06)), GA, "grey"))
    for i in range(4):
        # screens face the strategists on the stools (+Y), tilted back a little
        mon = box("pw_monitor", (-2.1 + i * 1.4, -0.85, 1.65), (1.1, 0.06, 0.62), rot=(12, 0, 0))
        uv_map(mon, GA, {"back": ("proj", "pitwall_screens"), "default": ("solid", "dark")})
        parts.append(mon)
    for i in range(3):
        x = -1.4 + i * 1.4
        parts.append(solid(box("stool_seat", (x, 0.1, 1.35), (0.45, 0.45, 0.08)), GA, "primary"))
        parts.append(solid(cyl("stool_post", (x, 0.1, 0.95), 0.04, 0.75, n=6), GA, "dark"))
    for p in parts:
        set_mat(p, g)
    ob = join(parts, "PLD_PitWallStand")
    for i in range(3):
        e = empty(f"Socket_Strategist_{i}", (-1.4 + i * 1.4, 0.1, 0.65), 0.4, "ARROWS")
        e.rotation_euler = (0, 0, 0)
        parent(e, ob)
    return ob


# --------------------------------------------------------------------------- trackside props
def trackside_props(M):
    ts = M["trackside"]
    out = {}

    def fin(parts, name, mat=ts):
        for p in parts:
            set_mat(p, mat)
        out[name] = join(parts, name)
        return out[name]

    # grandstand 20 m: stepped seating + roof
    parts = []
    for i in range(6):
        st = box("step", (0, 1.0 + i * 1.0, 0.4 + i * 0.6), (20.0, 1.0, 0.8 + i * 1.2))
        uv_map(st, TA, {"front": ("proj", "seats"), "top": ("proj", "seats"), "default": ("solid", "grey")})
        parts.append(st)
    parts.append(solid(box("back", (0, 6.6, 3.0), (20.0, 0.3, 6.0)), TA, "grey"))
    roof = box("roof", (0, 3.6, 6.4), (20.4, 7.0, 0.25))
    uv_map(roof, TA, {"bottom": ("solid", "dark"), "default": ("proj", "roof")}); parts.append(roof)
    for x in (-9.5, 0.0, 9.5):
        parts.append(solid(box("roof_post", (x, 6.4, 3.2), (0.3, 0.3, 6.4)), TA, "post"))
    wad = box("wall_ad", (0, -0.1, 0.5), (20.0, 0.2, 1.0))
    uv_map(wad, TA, {"front": ("proj", "wall_ad"), "default": ("solid", "wall")}); parts.append(wad)
    fin(parts, "PLD_Grandstand_20")
    # billboards (4 sponsor variants)
    for i in range(4):
        board = box("board", (0, 0, 3.6), (8.0, 0.25, 2.0))
        uv_map(board, TA, {"front": ("proj", f"ad_{i}"), "back": ("proj", "sign_back"), "default": ("solid", "post")})
        legs = [solid(box("leg", (sx, 0.05, 1.3), (0.25, 0.25, 2.6)), TA, "post") for sx in (-3.0, 3.0)]
        fin([board] + legs, f"PLD_Billboard_{i}")
    # control tower
    parts = [solid(box("base", (0, 0, 4.0), (6.0, 6.0, 8.0)), TA, "wall")]
    top = box("cabin", (0, 0, 9.5), (8.0, 8.0, 3.0))
    uv_map(top, TA, {"side": ("proj", "windows"), "side_l": ("proj", "windows"), "front": ("proj", "windows"),
                     "back": ("proj", "windows"), "default": ("solid", "dark")}); parts.append(top)
    parts.append(solid(box("roof", (0, 0, 11.15), (8.6, 8.6, 0.3)), TA, "grey"))
    fin(parts, "PLD_ControlTower")
    # marshal post
    hut = box("hut", (0, 0, 1.3), (2.0, 2.0, 2.6))
    uv_map(hut, TA, {"front": ("proj", "marshal"), "default": ("solid", "orange")})
    fin([hut, solid(box("hut_roof", (0, 0, 2.7), (2.4, 2.4, 0.2)), TA, "dark"),
         solid(box("flag_pole", (0.8, -1.1, 3.4), (0.05, 0.05, 1.4)), TA, "post"),
         solid(box("flag", (1.15, -1.1, 3.8), (0.6, 0.02, 0.4)), TA, "yellow")], "PLD_MarshalPost")
    # light pole, tree, cones, pit sign
    fin([solid(cyl("pole", (0, 0, 6.0), 0.15, 12.0, n=8), TA, "post"),
         solid(box("lamp_head", (0, -0.6, 12.0), (0.5, 1.4, 0.25)), TA, "dark"),
         solid(box("lamp", (0, -0.9, 11.86), (0.4, 0.7, 0.04)), TA, "lamp")], "PLD_LightPole")
    trunk = cyl("trunk", (0, 0, 1.5), 0.25, 3.0, n=6)
    uv_map(trunk, TA, {"default": ("proj", "bark")})
    crown = sphere("crown", (0, 0, 4.6), 2.2, seg=7, rings=5, scale=(1, 1, 1.25))
    uv_map(crown, TA, {"default": ("proj", "foliage")})
    fin([trunk, crown], "PLD_Tree")
    fin([solid(cyl("cone", (0, 0, 0.35), 0.18, 0.7, n=8, r2=0.03), TA, "orange"),
         solid(box("cone_base", (0, 0, 0.02), (0.4, 0.4, 0.04)), TA, "orange")], "PLD_Cone")
    sign = box("sign", (0, 0, 2.2), (2.0, 0.1, 0.5))
    uv_map(sign, TA, {"front": ("proj", "pit_sign"), "default": ("solid", "dark")})
    fin([sign, solid(box("sign_post", (0, 0.06, 1.0), (0.1, 0.1, 2.0)), TA, "post")], "PLD_PitSign")
    # stand-alone barrier sections (10 m) for free placement
    p = straight_path(10, 10)
    fin([sweep("armco", p, 0, ARMCO, ts, atlas_rect="armco")] +
        [solid(box("post", (0, -i * 2.0, 0.35), (0.12, 0.12, 0.7)), TA, "post") for i in range(6)], "PLD_Armco_10")
    fin([sweep("tyres", p, 0, TYRES, ts, along_rect="tyre_wall")], "PLD_TyreWall_10")
    fin([sweep("wall", p, 0, WALL, M["concrete"], atlas_rect="wall"),
         sweep("fence", p, 0, [(-0.02, 1.0), (0.02, 1.0), (0.02, 3.5), (-0.02, 3.5)], ts, along_rect="fence_tex")],
        "PLD_ConcreteWall_Fence_10")
    return out


# --------------------------------------------------------------------------- build / export
def build():
    clear_collection("Environment")
    set_coll(collection("Environment"))
    M = mats()
    objs = {}       # (modular track_pieces() kept for prototyping; the real circuit is build_circuit.py)
    objs["PLD_Garage"] = garage(M)
    objs["PLD_PitWallStand"] = pit_wall_stand(M)
    objs.update(trackside_props(M))
    return objs


def export(objs):
    paths = []
    for name, ob in objs.items():
        loc = ob.location.copy()
        ob.location = (0, 0, 0)
        paths.append(export_fbx(os.path.join(ENV_FBX, f"{name}.fbx"), hierarchy(ob)))
        ob.location = loc
    return paths


def stats(objs):
    return {n: sum(tri_count(o) for o in hierarchy(ob) if o.type == "MESH") for n, ob in objs.items()}


# --------------------------------------------------------------------------- preview layout
LAYOUT = ["Track_PitEntry_40", "Track_PitStraight_40", "Track_StartFinish_40", "Track_PitExit_40", "Track_Straight_40",
          "Track_Corner90_R", "Track_Straight_20", "Track_Hairpin_R", "Track_Straight_40", "Track_Corner45_L"]


def preview_layout(objs, car=None):
    """Chain modules by their Socket_End into a sample circuit section with garages and trackside dressing."""
    from build_all import copy_tree
    clear_collection("TrackPreview")
    tp = collection("TrackPreview")

    def place(name, mw):
        c = copy_tree(objs[name], tp)
        c.matrix_world = mw
        bpy.context.view_layer.update()
        return c

    mw = Matrix.Identity(4)
    placed = []
    for n in LAYOUT:
        ob = place(n, mw)
        placed.append(ob)
        mw = next(ch for ch in ob.children if ch.name.startswith("Socket_End")).matrix_world.copy()
    pit = placed[1]
    for ch in pit.children:
        if ch.name.startswith("Socket_Garage"):
            place("PLD_Garage", ch.matrix_world.copy())
        if ch.name.startswith("Socket_PitWallStand"):
            place("PLD_PitWallStand", ch.matrix_world.copy())
    sf = placed[2].matrix_world
    place("PLD_Grandstand_20", sf @ Matrix.Translation((14, -20, 0)) @ Matrix.Rotation(math.radians(90), 4, "Z"))
    place("PLD_Billboard_1", sf @ Matrix.Translation((11, -4, 0)) @ Matrix.Rotation(math.radians(90), 4, "Z"))
    place("PLD_Billboard_3", placed[4].matrix_world @ Matrix.Translation((12, -20, 0)) @ Matrix.Rotation(math.radians(90), 4, "Z"))
    place("PLD_MarshalPost", placed[4].matrix_world @ Matrix.Translation((14, -34, 0)))
    place("PLD_ControlTower", pit.matrix_world @ Matrix.Translation((-30, -20, 0)))
    for x, y in ((16, 30), (20, 10), (-40, -60), (18, -60), (24, -45), (30, -90), (-20, -110)):
        place("PLD_Tree", Matrix.Translation((x, y, 0)))
    if car is not None:
        box = next(ch for ch in pit.children if ch.name.startswith("Socket_PitBox_1"))
        c = copy_tree(car, tp)
        c.matrix_world = box.matrix_world.copy()
    return tp
