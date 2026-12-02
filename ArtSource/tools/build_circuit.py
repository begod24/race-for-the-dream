"""Kingsfield Circuit — a full closed circuit built along a real-world centre line (Silverstone reference data,
TUM Racetrack Database, LGPL-3.0; see ArtSource/data/README.md).

Everything follows the spline: track (real widths), kerbs where the curvature demands them, tarmac run-off strip,
gravel traps on the outside of corners (width grows with corner severity), grass, tyre walls in corners and
concrete walls + debris fences on straights, a start grid, start gantry, pit lane with entry/exit, pit wall,
garage sockets and a pit building. Trackside dressing (grandstands, billboards, marshal posts, trees, tower) is
exported as Spawn_<Prefab>_<n> empties that PLDAssetBuilder fills with prefabs in Unity.

Also writes Assets/_Project/Data/Tracks/Kingsfield.json (Unity coordinates) with the centre line, widths,
pit-lane path, pit boxes, grid slots, sectors and X-mode (active aero) zones.
"""
import json, math, os
import bmesh, bpy
import numpy as np
from mathutils import Vector, Matrix
from pld_lib import (box, cyl, uv_map, solid, set_mat, join, empty, parent, collection, clear_collection, set_coll,
                     mk_obj, FBX_DIR, PROJECT, ART, export_fbx, hierarchy, tri_count)
from pld_env_textures import TS_ATLAS as TA
import build_env as E

NAME = "Kingsfield"
DATA = os.path.join(ART, "data", "Silverstone_centerline.csv")
TRACK_JSON = os.path.join(PROJECT, "Assets", "_Project", "Data", "Tracks", f"{NAME}.json")
CHUNK = 100            # samples per mesh chunk (~500 m) for culling
TILE = 4.0

PIT_BEFORE, PIT_AFTER = 75, 70          # pit lane span (samples) around the start line
PIT_RAMP = 22                           # samples to blend the pit lane in / out
PIT_LANE_IN, PIT_LANE_OUT = 13.0, 23.0  # lateral offsets of the pit lane (driver's right = infield)
PIT_WALL = 11.0
GARAGE_SPAN = 34                        # garages either side of the line (samples)


# --------------------------------------------------------------------------- data
class Track:
    def __init__(self):
        rows = [tuple(map(float, l.split(","))) for l in open(DATA) if not l.startswith("#")]
        self.n = len(rows)
        self.pos = [Vector((x, y, 0.0)) for x, y, _, _ in rows]
        self.w_r = np.array([r[2] for r in rows])
        self.w_l = np.array([r[3] for r in rows])
        n = self.n
        self.tan = [(self.pos[(i + 1) % n] - self.pos[i - 1]).normalized() for i in range(n)]
        self.right = [t.cross(Vector((0, 0, 1))).normalized() for t in self.tan]
        self.s = np.zeros(n + 1)
        for i in range(n):
            self.s[i + 1] = self.s[i] + (self.pos[(i + 1) % n] - self.pos[i]).length
        self.length = self.s[-1]
        head = np.array([math.atan2(t.y, t.x) for t in self.tan])
        d = np.array([(head[(i + 1) % n] - head[i] + math.pi) % (2 * math.pi) - math.pi for i in range(n)])
        ds = np.array([max(0.1, self.s[i + 1] - self.s[i]) for i in range(n)])
        k = d / ds                               # signed curvature, >0 = turning left
        self.k = self.smooth(k, 5)

    def smooth(self, a, r):
        n = len(a)
        return np.array([np.mean([a[(i + j) % n] for j in range(-r, r + 1)]) for i in range(n)])

    def wrap(self, i):
        return i % self.n

    def pit_index(self, i):
        """Signed sample offset from the start line, in (-n/2, n/2]."""
        i = self.wrap(i)
        return i if i <= self.n // 2 else i - self.n


