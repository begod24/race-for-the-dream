"""Pixel textures for Pit Lane Dreams. All painted procedurally so team colours can be regenerated."""
import os
import numpy as np
from pld_lib import Canvas, Atlas, TEAMS, TEX_DIR, shade

CARBON = (30, 30, 34)
CARBON2 = (44, 44, 50)
DARK = (14, 14, 18)
METAL = (176, 178, 186)
MIDGREY = (110, 112, 120)
DARKGREY = (62, 64, 70)
YELLOW = (240, 200, 30)
ORANGE = (238, 122, 22)
VISOR = (34, 46, 86)
VISOR_HI = (120, 150, 205)
TYRE = (32, 32, 35)

# ============================================================================ CAR (512x512)
# Car UV bounds shared by all body parts so the livery flows across pieces.
CAR_BOUNDS = ((-0.95, -2.95, 0.0), (0.95, 2.5, 1.05))
CAR_SW = ["primary", "secondary", "accent", "carbon", "darkgrey", "midgrey", "metal", "yellow",
          "cockpit", "visor", "primary_dark", "rearlight", "orange", "tyre", "white", "blue",
          "secondary_dark", "primary_light", "exhaust", "gold"]
CAR_RECTS = {name: (i * 16, 0, i * 16 + 16, 16) for i, name in enumerate(CAR_SW)}
CAR_RECTS.update({
    "carbon_weave": (0, 16, 32, 48), "helmet": (32, 16, 96, 48), "visor_tex": (96, 16, 128, 48),
    "suit": (128, 16, 160, 48), "fw_flap": (160, 16, 416, 32), "fw_flap2": (160, 32, 416, 48),
    "rw_flap": (416, 16, 512, 32), "rw_flap2": (416, 32, 512, 48),
    "side": (0, 48, 512, 176), "side_l": (0, 176, 512, 304), "top": (0, 304, 512, 400),
    "fw_top": (0, 400, 256, 448), "rw_top": (256, 400, 512, 448),
    "endplate_f": (0, 448, 96, 512), "endplate_r": (96, 448, 160, 512),
    "rw_beam": (160, 448, 352, 464), "pod_intake": (160, 464, 224, 512), "airbox_front": (224, 464, 272, 512),
})
CAR_ATLAS = Atlas(512, 512, CAR_RECTS)
SIDE_H, TOP_H = 128, 96

# Livery swoosh: upper edge of the secondary-coloured lower body, (world y, world z) keypoints.
SWOOSH = [(-2.95, 0.21), (-2.4, 0.27), (-1.9, 0.33), (-1.4, 0.31), (-1.0, 0.28), (-0.65, 0.30),
          (-0.2, 0.34), (0.3, 0.34), (0.8, 0.30), (1.2, 0.26), (1.6, 0.24), (2.5, 0.24)]


PATTERNS = {   # flank livery patterns: (upper edge of the lower band, lower band fill)
    "Swoosh": (SWOOSH, "dark"),
    "Line": ([(-2.95, 0.30), (2.5, 0.30)], "secondary"),
    "Rise": ([(-2.95, 0.20), (-0.6, 0.28), (0.6, 0.40), (2.5, 0.50)], "dark"),
}

# Output resolution multiplier per texture (logical layout stays the same; >1 = finer, anti-aliased detail).
RES = {"car": 2, "tyres": 2, "mechanic": 2, "props": 2, "garage": 2, "trackside": 2}

# Livery export mode: None = bake team text into the texture; "layout" = record text / sticker slots instead.
LIV = {"mode": None, "slots": [], "stickers": [], "pattern": "Swoosh", "R": 1}
NEUTRAL = dict(primary=(255, 255, 255), secondary=(255, 255, 255), accent=(255, 255, 255), number="", sponsor="", tag="")
ROLE_IDS = dict(primary=(255, 0, 0), secondary=(0, 255, 0), accent=(0, 0, 255), number="", sponsor="", tag="")


