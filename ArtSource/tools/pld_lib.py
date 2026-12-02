"""Pit Lane Dreams — shared helpers for procedural low-poly + pixel-texture assets.

Conventions
- Blender units = meters, Z up, vehicles/characters face -Y (exported to Unity +Z).
- Pixel textures are painted top-left origin (like an image editor) and sampled with Closest.
"""
import bpy, bmesh, math, os
import numpy as np
from mathutils import Vector, Matrix, Euler

TOOLS = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(TOOLS)
PROJECT = os.path.dirname(ART)
UNITY_ART = os.path.join(PROJECT, "Assets", "_Project", "Art")
TEX_DIR = os.path.join(UNITY_ART, "Textures")
FBX_DIR = os.path.join(UNITY_ART, "Models")
BLEND_DIR = os.path.join(ART, "blend")
PREVIEW_DIR = os.path.join(ART, "previews")
for _d in (TEX_DIR, FBX_DIR, BLEND_DIR, PREVIEW_DIR):
    os.makedirs(_d, exist_ok=True)

# --------------------------------------------------------------------------- teams
TEAMS = {  # muted, real-livery-like tones: deep base colour, off-white / metallic secondary, dark accent
    "Red":    dict(primary=(150, 34, 40),  secondary=(214, 210, 202), accent=(26, 26, 30),  number="1",  sponsor="DREAM", tag="DRM"),
    "Blue":   dict(primary=(34, 52, 96),   secondary=(176, 150, 86),  accent=(18, 20, 30),  number="7",  sponsor="NOVA", tag="NVA"),
    "Green":  dict(primary=(22, 82, 66),   secondary=(196, 200, 186), accent=(16, 30, 26),  number="12", sponsor="VERDE", tag="VRD"),
    "Yellow": dict(primary=(178, 146, 54), secondary=(34, 34, 38),    accent=(120, 36, 34), number="5",  sponsor="BOLT", tag="BLT"),
}


def shade(c, k):
    return tuple(int(max(0, min(255, v * k))) for v in c[:3])


# --------------------------------------------------------------------------- pixel canvas
FONT = {
    "0": "111101101101111", "1": "010110010010111", "2": "111001111100111", "3": "111001111001111",
    "4": "101101111001001", "5": "111100111001111", "6": "111100111101111", "7": "111001001010010",
    "8": "111101111101111", "9": "111101111001111",
    "A": "010101111101101", "B": "110101110101110", "C": "011100100100011", "D": "110101101101110",
    "E": "111100110100111", "F": "111100110100100", "G": "011100101101011", "H": "101101111101101",
    "I": "111010010010111", "K": "101101110101101", "L": "100100100100111", "M": "101111111101101",
    "N": "110101101101101", "O": "111101101101111", "P": "110101110100100", "R": "110101110101101",
    "S": "011100010001110", "T": "111010010010010", "U": "101101101101111", "V": "101101101101010",
    "W": "101101111111101", "X": "101101010101101", "Y": "101101010010010", "Z": "111001010100111",
    "J": "001001001101010", "Q": "111101101111001", ".": "000000000000010", "-": "000000111000000",
    "/": "001001010100100", "%": "101001010100101", ":": "000010000010000", "+": "000010111010000",
    "<": "001010100010001", ">": "100010001010100", "[": "110100100100110", "]": "011001001001011",
}


