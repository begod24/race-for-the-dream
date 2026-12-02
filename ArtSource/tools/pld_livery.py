"""Runtime-livery layers for Unity.

For every customisable atlas we export:
  T_<Name>Base[_<Pattern>].png  neutral render: shading, carbon and fixed details, team areas in white
  T_<Name>Mask[_<Pattern>].png  pure R/G/B = primary / secondary / accent areas (multiply by Base luminance)
  Livery_<Name>.json            slots for team name / number / tag text and sticker rects (top-left pixel coords)
plus a shared sticker sheet (T_Stickers.png + Stickers.json). Unity's LiveryBuilder composes the final texture.
"""
import json, os
import numpy as np
import pld_textures as T
from pld_lib import Canvas, UNITY_ART

LIVERY_DIR = os.path.join(UNITY_ART, "Livery")
os.makedirs(LIVERY_DIR, exist_ok=True)


def _layers(name, painter, pattern=None, size=(512, 512), res=1):
    suffix = f"_{pattern}" if pattern else ""
    T.LIV.update(mode="layout", slots=[], stickers=[], pattern=pattern or "Swoosh")
    painter(dict(T.NEUTRAL), os.path.join(LIVERY_DIR, f"T_{name}Base{suffix}.png"))
    Canvas.AA_DEFAULT = False            # masks need hard edges so every pixel maps to exactly one colour role
    try:
        painter(dict(T.ROLE_IDS), os.path.join(LIVERY_DIR, f"T_{name}Mask{suffix}.png"))
    finally:
        Canvas.AA_DEFAULT = True
    layout = {"width": size[0] * res, "height": size[1] * res, "slots": list(T.LIV["slots"]),
              "stickerSlots": list(T.LIV["stickers"])}
    T.LIV.update(mode=None, slots=[], stickers=[], pattern="Swoosh")
    return layout


STICKERS = [  # id, background, foreground, text (pixel font 3x5) or icon
    ("grip", (28, 28, 32), (222, 196, 70), "GRIPMAX"),
    ("volta", (40, 70, 120), (230, 230, 225), "VOLTA"),
    ("octane", (150, 40, 36), (235, 230, 220), "OCTANE"),
    ("apex", (230, 228, 220), (30, 30, 34), "APEX"),
    ("zenith", (24, 60, 52), (210, 206, 190), "ZENITH"),
    ("turbo", (200, 120, 30), (28, 28, 30), "TURBO"),
    ("nitro", (30, 30, 34), (120, 200, 210), "NITRO"),
    ("pld", (34, 34, 38), (214, 210, 202), "PLD"),
    ("star", None, (222, 196, 70), "@star"),
    ("bolt", None, (230, 200, 60), "@bolt"),
    ("checker", None, None, "@checker"),
    ("chevron", None, (214, 210, 202), "@chevron"),
    ("stripes", None, None, "@stripes"),
    ("target", None, (214, 210, 202), "@target"),
    ("number_plate", (230, 228, 220), (30, 30, 34), "@plate"),
    ("eco", (36, 90, 60), (200, 230, 200), "ECO"),
]


def sticker_sheet():
    W, H, cw, ch = 256, 64, 32, 16
    c = Canvas(W, H, (0, 0, 0))
    c.px[:, :, 3] = 0
    rects = []
    for i, (sid, bg, fg, content) in enumerate(STICKERS):
        x0, y0 = (i % 8) * cw, (i // 8) * ch
        x1, y1 = x0 + cw, y0 + ch

        def fill(x, y, col):
            c.px[y, x, :3] = col
            c.px[y, x, 3] = 255
        if bg is not None:
            for y in range(y0 + 1, y1 - 1):
                for x in range(x0 + 1, x1 - 1):
                    fill(x, y, bg)
        if not content.startswith("@"):
            sub = Canvas(cw, ch, (0, 0, 0))
            sub.text_center(0, 0, cw, ch, content, (255, 255, 255), 1, 5)
            mask = sub.px[:, :, 0] > 128
            for y in range(ch):
                for x in range(cw):
                    if mask[y, x]:
                        fill(x0 + x, y0 + y, fg)
        else:
            kind = content[1:]
            for y in range(y0, y1):
                for x in range(x0, x1):
                    lx, ly = x - x0, y - y0
                    if kind == "star":
                        dx, dy = abs(lx - 15.5), abs(ly - 7.5)
                        if dx + dy * 1.6 < 8 or (dx < 1.5 and dy < 7) or (dy < 1.5 and dx < 9):
                            fill(x, y, fg)
                    elif kind == "bolt":
                        if abs((lx - 8) - (15 - ly) * 1.0) < 2.5 and 3 < lx < 28 and 1 < ly < 15 and (ly < 8) == (lx > 12) or \
                                (6 <= ly <= 9 and 9 <= lx <= 22):
                            fill(x, y, fg)
                    elif kind == "checker":
                        if 1 <= ly < 15 and 1 <= lx < 31:
                            fill(x, y, (230, 228, 220) if ((lx // 3) + (ly // 3)) % 2 else (24, 24, 28))
                    elif kind == "chevron":
                        for k in (6, 14, 22):
                            if abs(lx - k - abs(ly - 7.5) * 0.8) < 1.8 and 2 <= ly <= 13:
                                fill(x, y, fg)
                    elif kind == "stripes":
                        if 2 <= ly < 14 and 1 <= lx < 31:
                            fill(x, y, ((150, 40, 36), (214, 210, 202), (34, 52, 96))[(ly - 2) // 4])
                    elif kind == "target":
                        d = ((lx - 15.5) ** 2 + (ly - 7.5) ** 2) ** 0.5
                        if d < 7 and int(d) % 3 != 2:
                            fill(x, y, fg)
                    elif kind == "plate":
                        if 1 <= ly < 15 and 4 <= lx < 28:
                            fill(x, y, bg if (lx in (4, 27) or ly in (1, 14)) is False else fg)
        rects.append({"id": sid, "rect": [x0, y0, x1, y1]})
    path = os.path.join(LIVERY_DIR, "T_Stickers.png")
    c.save(path)
    with open(os.path.join(LIVERY_DIR, "Stickers.json"), "w") as f:
        json.dump({"width": W, "height": H, "stickers": rects}, f, indent=1)
    return path


def export_all():
    out = {}
    car = None
    for pattern in T.PATTERNS:
        lay = _layers("Car", T.car_texture, pattern, res=T.RES["car"])
        car = car or lay
    car["patterns"] = list(T.PATTERNS.keys())
    out["Car"] = car
    out["Mechanic"] = _layers("Mechanic", T.mechanic_texture, size=(64, 64), res=T.RES["mechanic"])
    out["Props"] = _layers("Props", T.props_texture, size=(128, 128), res=T.RES["props"])
    import pld_env_textures as E
    out["Garage"] = _layers("Garage", E.garage_texture, size=(256, 256), res=T.RES["garage"])
    for name, lay in out.items():
        lay.setdefault("patterns", [])
        with open(os.path.join(LIVERY_DIR, f"Livery_{name}.json"), "w") as f:
            json.dump(lay, f, indent=1)
    sticker_sheet()
    return {k: (len(v["slots"]), len(v["stickerSlots"])) for k, v in out.items()}