def dyn_text(c, sid, rect, kind, t, role, scale, font, shadow=None):
    """Team-dependent text: baked in preview textures, exported as a slot for runtime liveries."""
    x0, y0, x1, y1 = [int(v) for v in rect]
    if LIV["mode"] is None:
        c.text_center(x0, y0, x1, y1, t[kind], t[role], scale, font, t[shadow] if shadow else None)
    elif not any(sl["id"] == sid for sl in LIV["slots"]):
        R = c.R     # slots are exported in output pixels
        LIV["slots"].append(dict(id=sid, kind=kind, rect=[x0 * R, y0 * R, x1 * R, y1 * R], color=role,
                                 shadow=shadow or "", font=font, scale=scale * R))


def sticker_slot(sid, rect):
    R = LIV["R"]
    x0, y0, x1, y1 = [int(v) * R for v in rect]
    if LIV["mode"] is not None and not any(sl["id"] == sid for sl in LIV["stickers"]):
        LIV["stickers"].append(dict(id=sid, rect=[x0, y0, x1, y1]))


def _interp(pts, y):
    if y <= pts[0][0]:
        return pts[0][1]
    for (y0, z0), (y1, z1) in zip(pts, pts[1:]):
        if y <= y1:
            return z0 + (z1 - z0) * (y - y0) / (y1 - y0)
    return pts[-1][1]


def _col(y):
    (_, y0, _), (_, y1, _) = CAR_BOUNDS
    return int((y - y0) / (y1 - y0) * 512)


def _y_of(col):
    (_, y0, _), (_, y1, _) = CAR_BOUNDS
    return y0 + (col + 0.5) / 512 * (y1 - y0)


def _light(c, x0, y0, x1, y1, z_of_row):
    """Bake soft top-to-bottom lighting (smooth gradient, no dithering) into a logical rect."""
    R = c.R
    for Y in range(y0 * R, y1 * R):
        z = z_of_row((Y + 0.5) / R - 0.5)
        k = 0.92 + 0.14 * min(1.0, max(0.0, (z - 0.15) / 0.5))
        c.px[Y, x0 * R:x1 * R, :3] = np.clip(c.px[Y, x0 * R:x1 * R, :3].astype(np.float32) * k, 0, 255).astype(np.uint8)