FONT7 = {
    "A": "01110100011000111111100011000110001", "B": "11110100011000111110100011000111110",
    "C": "01111100001000010000100001000001111", "D": "11110100011000110001100011000111110",
    "E": "11111100001000011110100001000011111", "F": "11111100001000011110100001000010000",
    "G": "01111100001000010011100011000101111", "H": "10001100011000111111100011000110001",
    "I": "11111001000010000100001000010011111", "K": "10001100101010011000101001001010001",
    "L": "10000100001000010000100001000011111", "M": "10001110111010110101100011000110001",
    "N": "10001110011010110011100011000110001", "O": "01110100011000110001100011000101110",
    "P": "11110100011000111110100001000010000", "R": "11110100011000111110101001001010001",
    "S": "01111100001000001110000010000111110", "T": "11111001000010000100001000010000100",
    "U": "10001100011000110001100011000101110", "V": "10001100011000110001100010101000100",
    "W": "10001100011000110101101011010101010", "X": "10001100010101000100010101000110001",
    "Y": "10001100010101000100001000010000100", "Z": "11111000010001000100010001000011111",
    "0": "01110100011001110101110011000101110", "1": "00100011000010000100001000010001110",
    "2": "01110100010000100010001000100011111", "3": "11110000010000101110000010000111110",
    "4": "00010001100101010010111110001000010", "5": "11111100001111000001000011000101110",
    "6": "00110010001000011110100011000101110", "7": "11111000010001000100010000100001000",
    "8": "01110100011000101110100011000101110", "9": "01110100011000101111000010001001100",
    ".": "00000000000000000000000000110001100", "-": "00000000000000011111000000000000000",
    "J": "00111000100001000010000101001001100", "Q": "01110100011000110001101011001001101",
    "/": "00001000100001000100010000100010000", "%": "11001110100001000100010000101110011",
    ":": "00000011000110000000011000110000000", "+": "00000001000010011111001000010000000",
    "<": "00010001000100010000010000010000010", ">": "01000001000001000001000100010001000",
    "[": "01110010000100001000010000100001110", "]": "01110000100001000010000100001001110",
}


def text_w(s, scale=1, font=5):
    if font == 7:
        return len(s) * 6 * scale - scale
    return len(s) * 4 * scale - scale


def _box_blur(a, r):
    """Separable box blur (float array, edge-clamped)."""
    if r <= 0:
        return a
    k = 2 * r + 1
    pad = np.pad(a, r, mode="edge")
    cs = np.cumsum(pad, axis=0)
    cs = np.vstack([np.zeros((1, cs.shape[1])), cs])
    v = (cs[k:] - cs[:-k]) / k
    cs = np.cumsum(v, axis=1)
    cs = np.hstack([np.zeros((cs.shape[0], 1)), cs])
    return (cs[:, k:] - cs[:, :-k]) / k