# --------------------------------------------------------------------------- mesh helpers
def band(name, T, idx, a, b, z, mat, uv="tile", rect=None, keep=None):
    """Strip over sample indices idx (consecutive), lateral offsets a[i]..b[i] (+ = driver's right)."""
    verts, faces = [], []
    for j, i in enumerate(idx):
        i = T.wrap(i)
        for off in (a[i], b[i]):
            verts.append(T.pos[i] + T.right[i] * off + Vector((0, 0, z)))
    for j in range(len(idx) - 1):
        if keep is None or keep(T.wrap(idx[j])):
            k = j * 2
            faces.append((k, k + 1, k + 3, k + 2))
    if not faces:
        return None
    ob = mk_obj(name, verts, faces)
    me = ob.data
    uvl = me.uv_layers.new(name="UVMap")
    s0 = T.s[T.wrap(idx[0])]
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            j, side = divmod(vi, 2)
            i = T.wrap(idx[j])
            s = s0 + sum(0 for _ in ()) + (T.s[i] - s0 if T.s[i] >= s0 else T.s[i] + T.length - s0)
            off = (a[i], b[i])[side]
            if uv == "tile":
                uvl.data[li].uv = (off / TILE, s / TILE)
            elif uv == "along":
                uvl.data[li].uv = (s / TILE, side)
            else:
                u0, v0, u1, v1 = TA.uv(rect, 0.5)
                uvl.data[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
    _finish(me)
    set_mat(ob, mat)
    return ob


def wall(name, T, idx, off, profile, mat, rect=None, along=None, keep=None):
    n = len(profile)
    verts, faces = [], []
    for j, i in enumerate(idx):
        i = T.wrap(i)
        for dx, z in profile:
            verts.append(T.pos[i] + T.right[i] * (off[i] + dx) + Vector((0, 0, z)))
    for j in range(len(idx) - 1):
        if keep is None or keep(T.wrap(idx[j])):
            for p in range(n):
                a, b = j * n + p, j * n + (p + 1) % n
                faces.append((a, b, b + n, a + n))
    if not faces:
        return None
    ob = mk_obj(name, verts, faces)
    me = ob.data
    uvl = me.uv_layers.new(name="UVMap")
    top = max(p[1] for p in profile) or 1
    for poly in me.polygons:
        for li in poly.loop_indices:
            vi = me.loops[li].vertex_index
            j, p = divmod(vi, n)
            if along:
                u0, v0, u1, v1 = TA.uv(along)
                t = (j * 5.0 / TILE) % 1.0
                uvl.data[li].uv = (u0 + (u1 - u0) * t, v0 + (v1 - v0) * profile[p][1] / top)
            else:
                u0, v0, u1, v1 = TA.uv(rect, 0.5)
                uvl.data[li].uv = ((u0 + u1) / 2, (v0 + v1) / 2)
    _drop_loose(me)
    set_mat(ob, mat)
    return ob


def _finish(me):
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    down = [f for f in bm.faces if f.normal.z < 0]
    if down:
        bmesh.ops.reverse_faces(bm, faces=down)
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(me)
    bm.free()


def _drop_loose(me):
    bm = bmesh.new()
    bm.from_mesh(me)
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(me)
    bm.free()


def bake_into_mesh(ob, mw):
    """Place a (nested) object by baking the transform into its meshes: FBX with baked axes mangles
    transforms of grandchildren, so exported hierarchies keep identity transforms below the root."""
    bpy.context.view_layer.update()
    for o in hierarchy(ob):
        world = mw @ (ob.matrix_world.inverted() @ o.matrix_world)
        if o.type == "MESH":
            o.data.transform(world)
    for o in hierarchy(ob):
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.matrix_basis = Matrix.Identity(4)


def yaw_for(direction):
    """Z rotation that points an object's local -Y (our 'forward') along direction."""
    return math.atan2(direction.x, -direction.y)


# --------------------------------------------------------------------------- layout arrays
def layout(T):
    n = T.n
    L = {}
    corner_l = np.maximum(0, -T.k)   # turning right -> outside is the left side
    corner_r = np.maximum(0, T.k)
    sev = np.abs(T.k)
    pit = np.array([T.pit_index(i) for i in range(n)])
    in_pit = (pit >= -PIT_BEFORE) & (pit <= PIT_AFTER)

    def ramp(i):
        """0..1 pit-lane blend (entry / main / exit)."""
        p = pit[i]
        if p < -PIT_BEFORE or p > PIT_AFTER:
            return 0.0
        t = min((p + PIT_BEFORE) / PIT_RAMP, (PIT_AFTER - p) / PIT_RAMP, 1.0)
        return t * t * (3 - 2 * t)
    L["pit_blend"] = np.array([ramp(i) for i in range(n)])
    L["in_pit"] = in_pit
    L["kerb"] = sev > 1 / 260.0
    for side, sgn, w, cor in (("R", 1, T.w_r, corner_r), ("L", -1, T.w_l, corner_l)):
        edge = w.copy()
        kerb_w = np.where(L["kerb"], 1.6, 0.0)
        e1 = edge + kerb_w
        e2 = e1 + 3.0                                           # tarmac run-off strip
        run = np.clip(6 + 7000 * cor, 6, 42)
        run = T.smooth(run, 12)
        if side == "R":                                         # pit side: straight is bounded by the pit wall
            run = np.where(in_pit, np.minimum(run, PIT_WALL - 0.5 - e2), run)
        gravel = run > 14
        L[side] = dict(sgn=sgn, edge=edge, e1=e1, e2=e2, run=run, gravel=gravel, e3=e2 + run, e4=e2 + run + 14)
    return L


def S(sgn, arr):
    """Signed lateral array for a side."""
    return sgn * arr


# --------------------------------------------------------------------------- build
def build_chunk(T, L, M, i0, i1):
    idx = list(range(i0, i1 + 1))
    parts = []
    add = lambda o: parts.append(o) if o else None
    zero = np.zeros(T.n)
    add(band("road", T, idx, -T.w_l, T.w_r, 0.0, M["asphalt"]))
    add(band("line_l", T, idx, -T.w_l + 0.25, -T.w_l + 0.45, 0.004, M["trackside"], uv="solid", rect="white_line"))
    add(band("line_r", T, idx, T.w_r - 0.45, T.w_r - 0.25, 0.004, M["trackside"], uv="solid", rect="white_line",
             keep=lambda i: L["pit_blend"][i] < 0.05 or not L["in_pit"][i] or True))
    for side in ("L", "R"):
        d = L[side]
        sg = d["sgn"]

        def lat(a):
            return S(sg, a)

        def pair(a, b):
            return (lat(b), lat(a)) if sg < 0 else (lat(a), lat(b))
        a, b = pair(d["edge"], d["e1"])
        add(band(f"kerb_{side}", T, idx, a, b, 0.03, M["kerb"], uv="along", keep=lambda i: L["kerb"][i]))
        a, b = pair(d["e1"], d["e2"])
        add(band(f"runoff_{side}", T, idx, a, b, -0.002, M["asphalt_pit"]))
        a, b = pair(d["e2"], d["e3"])
        add(band(f"gravel_{side}", T, idx, a, b, -0.004, M["gravel"], keep=lambda i, d=d: d["gravel"][i]))
        add(band(f"grass_{side}", T, idx, a, b, -0.006, M["grass"], keep=lambda i, d=d: not d["gravel"][i]))
        # barriers: tyre walls behind gravel, concrete wall + debris fence elsewhere (pit side handled separately)
        off = lat(d["e3"] + 0.6)
        keep_t = (lambda i, d=d: d["gravel"][i]) if side == "L" else (lambda i, d=d: d["gravel"][i] and not L["in_pit"][i])
        keep_w = (lambda i, d=d: not d["gravel"][i]) if side == "L" else (lambda i, d=d: not d["gravel"][i] and not L["in_pit"][i])
        add(wall(f"tyres_{side}", T, idx, off, E.TYRES, M["trackside"], along="tyre_wall", keep=keep_t))
        add(wall(f"wall_{side}", T, idx, lat(d["e3"] + 0.3), E.WALL, M["concrete"], rect="wall", keep=keep_w))
        add(wall(f"fence_{side}", T, idx, lat(d["e3"] + 0.3), [(-0.02, 1.0), (0.02, 1.0), (0.02, 3.6), (-0.02, 3.6)],
                 M["trackside"], along="fence_tex", keep=keep_w))
        a, b = pair(d["e3"], d["e4"])
        add(band(f"grass_out_{side}", T, idx, a, b, -0.008, M["grass"],
                 keep=(lambda i: True) if side == "L" else (lambda i: not L["in_pit"][i])))
    # pit lane, pit wall, pit apron
    pb = L["pit_blend"]
    inner = T.w_r + (PIT_LANE_IN - T.w_r) * pb
    outer = inner + (PIT_LANE_OUT - PIT_LANE_IN) * np.clip(pb * 1.5, 0, 1)
    add(band("pit_lane", T, idx, inner, outer, 0.002, M["asphalt_pit"], keep=lambda i: L["in_pit"][i]))
    add(band("pit_line", T, idx, inner - 0.2, inner, 0.005, M["trackside"], uv="solid", rect="white_line", keep=lambda i: L["in_pit"][i]))
    add(band("fast_lane", T, idx, np.full(T.n, 17.9), np.full(T.n, 18.1), 0.006, M["trackside"], uv="solid", rect="white_line",
             keep=lambda i: pb[i] > 0.99))
    pit_wall = np.full(T.n, PIT_WALL)
    keep_pw = lambda i: pb[i] > 0.9
    add(wall("pit_wall", T, idx, pit_wall, [(-0.4, 0.0), (0.4, 0.0), (0.4, 1.1), (-0.4, 1.1)], M["concrete"], rect="wall", keep=keep_pw))
    add(wall("pit_fence", T, idx, pit_wall - np.full(T.n, 0.4), [(-0.02, 1.1), (0.02, 1.1), (0.02, 4.0), (-0.02, 4.0)],
             M["trackside"], along="fence_tex", keep=keep_pw))
    add(band("pit_gap", T, idx, np.full(T.n, PIT_WALL + 0.4), np.full(T.n, PIT_LANE_IN), 0.001, M["concrete"], keep=keep_pw))
    gar = lambda i: abs(T.pit_index(i)) <= GARAGE_SPAN + 2
    add(band("garage_apron", T, idx, np.full(T.n, PIT_LANE_OUT), np.full(T.n, PIT_LANE_OUT + 18), 0.001, M["concrete"], keep=gar))
    add(wall("pit_building", T, idx, np.full(T.n, PIT_LANE_OUT + 8.0),
             [(-8.2, 5.6), (8.2, 5.6), (8.2, 11.0), (-8.2, 11.0)], M["trackside"], along="windows", keep=gar))
    add(wall("pit_roof", T, idx, np.full(T.n, PIT_LANE_OUT + 8.0),
             [(-9.5, 11.0), (8.5, 11.0), (8.5, 11.4), (-9.5, 11.4)], M["trackside"], rect="grey", keep=gar))
    return parts


def build(M=None):
    clear_collection("Circuit")
    set_coll(collection("Circuit"))
    M = M or E.mats()
    T = Track()
    L = layout(T)
    root = empty(f"Track_{NAME}", (0, 0, 0), 5.0, "ARROWS")
    for c0 in range(0, T.n, CHUNK):
        c1 = min(c0 + CHUNK, T.n)
        parts = build_chunk(T, L, M, c0, c1)
        ob = join(parts, f"Section_{c0 // CHUNK:02d}")
        parent(ob, root)
    # ground plane under everything
    xs = [p.x for p in T.pos]; ys = [p.y for p in T.pos]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    size = max(max(xs) - min(xs), max(ys) - min(ys)) + 800
    g = mk_obj("Ground", [(cx - size / 2, cy - size / 2, -0.05), (cx + size / 2, cy - size / 2, -0.05),
                          (cx + size / 2, cy + size / 2, -0.05), (cx - size / 2, cy + size / 2, -0.05)], [(0, 1, 2, 3)])
    uvl = g.data.uv_layers.new(name="UVMap")
    for li, loop in enumerate(g.data.loops):
        v = g.data.vertices[loop.vertex_index].co
        uvl.data[li].uv = (v.x / TILE, v.y / TILE)
    _finish(g.data)
    set_mat(g, M["grass"])
    parent(g, root)
    dress(T, L, M, root)
    write_json(T, L)
    return root


# --------------------------------------------------------------------------- start / grid / pit sockets + dressing
def place_empty(name, pos, yaw, root, size=1.0):
    e = empty(name, pos, size, "ARROWS")
    e.rotation_euler = (0, 0, yaw)
    parent(e, root)
    return e


def dress(T, L, M, root):
    n = T.n
    # start line (chequered) + grid boxes + grid sockets
    t0 = T.tan[0]
    sl = box("start_line", tuple(T.pos[0] + Vector((0, 0, 0.006))), (T.w_l[0] + T.w_r[0], 0.8, 0.01), rot=(0, 0, math.degrees(yaw_for(t0))))
    uv_map(sl, TA, {"default": ("proj", "checker")}); set_mat(sl, M["trackside"])
    grid_parts = [sl]
    for g in range(20):
        i = T.wrap(-2 - int(round(g * 1.6)))
        lat = 3.0 if g % 2 == 0 else -3.0
        p = T.pos[i] + T.right[i] * lat
        yaw = math.degrees(yaw_for(T.tan[i]))
        for (dx, dy, w, h) in ((0, 0.0, 3.0, 0.22), (-1.4, 1.1, 0.2, 2.2), (1.4, 1.1, 0.2, 2.2)):
            off = T.right[i] * dx - T.tan[i] * dy
            b = box("grid", tuple(p + off + Vector((0, 0, 0.006))), (w, h, 0.01), rot=(0, 0, yaw))
            solid(b, TA, "white_line"); set_mat(b, M["trackside"]); grid_parts.append(b)
        place_empty(f"Socket_Grid_{g:02d}", p - T.tan[i] * 1.6, yaw_for(T.tan[i]), root, 0.8)
    gp = join(grid_parts, "StartGrid"); parent(gp, root)
    gantry = E.start_gantry(M)
    bake_into_mesh(gantry, Matrix.Translation(T.pos[T.wrap(3)]) @ Matrix.Rotation(yaw_for(T.tan[3]), 4, "Z"))
    parent(gantry, root)
    for lamp in list(gantry.children):     # keep the hierarchy two levels deep (FBX baked-axes bug below that)
        lamp.parent = root
    place_empty("Socket_StartFinish", T.pos[0], yaw_for(t0), root)
    # pit boxes, garages, pit wall stands
    k = 0
    for p in range(-GARAGE_SPAN, GARAGE_SPAN + 1, 3):     # ~15 m per team garage
        i = T.wrap(p)
        t, r = T.tan[i], T.right[i]
        place_empty(f"Socket_Garage_{k:02d}", T.pos[i] + r * PIT_LANE_OUT, yaw_for(-r), root)
        place_empty(f"Socket_PitBox_{k:02d}", T.pos[i] + r * (PIT_LANE_OUT - 3.0), yaw_for(t), root, 0.8)
        if k % 2 == 0:
            place_empty(f"Spawn_PLD_PitWallStand_{k:02d}", T.pos[i] + r * (PIT_WALL + 1.6), yaw_for(-r), root)
        k += 1
    place_empty("Spawn_PLD_ControlTower_00", T.pos[T.wrap(GARAGE_SPAN + 8)] + T.right[T.wrap(GARAGE_SPAN + 8)] * 40, 0, root)
    # grandstands: main straight (left side) + outside of the slowest corners
    gs = 0
    for p in range(-28, 30, 5):
        i = T.wrap(p)
        place_empty(f"Spawn_PLD_Grandstand_20_{gs:02d}", T.pos[i] - T.right[i] * (L["L"]["e4"][i] + 2), yaw_for(T.right[i]), root)
        gs += 1
    order = np.argsort(-np.abs(T.k))
    picked = []
    for i in order:
        if all(min(abs(i - j), n - abs(i - j)) > 90 for j in picked) and not L["in_pit"][i]:
            picked.append(int(i))
        if len(picked) == 7:
            break
    bb = mp = 0
    for i in picked:
        side = "L" if T.k[i] < 0 else "R"
        d = L[side]
        sg = d["sgn"]
        out = T.right[i] * sg
        place_empty(f"Spawn_PLD_Grandstand_20_{gs:02d}", T.pos[i] + out * (d["e4"][i] + 4), yaw_for(-out), root); gs += 1
        j = T.wrap(i - 18)                                   # billboard in the braking zone
        place_empty(f"Spawn_PLD_Billboard_{bb % 4}_{bb:02d}", T.pos[j] + T.right[j] * sg * (L[side]["e3"][j] + 3), yaw_for(-T.right[j] * sg), root); bb += 1
    for i in range(0, n, 70):                                # marshal posts on the left verge
        if L["in_pit"][i]:
            continue
        place_empty(f"Spawn_PLD_MarshalPost_{mp:02d}", T.pos[i] - T.right[i] * (L["L"]["e3"][i] + 2.5), yaw_for(T.right[i]), root); mp += 1
    # trees, kept clear of every part of the circuit
    rng = np.random.default_rng(7)
    pts = np.array([[p.x, p.y] for p in T.pos])
    xs, ys = pts[:, 0], pts[:, 1]
    trees = 0
    for _ in range(4000):
        x = rng.uniform(xs.min() - 250, xs.max() + 250)
        y = rng.uniform(ys.min() - 250, ys.max() + 250)
        dmin = np.min(np.hypot(xs - x, ys - y))
        if 70 < dmin < 260:
            place_empty(f"Spawn_PLD_Tree_{trees:03d}", Vector((x, y, 0)), rng.uniform(0, 6.28), root, 0.5)
            trees += 1
        if trees >= 260:
            break


# --------------------------------------------------------------------------- data for Unity
def to_unity(v):
    return [round(-v.x, 3), round(v.z, 3), round(-v.y, 3)]


def write_json(T, L):
    os.makedirs(os.path.dirname(TRACK_JSON), exist_ok=True)
    n = T.n
    straight = np.abs(T.k) < 1 / 900.0
    zones, start = [], None
    for i in range(n + 1):
        on = straight[i % n]
        if on and start is None:
            start = i
        if (not on or i == n) and start is not None:
            if T.s[min(i, n)] - T.s[start] > 450:
                zones.append([round(float(T.s[start] + 120), 1), round(float(T.s[min(i, n)] - 80), 1)])
            start = None
    pb = L["pit_blend"]
    pit_path = [to_unity(T.pos[T.wrap(p)] + T.right[T.wrap(p)] * ((T.w_r[T.wrap(p)] + (PIT_LANE_IN - T.w_r[T.wrap(p)]) * pb[T.wrap(p)]) + 2.5))
                for p in range(-PIT_BEFORE, PIT_AFTER + 1)]
    data = {
        "name": NAME + " Circuit",
        "reference": "Silverstone centre line, TUM Racetrack Database (LGPL-3.0)",
        "length_m": round(float(T.length), 1),
        "laps_default": 12,
        "centerline": [to_unity(p) for p in T.pos],
        "width_left": [round(float(w), 2) for w in T.w_l],
        "width_right": [round(float(w), 2) for w in T.w_r],
        "distance": [round(float(s), 1) for s in T.s[:-1]],
        "sectors_m": [0.0, round(float(T.length / 3), 1), round(float(2 * T.length / 3), 1)],
        "xmode_zones_m": zones,
        "pit_lane": pit_path,
        "pit_speed_limit_kmh": 80,
        # flat float arrays for Unity's JsonUtility
        "centerline_xyz": [c for p in T.pos for c in to_unity(p)],
        "pit_lane_xyz": [c for p in pit_path for c in p],
        "xmode_zones_flat": [v for z in zones for v in z],
    }
    with open(TRACK_JSON, "w") as f:
        json.dump(data, f)
    return TRACK_JSON


def export(root):
    folder = os.path.join(FBX_DIR, "Environment")
    return export_fbx(os.path.join(folder, f"Track_{NAME}.fbx"), hierarchy(root))


def stats(root):
    return {"tris": sum(tri_count(o) for o in hierarchy(root) if o.type == "MESH"),
            "spawns": sum(1 for o in hierarchy(root) if o.name.startswith("Spawn_")),
            "sockets": sum(1 for o in hierarchy(root) if o.name.startswith("Socket_"))}