def _paint_side(c, t, top, mirror, side_tag):
    """Flank livery, columns run nose->tail (mirror=True: left flank, text stays readable)."""
    P, S, A = t["primary"], t["secondary"], t["accent"]
    PD, SD = shade(P, 0.6), shade(S, 0.78)
    LOWER = (36, 36, 40)

    def row(z):
        return top + int(round((1 - z / 1.05) * SIDE_H))

    def z_of(r):
        return (1 - (r - top + 0.5) / SIDE_H) * 1.05

    def X(x, w=0):
        return x if not mirror else 512 - x - w

    c.rect(0, top, 512, top + SIDE_H, P)
    c.grit(0, top, 512, top + SIDE_H, 2, seed=11 + mirror)
    # lower body in secondary colour up to the swoosh, double pinstripe above it
    curve, fill = PATTERNS[LIV["pattern"]]
    lower = LOWER if fill == "dark" else S
    R = c.R
    bottom = row(0.12) * R
    for xo in range(512 * R):                  # per output column: smooth sweep, no stair-steps
        col = (xo + 0.5) / R - 0.5
        y = _y_of(col if not mirror else 511 - col)
        zt = _interp(curve, y)
        yo = int(round((top + (1 - zt / 1.05) * SIDE_H) * R))
        c.px[yo:bottom, xo, :3] = lower[:3]
        c.px[max(0, yo - R):yo, xo, :3] = S[:3]
        c.px[max(0, yo - 3 * R):max(0, yo - 2 * R), xo, :3] = A[:3]
    # carbon floor edge with weave
    for r in range(row(0.12), top + SIDE_H):
        for col in range(512):
            c.put(col, r, CARBON2 if ((col // 2) + (r // 2)) % 2 else CARBON)
    c.rect(0, row(0.12) - 1, 512, row(0.12), PD)
    # panel lines (nose joint, cockpit rim, engine cover seam, sidepod top)
    for y, z0, z1 in ((-1.55, 0.14, 0.46), (0.55, 0.50, 0.63), (1.70, 0.16, 0.40)):
        c.rect(X(_col(y), 1), row(z1), X(_col(y), 1) + 1, row(z0), PD)
    c.rect(X(_col(-0.60), _col(0.9) - _col(-0.60)), row(0.59), X(_col(-0.60), _col(0.9) - _col(-0.60)) + _col(0.9) - _col(-0.60), row(0.59) + 1, PD)
    c.rect(0, row(0.655), 512, row(0.655) + 1, shade(P, 1.12))
    # race number on the nose
    nx, nz = _col(-2.15), row(0.40)
    cx = X(nx) + 0.5
    c.disc(cx, nz, 9.5, S)
    c.disc(cx, nz, 8.5, (32, 32, 36))
    dyn_text(c, f"number_nose_{side_tag}", (int(cx) - 9, nz - 9, int(cx) + 10, nz + 10), "number", t, "secondary",
             2 if len(t["number"]) <= 1 else 1, 5 if len(t["number"]) <= 1 else 7)
    # main sponsor on the sidepod (sits in the secondary area, drop shadow in accent)
    bw = _col(0.75) - _col(-0.45)
    bx = X(_col(-0.45), bw)
    dyn_text(c, f"name_side_{side_tag}", (bx, row(0.56), bx + bw, row(0.38)), "sponsor", t, "secondary", 2, 7, "accent")
    # team badge and small decals by the cockpit
    dx = X(_col(-1.40), 34)
    dyn_text(c, f"tag_side_{side_tag}", (dx, row(0.50), dx + 34, row(0.41)), "tag", t, "secondary", 1, 7)
    ex = X(_col(-1.05), 24)
    c.text(ex, row(0.56), "RACING", S, 1, font=5)
    # engine cover: big number plate on the airbox flank
    ax = X(_col(0.02), 34)
    dyn_text(c, f"number_cover_{side_tag}", (ax, row(0.94), ax + 34, row(0.72)), "number", t, "secondary", 2, 7, "accent")
    # sticker slots (32x16 px): nose, engine cover, rear of the sidepod
    for nm, y, z in (("nose", -1.90, 0.43), ("cover", 0.85, 0.62), ("pod", 0.78, 0.36)):
        sticker_slot(f"st_{nm}_{side_tag}", (X(_col(y), 32), row(z), X(_col(y), 32) + 32, row(z) + 16))
    _light(c, 0, top, 512, row(0.12), z_of)


def car_texture(team, path=None):
    t = TEAMS[team] if isinstance(team, str) else team
    P, S, A = t["primary"], t["secondary"], t["accent"]
    PD = shade(P, 0.6)
    c = Canvas(512, 512, P, res=RES["car"])
    LIV["R"] = c.R
    sw = {"primary": P, "secondary": S, "accent": A, "carbon": CARBON, "darkgrey": DARKGREY,
          "midgrey": MIDGREY, "metal": METAL, "yellow": YELLOW, "cockpit": DARK, "visor": VISOR,
          "primary_dark": PD, "rearlight": (255, 40, 30), "orange": ORANGE, "tyre": TYRE,
          "white": (248, 248, 248), "blue": (60, 120, 220), "secondary_dark": shade(S, 0.75),
          "primary_light": shade(P, 1.2), "exhaust": (70, 60, 56), "gold": (214, 170, 60)}
    for name, col in sw.items():
        c.rect(*CAR_RECTS[name], col)
    x0, y0, x1, y1 = CAR_RECTS["carbon_weave"]
    for y in range(y0, y1):
        for x in range(x0, x1):
            c.put(x, y, CARBON2 if ((x // 2) + (y // 2)) % 2 else CARBON)

    _paint_side(c, t, 48, False, "R")
    _paint_side(c, t, 176, True, "L")

    # ---- top view: columns = nose->tail, rows: x=+0.95 at top .. x=-0.95 at bottom (centre row 352)
    top = 304

    def trow(x):
        return top + int(round((1 - (x + 0.95) / 1.9) * TOP_H))

    c.rect(0, top, 512, top + TOP_H, P)
    c.grit(0, top, 512, top + TOP_H, 3, seed=3)
    for col in range(512):  # nose stripe in the secondary colour
        y = _y_of(col)
        if y < -1.10:
            hw = 0.022                      # thin parallel stripe
            c.rect(col, trow(hw), col + 1, trow(-hw), S)
            c.put(col, trow(hw) - 1, A)
            c.put(col, trow(-hw), A)
    for off in (0.035, -0.035):  # twin pinstripes along the engine cover
        c.rect(_col(0.45), trow(off), _col(2.3), trow(off) + 1, S)
    c.rect(_col(-1.00), trow(0.21), _col(-0.36), trow(-0.21), DARK)  # cockpit
    c.disc(_col(-2.10) + 0.5, trow(0) + 0.5, 7.5, (32, 32, 36))
    dyn_text(c, "number_top", (_col(-2.10) - 7, trow(0) - 7, _col(-2.10) + 8, trow(0) + 8), "number", t, "secondary", 1, 7)
    for y in (-1.50, 0.55, 1.70):
        c.rect(_col(y), trow(0.4), _col(y) + 1, trow(-0.4), PD)
    # sidepod tops: secondary sweep continuing from the flanks
    for col in range(_col(-0.6), _col(1.3)):
        k = (_y_of(col) + 0.6) / 1.9
        for sgn in (1, -1):
            x_in, x_out = sgn * (0.40 + 0.05 * k), sgn * 0.74
            r0, r1 = sorted((trow(x_in), trow(x_out)))
            c.rect(col, r0, col + 1, r1, P)
    for sgn in (1, -1):  # cooling louvres on the sidepod shoulders
        for i in range(6):
            r = trow(sgn * (0.32 + i * 0.022))
            c.rect(_col(0.05), r, _col(0.55), r + 1, DARK)

    # ---- front wing main plane (u = span -0.9..0.9, v = chord, leading edge at the bottom rows)
    fx0, fy0, fx1, fy1 = CAR_RECTS["fw_top"]
    c.rect(fx0, fy0, fx1, fy1, P)
    c.rect(fx0, fy1 - 3, fx1, fy1, S)
    c.rect(fx0, fy1 - 5, fx1, fy1 - 3, A)
    c.rect(fx0 + 108, fy0, fx0 + 148, fy1, CARBON)
    dyn_text(c, "name_fw_L", (fx0, fy0 + 4, fx0 + 104, fy1 - 6), "sponsor", t, "secondary", 1, 7, "accent")
    dyn_text(c, "name_fw_R", (fx0 + 152, fy0 + 4, fx1, fy1 - 6), "sponsor", t, "secondary", 1, 7, "accent")
    # flaps
    x0, y0, x1, y1 = CAR_RECTS["fw_flap"]
    c.rect(x0, y0, x1, y1, CARBON2); c.rect(x0, y0, x1, y0 + 2, P); c.rect(x0 + 112, y0, x0 + 144, y1, CARBON)
    x0, y0, x1, y1 = CAR_RECTS["fw_flap2"]
    c.rect(x0, y0, x1, y1, P); c.rect(x0, y0, x1, y0 + 1, S); c.rect(x0 + 112, y0, x0 + 144, y1, CARBON)

    # ---- rear wing top (readable from behind)
    x0, y0, x1, y1 = CAR_RECTS["rw_top"]
    c.rect(x0, y0, x1, y1, (34, 34, 38))
    c.rect(x0, y0, x1, y0 + 3, P); c.rect(x0, y1 - 3, x1, y1, P)
    dyn_text(c, "name_rw", (x0, y0 + 3, x1, y1 - 3), "sponsor", t, "secondary", 3, 7)
    x0, y0, x1, y1 = CAR_RECTS["rw_flap"]
    c.rect(x0, y0, x1, y1, P); c.rect(x0, y1 - 3, x1, y1, A)
    c.text_center(x0, y0, x1, y1 - 3, "PLD", S, 1, font=7)
    x0, y0, x1, y1 = CAR_RECTS["rw_flap2"]
    c.rect(x0, y0, x1, y1, P); c.rect(x0, y1 - 1, x1, y1, S)
    x0, y0, x1, y1 = CAR_RECTS["rw_beam"]
    for y in range(y0, y1):
        for x in range(x0, x1):
            c.put(x, y, CARBON2 if ((x // 2) + (y // 2)) % 2 else CARBON)

    # ---- front endplate (u = nose->tail, v = up)
    x0, y0, x1, y1 = CAR_RECTS["endplate_f"]
    c.rect(x0, y0, x1, y1, P)
    for x in range(x0, x1):          # diagonal secondary band
        k = (x - x0) / (x1 - x0)
        r = int(y1 - 14 - k * 26)
        c.rect(x, r - 2, x + 1, r, S)
        c.put(x, r, A)
    c.rect(x0, y1 - 8, x1, y1, CARBON)
    c.text(x0 + 6, y0 + 8, "PLD", S, 1, font=7)
    sticker_slot("st_endplate_f", (x0 + 56, y1 - 28, x0 + 88, y1 - 12))
    c.rect(x0, y0, x0 + 2, y1, PD)

    # ---- rear endplate
    x0, y0, x1, y1 = CAR_RECTS["endplate_r"]
    c.rect(x0, y0, x1, y1, P)
    c.rect(x0, y0 + 8, x1, y0 + 20, (34, 34, 38))
    c.rect(x0, y0 + 20, x1, y0 + 21, S)
    dyn_text(c, "name_ep_r", (x0, y0 + 8, x1, y0 + 20), "sponsor", t, "secondary", 1, 5)
    dyn_text(c, "number_ep_r", (x0, y0 + 24, x1, y1 - 12), "number", t, "secondary", 2, 7)
    for i in range(4):               # louvres
        c.rect(x0 + 4 + i * 5, y0 + 1, x0 + 6 + i * 5, y0 + 7, CARBON)
    c.rect(x0, y1 - 8, x1, y1, CARBON)
    c.rect(x1 - 3, y0 + 18, x1 - 1, y1 - 14, (255, 40, 30))

    # ---- sidepod intake (dark mouth with lip) and airbox front
    x0, y0, x1, y1 = CAR_RECTS["pod_intake"]
    c.rect(x0, y0, x1, y1, DARK)
    for y in range(y0 + 4, y1 - 4, 4):
        c.rect(x0 + 4, y, x1 - 4, y + 1, (40, 40, 46))
    x0, y0, x1, y1 = CAR_RECTS["airbox_front"]
    c.rect(x0, y0, x1, y1, P)
    c.disc((x0 + x1) / 2, (y0 + y1) / 2 + 2, 15, DARK)
    c.disc((x0 + x1) / 2, (y0 + y1) / 2 + 2, 15, PD, 13.5)

    # ---- helmet wrap / visor / suit
    x0, y0, x1, y1 = CAR_RECTS["helmet"]
    c.rect(x0, y0, x1, y0 + 14, P)
    c.rect(x0, y0 + 14, x1, y0 + 19, S)
    c.rect(x0, y0 + 19, x1, y0 + 20, A)
    c.rect(x0, y0 + 20, x1, y1, shade(P, 0.75))
    for i in range(0, 64, 8):
        c.rect(x0 + i, y0 + 4, x0 + i + 4, y0 + 6, S)
    x0, y0, x1, y1 = CAR_RECTS["visor_tex"]
    c.rect(x0, y0, x1, y1, VISOR)
    for i in range(10):
        c.put(x0 + 4 + i * 2, y0 + 6 + i, VISOR_HI)
        c.put(x0 + 5 + i * 2, y0 + 6 + i, VISOR_HI)
    x0, y0, x1, y1 = CAR_RECTS["suit"]
    c.rect(x0, y0, x1, y1, P)
    c.rect(x0, y0 + 12, x1, y0 + 15, S)
    return c.save(path or os.path.join(TEX_DIR, f"T_Car_{team}.png"))


# ============================================================================ TYRES (256x64)
COMPOUNDS = [("Soft", (222, 32, 32)), ("Medium", (246, 202, 30)), ("Hard", (236, 236, 236)),
             ("Inter", (40, 182, 62)), ("Wet", (40, 112, 222))]
TYRE_RECTS = {f"disc_{n}": (i * 48, 0, i * 48 + 48, 48) for i, (n, _) in enumerate(COMPOUNDS)}
TYRE_RECTS.update({"tread": (0, 48, 256, 64), "nut_red": (240, 0, 248, 8), "nut_blue": (248, 0, 256, 8),
                   "metal": (240, 8, 248, 16), "black": (248, 8, 256, 16), "rim_dark": (240, 16, 248, 24)})
TYRE_ATLAS = Atlas(256, 64, TYRE_RECTS)
DISC_R = 22.0  # px radius that the tyre's sidewall edge (0.9 r) maps to


def tyre_texture():
    import math
    c = Canvas(256, 64, TYRE, res=RES["tyres"])
    for i, (name, col) in enumerate(COMPOUNDS):
        cx, cy = i * 48 + 24, 24
        c.disc(cx, cy, 24, TYRE)
        c.disc(cx, cy, 20.2, col, 18.2)                                  # compound band
        for y in range(48):                                              # "lettering" dashes
            for x in range(i * 48, i * 48 + 48):
                dx, dy = x + 0.5 - cx, y + 0.5 - cy
                d = math.hypot(dx, dy)
                ang = (math.degrees(math.atan2(dy, dx)) + 360) % 360
                if 16.3 < d <= 17.5 and ((25 < ang < 75) or (205 < ang < 255)) and int(ang / 3.5) % 2 == 0:
                    c.put(x, y, (205, 205, 210))
                if 3.5 < d <= 14.5:                                      # rim spokes
                    spoke = (ang % 36) < 8
                    c.put(x, y, (78, 80, 88) if spoke else (24, 24, 28))
        c.disc(cx, cy, 15.8, (96, 98, 106), 14.5)                       # rim lip
        c.disc(cx, cy, 3.5, (40, 40, 44))
        c.disc(cx, cy, 2.0, (220, 30, 30))
    c.rect(0, 48, 256, 64, TYRE)
    c.grit(0, 48, 256, 64, 4, seed=8)
    for r in (51, 55, 59):
        c.rect(0, r, 256, r + 1, (16, 16, 18))
        c.rect(0, r + 1, 256, r + 2, (46, 46, 50))
    for name, col in (("nut_red", (220, 30, 30)), ("nut_blue", (40, 100, 220)), ("metal", METAL),
                      ("black", (20, 20, 22)), ("rim_dark", (52, 54, 60))):
        c.rect(*TYRE_RECTS[name], col)
    return c.save(os.path.join(TEX_DIR, "T_Tyres.png"))


# ============================================================================ MECHANIC (64x64)
MECH_SW = ["primary", "secondary", "black", "visor", "skin", "darkgrey", "primary_dark", "metal"]
MECH_RECTS = {n: (i * 8, 0, i * 8 + 8, 8) for i, n in enumerate(MECH_SW)}
MECH_RECTS.update({
    "torso_front": (0, 8, 16, 32), "torso_back": (16, 8, 32, 32), "torso_side": (32, 8, 40, 32),
    "helmet": (40, 8, 56, 24), "helmet_front": (40, 24, 56, 40),
    "upper_leg": (0, 32, 16, 44), "lower_leg": (0, 44, 16, 56),
    "arm": (16, 32, 32, 48), "pelvis": (32, 32, 48, 48),
})
MECH_ATLAS = Atlas(64, 64, MECH_RECTS)


def mechanic_texture(team, path=None):
    t = TEAMS[team] if isinstance(team, str) else team
    P, S, A = t["primary"], t["secondary"], t["accent"]
    PD = shade(P, 0.7)
    BLACK = (28, 28, 30)
    c = Canvas(64, 64, P, res=RES["mechanic"])
    LIV["R"] = c.R
    for n, col in {"primary": P, "secondary": S, "black": BLACK, "visor": VISOR, "skin": (215, 165, 125),
                   "darkgrey": DARKGREY, "primary_dark": PD, "metal": (150, 152, 160)}.items():
        c.rect(*MECH_RECTS[n], col)
    # torso front: side panels, collar, zip, chest logo, belt
    c.grit(0, 8, 40, 32, 6, seed=1)
    c.rect(0, 8, 2, 32, S); c.rect(14, 8, 16, 32, S)
    c.rect(0, 8, 16, 10, BLACK)
    c.rect(7, 10, 8, 29, PD)
    dyn_text(c, "tag_chest", (1, 12, 15, 19), "tag", t, "secondary", 1, 5)
    c.rect(0, 29, 16, 32, BLACK)
    c.rect(7, 29, 9, 32, (150, 152, 160))
    # torso back: big number
    c.rect(16, 8, 32, 10, BLACK)
    dyn_text(c, "number_back", (16, 10, 32, 28), "number", t, "secondary", 2 if len(t["number"]) <= 1 else 1, 5)
    c.rect(16, 29, 32, 32, BLACK)
    # torso side stripe
    c.rect(35, 8, 37, 32, S); c.rect(32, 29, 40, 32, BLACK)
    # helmet
    c.rect(40, 8, 56, 24, P); c.rect(40, 14, 56, 16, S); c.rect(40, 21, 56, 24, PD)
    c.rect(40, 24, 56, 40, P)
    c.rect(41, 26, 55, 34, VISOR)
    c.put(43, 27, VISOR_HI); c.put(44, 27, VISOR_HI); c.put(43, 28, VISOR_HI)
    c.rect(40, 37, 56, 40, PD)
    # legs
    c.rect(0, 32, 16, 56, P); c.grit(0, 32, 16, 56, 6, seed=2)
    c.rect(7, 32, 9, 56, S)
    c.rect(0, 44, 16, 47, DARKGREY)
    # arms
    c.rect(16, 32, 32, 48, P); c.grit(16, 32, 32, 48, 6, seed=3)
    c.rect(16, 38, 32, 40, S)
    c.rect(16, 45, 32, 48, PD)
    # pelvis
    c.rect(32, 32, 48, 48, P); c.rect(32, 32, 48, 35, BLACK); c.rect(39, 32, 41, 35, (150, 152, 160))
    return c.save(path or os.path.join(TEX_DIR, f"T_Mechanic_{team}.png"))


# ============================================================================ PROPS (128x128)
PROP_SW = ["metal", "darkmetal", "rubber", "yellow", "orange", "red", "green", "blue", "white", "primary",
           "lit_red", "lit_amber", "lit_green", "screen", "grey", "chrome"]
PROP_RECTS = {n: (i * 8, 0, i * 8 + 8, 8) for i, n in enumerate(PROP_SW)}
PROP_RECTS.update({
    "hazard": (0, 8, 32, 24), "drawers": (32, 8, 64, 40), "blanket": (64, 8, 96, 40),
    "screen_tex": (96, 8, 128, 32), "lollipop": (0, 24, 32, 56), "gantry": (32, 40, 64, 56),
    "fuel": (64, 40, 96, 72), "bottle": (96, 32, 128, 64), "plate": (0, 56, 32, 72),
    "blanket_side": (32, 56, 64, 72),
})
BLANKET_COMPOUNDS = [("Soft", "S", (222, 32, 32)), ("Medium", "M", (246, 202, 30)), ("Hard", "H", (236, 236, 236))]
for _i, (_n, _l, _c) in enumerate(BLANKET_COMPOUNDS):
    PROP_RECTS[f"blanket_{_n}"] = (_i * 32, 72, _i * 32 + 32, 104)
    PROP_RECTS[f"blanket_side_{_n}"] = (_i * 32, 104, _i * 32 + 32, 120)
PROP_ATLAS = Atlas(128, 128, PROP_RECTS)


def props_texture(team="Red", path=None):
    t = TEAMS[team] if isinstance(team, str) else team
    P, S = t["primary"], t["secondary"]
    BLACK = (24, 24, 26)
    c = Canvas(128, 128, DARKGREY, res=RES["props"])
    LIV["R"] = c.R
    for n, col in {"metal": METAL, "darkmetal": (70, 72, 78), "rubber": (28, 28, 30), "yellow": YELLOW,
                   "orange": ORANGE, "red": (200, 30, 30), "green": (40, 190, 60), "blue": (40, 90, 200),
                   "white": (240, 240, 240), "primary": P, "lit_red": (255, 70, 50), "lit_amber": (255, 190, 40),
                   "lit_green": (70, 255, 110), "screen": (20, 40, 30), "grey": (120, 122, 128),
                   "chrome": (222, 224, 230)}.items():
        c.rect(*PROP_RECTS[n], col)
    # hazard stripes
    for y in range(8, 24):
        for x in range(0, 32):
            c.put(x, y, YELLOW if ((x + y) // 4) % 2 else BLACK)
    # tool cart drawers
    c.rect(32, 8, 64, 40, P); c.grit(32, 8, 64, 40, 5, seed=4)
    for i in range(4):
        y = 8 + i * 8
        c.rect(32, y, 64, y + 1, shade(P, 0.5))
        c.rect(40, y + 4, 56, y + 5, METAL)
    # tyre blanket
    c.rect(64, 8, 96, 40, P)
    for y in range(8, 40, 4):
        c.rect(64, y, 96, y + 1, shade(P, 0.75))
    c.rect(64, 19, 96, 29, S)
    dyn_text(c, "tag_blanket", (64, 19, 96, 29), "tag", t, "primary", 2, 5)
    c.rect(32, 56, 64, 72, P)
    for x in range(32, 64, 4):
        c.rect(x, 56, x + 1, 72, shade(P, 0.75))
    c.rect(32, 62, 64, 65, S)
    # telemetry screen
    c.rect(96, 8, 128, 32, (12, 24, 18))
    for x in range(96, 128, 4):
        c.rect(x, 8, x + 1, 32, (24, 48, 34))
    import math
    for x in range(97, 127):
        y = int(20 + 6 * math.sin((x - 96) * 0.45))
        c.put(x, y, (90, 255, 140))
    for i, h in enumerate((4, 7, 3, 6)):
        c.rect(98 + i * 7, 31 - h, 102 + i * 7, 31, ORANGE)
    # lollipop sign
    c.rect(0, 24, 32, 56, DARKGREY)
    c.disc(16, 40, 15.5, (240, 240, 240))
    c.disc(16, 40, 14.0, (210, 30, 30))
    c.text_center(0, 24, 32, 56, "BRAKES", (250, 250, 250), 1)
    # pit light gantry face
    c.rect(32, 40, 64, 56, BLACK)
    for cx, col in ((40, (90, 20, 15)), (48, (95, 70, 15)), (56, (20, 80, 35))):
        c.disc(cx, 48, 3.5, col)
    # fuel rig label
    c.rect(64, 40, 96, 72, YELLOW)
    c.text_center(64, 42, 96, 60, "FUEL", BLACK, 2)
    for y in range(62, 72):
        for x in range(64, 96):
            c.put(x, y, YELLOW if ((x + y) // 3) % 2 else BLACK)
    # air bottle
    c.rect(96, 32, 128, 64, (40, 112, 92))
    c.rect(96, 38, 128, 40, (240, 240, 240)); c.rect(96, 56, 128, 58, (240, 240, 240))
    c.text_center(96, 42, 128, 54, "AIR", (240, 240, 240), 2)
    # compound tyre blankets: black, quilted, compound-coloured band + letter
    for i, (n, letter, col) in enumerate(BLANKET_COMPOUNDS):
        x0, y0, x1, y1 = PROP_RECTS[f"blanket_{n}"]
        c.rect(x0, y0, x1, y1, (26, 26, 28))
        c.disc(x0 + 16, y0 + 16, 15.5, (40, 40, 44))
        c.disc(x0 + 16, y0 + 16, 13.5, col, 11.5)
        c.disc(x0 + 16, y0 + 16, 11.5, (26, 26, 28))
        c.text_center(x0, y0, x1, y1, letter, col, 2)
        x0, y0, x1, y1 = PROP_RECTS[f"blanket_side_{n}"]
        c.rect(x0, y0, x1, y1, (26, 26, 28))
        for x in range(x0, x1, 4):
            c.rect(x, y0, x + 1, y1, (40, 40, 44))
        c.rect(x0, y0 + 6, x1, y0 + 10, col)
        c.grit(x0, y0, x1, y1, 3, seed=20 + i)
    # diamond plate
    c.rect(0, 56, 32, 72, (90, 92, 98))
    for y in range(56, 72, 4):
        for x in range(0, 32, 4):
            c.put(x + ((y // 4) % 2) * 2, y + 1, (150, 152, 160))
    return c.save(path or os.path.join(TEX_DIR, "T_Props.png"))


def build_all():
    paths = [car_texture(t) for t in TEAMS] + [mechanic_texture(t) for t in TEAMS]
    paths += [tyre_texture(), props_texture("Red")]
    return paths