class Canvas:
    """Painter with a logical pixel grid (all coordinates) and an output resolution of res x logical.

    res > 1 gives finer, less blocky textures: discs and text are anti-aliased, glyphs get rounded corners,
    grit is per output pixel. aa=False keeps hard edges (used for livery role masks).
    """

    AA_DEFAULT = True

    def __init__(self, w, h, fill=(0, 0, 0), res=1, aa=None):
        self.R = res
        self.lw, self.lh = w, h
        self.w, self.h = w * res, h * res
        self.aa = Canvas.AA_DEFAULT if aa is None else aa
        self.px = np.zeros((self.h, self.w, 4), np.uint8)
        self.px[:, :, 3] = 255
        self.px[:, :, :3] = fill[:3]

    def _s(self, v):
        return int(round(v * self.R))

    def rect(self, x0, y0, x1, y1, c):
        X0, Y0, X1, Y1 = self._s(x0), self._s(y0), self._s(x1), self._s(y1)
        self.px[max(Y0, 0):min(Y1, self.h), max(X0, 0):min(X1, self.w), :3] = c[:3]

    def put(self, x, y, c, alpha=None):
        X, Y = self._s(int(x)), self._s(int(y))
        if 0 <= X < self.w and 0 <= Y < self.h:
            self.px[Y:Y + self.R, X:X + self.R, :3] = c[:3]
            if alpha is not None:
                self.px[Y:Y + self.R, X:X + self.R, 3] = alpha

    def _blend_mask(self, X0, Y0, alpha, c):
        h, w = alpha.shape
        x0c, y0c = max(0, -X0), max(0, -Y0)
        x1c, y1c = min(w, self.w - X0), min(h, self.h - Y0)
        if x1c <= x0c or y1c <= y0c:
            return
        a = alpha[y0c:y1c, x0c:x1c, None]
        reg = self.px[Y0 + y0c:Y0 + y1c, X0 + x0c:X0 + x1c, :3].astype(np.float32)
        self.px[Y0 + y0c:Y0 + y1c, X0 + x0c:X0 + x1c, :3] = (reg * (1 - a) + np.array(c[:3], np.float32) * a).astype(np.uint8)

    def disc(self, cx, cy, r, c, r_in=-1.0):
        R = self.R
        X0, Y0 = int((cx - r - 1) * R), int((cy - r - 1) * R)
        X1, Y1 = int((cx + r + 2) * R), int((cy + r + 2) * R)
        ys, xs = np.mgrid[Y0:Y1, X0:X1]
        d = np.hypot((xs + 0.5) / R - cx, (ys + 0.5) / R - cy)
        a = np.clip((r - d) * R + 0.5, 0, 1)
        if r_in >= 0:
            a *= np.clip((d - r_in) * R + 0.5, 0, 1)
        if not self.aa:
            a = (a >= 0.5).astype(np.float32)
        self._blend_mask(X0, Y0, a.astype(np.float32), c)

    def _glyph_mask(self, s, scale, font):
        fnt, gw, gh, adv = (FONT7, 5, 7, 6) if font == 7 else (FONT, 3, 5, 4)
        k = scale * self.R
        W = max(1, len(s) * adv * k)
        m = np.zeros((gh * k, W), np.float32)
        cx = 0
        for ch in s.upper():
            g = fnt.get(ch)
            if g:
                for i, bit in enumerate(g):
                    if bit == "1":
                        rx, ry = i % gw, i // gw
                        m[ry * k:(ry + 1) * k, cx + rx * k:cx + (rx + 1) * k] = 1.0
            cx += adv * k
        if self.aa and k >= 2:
            # round the blocky glyphs and anti-alias the edges
            pad = k
            mp = np.pad(m, pad)
            b = _box_blur(_box_blur(mp, max(1, int(k * 0.3))), max(1, int(k * 0.3)))
            m = np.clip((b - 0.5) * 3.0 + 0.5, 0, 1)[pad:-pad, pad:-pad]
        return m

    def text(self, x, y, s, c, scale=1, font=5, shadow=None):
        if shadow is not None:
            self.text(x + scale, y + scale, s, shadow, scale, font)
        m = self._glyph_mask(s, scale, font)
        self._blend_mask(self._s(x), self._s(y), m, c)

    def text_center(self, x0, y0, x1, y1, s, c, scale=1, font=5, shadow=None):
        tw, th = text_w(s, scale, font), (7 if font == 7 else 5) * scale
        self.text(x0 + (x1 - x0 - tw) // 2, y0 + (y1 - y0 - th) // 2, s, c, scale, font, shadow)

    def grit(self, x0, y0, x1, y1, amount=6, seed=0):
        X0, Y0, X1, Y1 = self._s(x0), self._s(y0), self._s(x1), self._s(y1)
        rng = np.random.default_rng(seed)
        amount = max(1, int(round(amount / (1.0 + 0.5 * (self.R - 1)))))
        reg = self.px[Y0:Y1, X0:X1, :3].astype(np.int16)
        n = rng.integers(-amount, amount + 1, size=reg.shape[:2])[..., None]
        self.px[Y0:Y1, X0:X1, :3] = np.clip(reg + n, 0, 255).astype(np.uint8)

    def save(self, path):
        img = bpy.data.images.new("__tmp_canvas", self.w, self.h, alpha=True)
        img.pixels.foreach_set((np.flipud(self.px).astype(np.float32) / 255.0).ravel())
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)
        return path


class Atlas:
    """Named pixel rects (x0, y0, x1, y1), top-left origin."""

    def __init__(self, w, h, rects):
        self.w, self.h, self.r = w, h, rects

    def uv(self, rect, inset=0.0):
        x0, y0, x1, y1 = self.r[rect] if isinstance(rect, str) else rect
        return ((x0 + inset) / self.w, 1 - (y1 - inset) / self.h,
                (x1 - inset) / self.w, 1 - (y0 + inset) / self.h)


# --------------------------------------------------------------------------- scene / objects
def collection(name, parent=None):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        (parent or bpy.context.scene.collection).children.link(c)
    return c


def clear_collection(name):
    c = bpy.data.collections.get(name)
    if c is None:
        return
    for ch in list(c.children):
        clear_collection(ch.name)
    for o in list(c.objects):
        data = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        if data is not None and data.users == 0:
            if isinstance(data, bpy.types.Mesh):
                bpy.data.meshes.remove(data)
            elif isinstance(data, bpy.types.Armature):
                bpy.data.armatures.remove(data)
    bpy.data.collections.remove(c)


_ACTIVE_COLL = [None]


def set_coll(c):
    _ACTIVE_COLL[0] = c


def link(ob):
    (_ACTIVE_COLL[0] or bpy.context.scene.collection).objects.link(ob)
    return ob


def mk_obj(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    return link(bpy.data.objects.new(name, me))


def empty(name, loc=(0, 0, 0), size=0.1, kind="PLAIN_AXES"):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_type = kind
    ob.empty_display_size = size
    ob.location = loc
    return link(ob)


BOX_F = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def box(name, center, size, rot=(0, 0, 0)):
    sx, sy, sz = [s / 2 for s in size]
    R = Euler([math.radians(a) for a in rot]).to_matrix()
    c = Vector(center)
    v = [R @ Vector(p) + c for p in ((-sx, -sy, -sz), (sx, -sy, -sz), (sx, sy, -sz), (-sx, sy, -sz),
                                     (-sx, -sy, sz), (sx, -sy, sz), (sx, sy, sz), (-sx, sy, sz))]
    return mk_obj(name, v, BOX_F)


def seg(name, p0, p1, s0, s1=None):
    """Tapered box from p0 to p1 with rectangular sections s0/s1 = (w, h)."""
    s1 = s1 or s0
    p0, p1 = Vector(p0), Vector(p1)
    d = (p1 - p0).normalized()
    ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((0, 1, 0))
    a = d.cross(ref).normalized()
    b = a.cross(d).normalized()

    def ring(p, s):
        hx, hy = s[0] / 2, s[1] / 2
        return [p + a * x + b * y for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]

    return mk_obj(name, ring(p0, s0) + ring(p1, s1), BOX_F)


def loft(name, secs, ch=0.35, cap=True):
    """Loft along Y. secs: (y, cx, half_width, z0, z1) -> chamfered 8-gon sections."""
    rings = []
    for y, cx, hw, z0, z1 in secs:
        c = min(hw, (z1 - z0) / 2) * ch
        pts = [(-hw + c, z0), (hw - c, z0), (hw, z0 + c), (hw, z1 - c),
               (hw - c, z1), (-hw + c, z1), (-hw, z1 - c), (-hw, z0 + c)]
        rings.append([(cx + x, y, z) for x, z in pts])
    n = 8
    v = [p for r in rings for p in r]
    f = []
    for i in range(len(rings) - 1):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            f.append((a, b, b + n, a + n))
    if cap:
        f.append(tuple(range(n)))
        f.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return mk_obj(name, v, f)


def loft2(name, secs, n=16, power=2.6, cap=True):
    """Smooth loft along Y with superellipse sections.

    secs: (y, cx, half_width_top, half_width_bottom, z0, z1). Bottom/top widths allow undercuts.
    """
    rings = []
    for y, cx, hwt, hwb, z0, z1 in secs:
        zc, hh = (z0 + z1) / 2, (z1 - z0) / 2
        ring = []
        for j in range(n):
            th = 2 * math.pi * j / n - math.pi / 2
            c, sn = math.cos(th), math.sin(th)
            x = math.copysign(abs(c) ** (2 / power), c)
            z = math.copysign(abs(sn) ** (2 / power), sn)
            hw = hwb + (hwt - hwb) * (z + 1) / 2
            ring.append((cx + x * hw, y, zc + z * hh))
        rings.append(ring)
    v = [p for r in rings for p in r]
    f = []
    for i in range(len(rings) - 1):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            f.append((a, b, b + n, a + n))
    if cap:
        f.append(tuple(range(n)))
        f.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return mk_obj(name, v, f)


AIRFOIL = [(0.0, 0.0), (0.04, 0.035), (0.25, 0.055), (0.6, 0.04), (1.0, 0.006),
           (1.0, -0.006), (0.6, -0.02), (0.25, -0.03), (0.04, -0.022)]


def loft_profile(name, stations, cap=True):
    """Symmetric loft along Y from authored half-profiles.

    stations: (y, [(x, z), ...]) — half-profile from the bottom centre (x=0) round the right side to the
    top centre (x=0). All stations need the same point count. Mirrored to a closed ring.
    """
    rings = []
    for y, half in stations:
        right = [(x, y, z) for x, z in half]
        left = [(-x, y, z) for x, z in reversed(half[1:-1])]
        rings.append(right + left)
    n = len(rings[0])
    v = [p for r in rings for p in r]
    f = []
    for i in range(len(rings) - 1):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            f.append((a, b, b + n, a + n))
    if cap:
        f.append(tuple(range(n)))
        f.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return mk_obj(name, v, f)


def wing(name, stations, profile=AIRFOIL, cap=True):
    """Airfoil element lofted along the span (X).

    stations: (x, y_le, z_le, chord, angle_deg) — positive angle lifts the trailing edge (downforce wing).
    """
    rings = []
    for x, yl, zl, ch, ang in stations:
        a = math.radians(ang)
        ca, sa = math.cos(a), math.sin(a)
        rings.append([(x, yl + ch * (c * ca - t * sa), zl + ch * (c * sa + t * ca)) for c, t in profile])
    n = len(profile)
    v = [p for r in rings for p in r]
    f = []
    for i in range(len(rings) - 1):
        for j in range(n):
            a, b = i * n + j, i * n + (j + 1) % n
            f.append((a, b, b + n, a + n))
    if cap:
        f.append(tuple(range(n)))
        f.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return mk_obj(name, v, f)


def plate(name, poly_yz, x, thick):
    """Convex polygon in the YZ plane extruded along X (endplates, fins, pylons)."""
    n = len(poly_yz)
    v = [(x - thick / 2, y, z) for y, z in poly_yz] + [(x + thick / 2, y, z) for y, z in poly_yz]
    f = [tuple(range(n)), tuple(range(n, 2 * n))]
    f += [(j, (j + 1) % n, n + (j + 1) % n, n + j) for j in range(n)]
    return mk_obj(name, v, f)


def plate_xy(name, poly_xy, z, thick):
    """Convex polygon in the XY plane extruded along Z (floors, diffuser)."""
    n = len(poly_xy)
    v = [(x, y, z - thick / 2) for x, y in poly_xy] + [(x, y, z + thick / 2) for x, y in poly_xy]
    f = [tuple(range(n)), tuple(range(n, 2 * n))]
    f += [(j, (j + 1) % n, n + (j + 1) % n, n + j) for j in range(n)]
    return mk_obj(name, v, f)


def cyl(name, center, r, depth, axis="Z", n=12, r2=None):
    r2 = r if r2 is None else r2
    v = []
    for z, rr in ((-depth / 2, r), (depth / 2, r2)):
        for i in range(n):
            a = 2 * math.pi * i / n
            v.append(Vector((rr * math.cos(a), rr * math.sin(a), z)))
    f = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    f += [tuple(range(n)), tuple(range(n, 2 * n))]
    R = {"Z": Matrix.Identity(3), "X": Euler((0, math.pi / 2, 0)).to_matrix(),
         "Y": Euler((-math.pi / 2, 0, 0)).to_matrix()}[axis]
    c = Vector(center)
    return mk_obj(name, [R @ p + c for p in v], f)


def sphere(name, center, r, seg=8, rings=6, scale=(1, 1, 1)):
    v, f = [], []
    v.append((0, 0, -1))
    for i in range(1, rings):
        th = math.pi * i / rings - math.pi / 2
        for j in range(seg):
            ph = 2 * math.pi * j / seg
            v.append((math.cos(th) * math.cos(ph), math.cos(th) * math.sin(ph), math.sin(th)))
    v.append((0, 0, 1))
    top = len(v) - 1
    for j in range(seg):
        f.append((0, 1 + (j + 1) % seg, 1 + j))
    for i in range(rings - 2):
        for j in range(seg):
            a = 1 + i * seg + j
            b = 1 + i * seg + (j + 1) % seg
            f.append((a, b, b + seg, a + seg))
    base = 1 + (rings - 2) * seg
    for j in range(seg):
        f.append((base + j, base + (j + 1) % seg, top))
    c = Vector(center)
    return mk_obj(name, [Vector((p[0] * r * scale[0], p[1] * r * scale[1], p[2] * r * scale[2])) + c for p in v], f)


# --------------------------------------------------------------------------- UVs
def face_key(n, side_bias=1.0):
    ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
    if ax >= ay and ax * side_bias >= az:
        return "side"
    if az >= ax and az >= ay:
        return "top" if n.z > 0 else "bottom"
    if ax >= ay:
        return "side"
    return "front" if n.y < 0 else "back"


def uv_map(ob, atlas, regions, bounds=None, side_bias=1.0):
    """Box-project each face into an atlas rect chosen by its dominant normal.

    regions: key -> ("proj"|"solid", rect). Keys: top, bottom, side, side_l, front, back, default.
    side_l (optional) is used for -X faces so text on the left flank is not mirrored.
    """
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.normal_update()
    uvl = bm.loops.layers.uv.verify()
    if bounds is None:
        cs = [v.co for v in bm.verts]
        mn = Vector((min(c.x for c in cs), min(c.y for c in cs), min(c.z for c in cs)))
        mx = Vector((max(c.x for c in cs), max(c.y for c in cs), max(c.z for c in cs)))
    else:
        mn, mx = Vector(bounds[0]), Vector(bounds[1])
    sz = Vector([max(s, 1e-6) for s in (mx - mn)])
    for f in bm.faces:
        k = face_key(f.normal, side_bias)
        mirror = False
        if k == "side" and f.normal.x < 0:
            if "side_l" in regions:
                k = "side_l"
            else:
                mirror = True
        mode, rect = regions.get(k) or regions.get("side" if k == "side_l" else k) or regions["default"]
        u0, v0, u1, v1 = atlas.uv(rect, 0.5 if mode == "solid" else 0.0)
        for l in f.loops:
            co = l.vert.co
            if mode == "solid":
                s = t = 0.5
            elif mode == "projx":          # u across span, v along chord (readable from the front)
                s = (co.x - mn.x) / sz.x
                t = (co.y - mn.y) / sz.y
            elif mode == "projx_rear":     # readable from behind
                s = 1 - (co.x - mn.x) / sz.x
                t = 1 - (co.y - mn.y) / sz.y
            elif k in ("side", "side_l"):
                s = (co.y - mn.y) / sz.y
                t = (co.z - mn.z) / sz.z
                if k == "side_l":
                    s = 1 - s
                if mirror:
                    s = 1 - s
            elif k in ("top", "bottom"):
                s = (co.y - mn.y) / sz.y
                t = (co.x - mn.x) / sz.x
            else:
                s = (co.x - mn.x) / sz.x
                t = (co.z - mn.z) / sz.z
                if k == "back":
                    s = 1 - s
            s, t = min(max(s, 0), 1), min(max(t, 0), 1)
            l[uvl].uv = (u0 + (u1 - u0) * s, v0 + (v1 - v0) * t)
    bm.to_mesh(me)
    bm.free()
    return ob


def solid(ob, atlas, rect):
    return uv_map(ob, atlas, {"default": ("solid", rect)})


# --------------------------------------------------------------------------- materials
def make_mat(name, tex_path):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tn = next((n for n in nt.nodes if n.type == "TEX_IMAGE"), None) or nt.nodes.new("ShaderNodeTexImage")
    tn.image = bpy.data.images.load(tex_path, check_existing=True)
    tn.image.reload()
    tn.interpolation = "Closest"
    tn.location = (-400, 200)
    nt.links.new(tn.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.8
    for key in ("Specular IOR Level", "Specular"):
        if key in bsdf.inputs:
            bsdf.inputs[key].default_value = 0.15
            break
    return m


def flat_mat(name, rgb, rough=0.9, emit=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    col = (*[(c / 255) ** 2.2 for c in rgb], 1)
    bsdf.inputs["Base Color"].default_value = col
    bsdf.inputs["Roughness"].default_value = rough
    if emit:
        key = "Emission Color" if "Emission Color" in bsdf.inputs else "Emission"
        bsdf.inputs[key].default_value = col
        bsdf.inputs["Emission Strength"].default_value = emit
    return m


def set_mat(ob, mat):
    ob.data.materials.clear()
    ob.data.materials.append(mat)
    return ob


def join(objs, name):
    objs = [o for o in objs if o]
    vl = bpy.context.view_layer
    for o in list(bpy.context.selected_objects):
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    vl.objects.active = objs[0]
    bpy.ops.object.join()
    ob = vl.objects.active
    ob.name = name
    ob.data.name = name
    return ob


def set_origin(ob, point):
    """Move object origin to world `point` without moving the geometry."""
    p = Vector(point)
    ob.data.transform(Matrix.Translation(-(p - ob.location)))
    ob.location = p


def parent(child, par):
    bpy.context.view_layer.update()
    mw = child.matrix_world.copy()
    child.parent = par
    child.matrix_world = mw


def vgroup_all(ob, name):
    vg = ob.vertex_groups.new(name=name)
    vg.add(list(range(len(ob.data.vertices))), 1.0, "REPLACE")


# --------------------------------------------------------------------------- export
def select_only(objs):
    vl = bpy.context.view_layer
    for o in list(bpy.context.selected_objects):
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    vl.objects.active = objs[0]


def hierarchy(root):
    out = [root]
    for c in root.children:
        out += hierarchy(c)
    return out


def export_fbx(path, objs, anim=False, bake_space=True):
    tmp = []
    for o in objs:
        if o.type == "MESH" and not any(m.type == "TRIANGULATE" for m in o.modifiers):
            m = o.modifiers.new("__tri", "TRIANGULATE")
            m.quad_method = "BEAUTY"
            tmp.append((o, m))
    select_only(objs)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z", axis_up="Y", bake_space_transform=bake_space,
        object_types={"MESH", "ARMATURE", "EMPTY"}, use_mesh_modifiers=True,
        mesh_smooth_type="FACE", add_leaf_bones=False, primary_bone_axis="Y", secondary_bone_axis="X",
        bake_anim=anim, bake_anim_use_all_actions=anim, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        path_mode="AUTO", embed_textures=False)
    for o, m in tmp:
        o.modifiers.remove(m)
    return path


def tri_count(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)
