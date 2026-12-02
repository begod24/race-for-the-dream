"""Pixel UI kit + screen mock-ups for every role (480x270 virtual resolution, shown at 3x).

Kit  -> Assets/_Project/UI/Sprites: T_UI_Icons.png (+UI_Icons.json), T_UI_Panel.png, T_UI_Button*.png, T_UI_Font.png
Mock -> ArtSource/ui_mockups/*.png
"""
import json, math, os
import bpy
import numpy as np
from pld_lib import Canvas, PROJECT, ART, TEAMS, FONT7, FONT, text_w, shade

UI_DIR = os.path.join(PROJECT, "Assets", "_Project", "UI", "Sprites")
MOCK_DIR = os.path.join(ART, "ui_mockups")
os.makedirs(UI_DIR, exist_ok=True)
os.makedirs(MOCK_DIR, exist_ok=True)

W, H = 480, 270
BG = (16, 18, 24)
PANEL = (24, 27, 35)
PANEL2 = (34, 38, 48)
LINE = (66, 72, 88)
TEXT = (222, 220, 212)
DIM = (128, 134, 150)
AMBER = (226, 190, 48)
GREEN = (96, 196, 120)
RED = (214, 64, 56)
BLUE = (74, 134, 214)
COMPOUND = {"S": (222, 32, 32), "M": (246, 202, 30), "H": (236, 236, 236), "I": (40, 182, 62), "W": (40, 112, 222)}


# --------------------------------------------------------------------------- drawing helpers
def blend(c, x0, y0, x1, y1, col, a):
    x0, y0, x1, y1 = max(0, x0), max(0, y0), min(c.w, x1), min(c.h, y1)
    reg = c.px[y0:y1, x0:x1, :3].astype(np.float32)
    c.px[y0:y1, x0:x1, :3] = (reg * (1 - a) + np.array(col) * a).astype(np.uint8)


def panel(c, x0, y0, x1, y1, accent=None, alpha=0.86, title=None):
    blend(c, x0, y0, x1, y1, PANEL, alpha)
    c.rect(x0, y0, x1, y0 + 1, LINE); c.rect(x0, y1 - 1, x1, y1, LINE)
    c.rect(x0, y0, x0 + 1, y1, LINE); c.rect(x1 - 1, y0, x1, y1, LINE)
    if accent:
        c.rect(x0 + 1, y0 + 1, x1 - 1, y0 + 3, accent)
    if title:
        c.text(x0 + 4, y0 + 5, title, DIM, 1, 5)


def txt(c, x, y, s, col=TEXT, scale=1, font=7, shadow=True):
    c.text(x, y, s, col, scale, font, (8, 8, 10) if shadow else None)


def txt_r(c, x_right, y, s, col=TEXT, scale=1, font=7):
    txt(c, x_right - text_w(s, scale, font), y, s, col, scale, font)


def button(c, x0, y0, x1, y1, label, state="normal", col=None):
    base = {"normal": PANEL2, "hover": shade(PANEL2, 1.35), "pressed": AMBER, "selected": col or AMBER}[state]
    c.rect(x0, y0, x1, y1, base)
    c.rect(x0, y1 - 2, x1, y1, shade(base, 0.6))
    c.rect(x0, y0, x1, y0 + 1, shade(base, 1.3))
    fg = BG if state in ("pressed", "selected") else TEXT
    c.text_center(x0, y0, x1, y1 - 1, label, fg, 1, 7 if len(label) * 6 < (x1 - x0) else 5)


def tyre_icon(c, cx, cy, comp, r=6, wear=None):
    c.disc(cx, cy, r, (24, 24, 26))
    c.disc(cx, cy, r - 1, COMPOUND[comp], r - 2.2)
    c.text_center(int(cx - r), int(cy - r), int(cx + r + 1), int(cy + r + 1), comp, TEXT if comp != "H" else TEXT, 1, 5)
    if wear is not None:
        txt(c, int(cx + r + 3), int(cy - 3), f"{wear}%", DIM, 1, 5)


def flag(c, x, y, kind, w=14, h=10):
    cols = {"green": (60, 170, 80), "yellow": AMBER, "red": RED, "blue": BLUE, "white": TEXT}
    c.rect(x, y, x + 1, y + h + 4, DIM)
    if kind == "checker":
        for yy in range(h):
            for xx in range(w):
                c.put(x + 1 + xx, y + yy, TEXT if ((xx // 2) + (yy // 2)) % 2 else (20, 20, 22))
    else:
        c.rect(x + 1, y, x + 1 + w, y + h, cols[kind])


def battery(c, x, y, pct, w=40, h=8, col=BLUE):
    c.rect(x, y, x + w, y + h, (10, 10, 12)); c.rect(x + w, y + 2, x + w + 2, y + h - 2, LINE)
    c.rect(x + 1, y + 1, x + 1 + int((w - 2) * pct), y + h - 1, col)
    for k in range(1, 5):
        c.rect(x + k * w // 5, y + 1, x + k * w // 5 + 1, y + h - 1, (10, 10, 12))


def bar(c, x, y, w, h, pct, col, bg=(10, 10, 12)):
    c.rect(x, y, x + w, y + h, bg)
    c.rect(x, y, x + int(w * pct), y + h, col)


def headset(c, x, y, col=TEXT):
    for a in range(0, 180, 12):
        r = math.radians(a)
        c.put(int(x + 5 + 5 * math.cos(r)), int(y + 6 - 5 * math.sin(r)), col)
    c.rect(x, y + 5, x + 2, y + 10, col); c.rect(x + 9, y + 5, x + 11, y + 10, col)
    c.rect(x + 8, y + 10, x + 10, y + 11, col); c.rect(x + 6, y + 11, x + 9, y + 12, col)


def helmet(c, x, y, col):
    c.disc(x + 6, y + 6, 6, col); c.rect(x + 4, y + 5, x + 12, y + 8, (30, 46, 86)); c.rect(x, y + 9, x + 12, y + 12, shade(col, 0.6))


def wrench(c, x, y, col=TEXT):
    for i in range(9):
        c.rect(x + 2 + i, y + 10 - i, x + 4 + i, y + 12 - i, col)
    c.disc(x + 11, y + 2, 2.5, col); c.put(x + 12, y + 1, BG)


def laptop(c, x, y, col=TEXT):
    c.rect(x + 2, y + 1, x + 12, y + 8, col); c.rect(x + 3, y + 2, x + 11, y + 7, (20, 50, 40))
    c.rect(x, y + 9, x + 14, y + 11, col)


def cloud(c, x, y, rain=False):
    for cx, cy, r in ((x + 5, y + 6, 4), (x + 9, y + 4, 5), (x + 13, y + 7, 3.5)):
        c.disc(cx, cy, r, (180, 186, 196))
    if rain:
        for k in range(4):
            c.rect(x + 4 + k * 3, y + 11, x + 5 + k * 3, y + 14, BLUE)


def sun(c, x, y):
    c.disc(x + 7, y + 7, 4, AMBER)
    for a in range(0, 360, 45):
        r = math.radians(a)
        c.put(int(x + 7 + 6.5 * math.cos(r)), int(y + 7 + 6.5 * math.sin(r)), AMBER)


def load_png(path):
    img = bpy.data.images.load(path)
    w, h = img.size
    arr = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    arr = np.flipud(arr)
    c = Canvas(w, h)
    c.px[:, :, :] = (arr * 255).clip(0, 255).astype(np.uint8)
    return c


def save_x3(c, name):
    big = Canvas(c.w * 3, c.h * 3)
    big.px = np.repeat(np.repeat(c.px, 3, axis=0), 3, axis=1)
    return big.save(os.path.join(MOCK_DIR, name))


def track_outline():
    path = os.path.join(PROJECT, "Assets", "_Project", "Data", "Tracks", "Kingsfield.json")
    try:
        d = json.load(open(path))
        pts = np.array([[p[0], p[2]] for p in d["centerline"]])
        return pts
    except Exception:
        t = np.linspace(0, 2 * math.pi, 200)
        return np.stack([np.cos(t) * 400, np.sin(t) * 250], 1)


def minimap(c, x0, y0, x1, y1, cars=(), col=TEXT):
    pts = track_outline()
    mn, mx = pts.min(0), pts.max(0)
    s = min((x1 - x0 - 8) / (mx[0] - mn[0]), (y1 - y0 - 8) / (mx[1] - mn[1]))
    def tp(p):
        return (x0 + 4 + (p[0] - mn[0]) * s, y1 - 4 - (p[1] - mn[1]) * s)
    for p in pts[::2]:
        x, y = tp(p)
        c.put(int(x), int(y), col)
    for frac, cc, size in cars:
        x, y = tp(pts[int(frac * (len(pts) - 1))])
        c.disc(x, y, size, cc)
    return tp


# --------------------------------------------------------------------------- UI kit for Unity
ICONS = ["tyre_S", "tyre_M", "tyre_H", "tyre_I", "tyre_W", "flag_green", "flag_yellow", "flag_red", "flag_blue",
         "flag_checker", "battery", "fuel", "temp", "damage", "radio", "pit", "sun", "cloud", "rain", "xmode",
         "zmode", "arrow_up", "arrow_down", "check", "cross", "role_driver", "role_strategist", "role_engineer",
         "role_mechanic", "lock", "star", "warning"]


def ui_kit():
    cell = 16
    cols = 8
    rows = math.ceil(len(ICONS) / cols)
    c = Canvas(cols * cell, rows * cell)
    c.px[:, :, 3] = 0
    rects = []
    for i, name in enumerate(ICONS):
        x, y = (i % cols) * cell, (i // cols) * cell
        sub = Canvas(cell, cell, (255, 0, 255))
        if name.startswith("tyre_"):
            tyre_icon(sub, 7.5, 7.5, name[-1], 7)
        elif name.startswith("flag_"):
            flag(sub, 1, 1, name[5:], 12, 9)
        elif name == "battery":
            battery(sub, 1, 4, 0.7, 12, 7)
        elif name == "fuel":
            sub.rect(3, 3, 10, 14, AMBER); sub.rect(4, 4, 9, 7, BG); sub.rect(10, 5, 13, 6, AMBER); sub.rect(12, 5, 13, 11, AMBER)
        elif name == "temp":
            sub.rect(7, 2, 9, 11, TEXT); sub.disc(8, 12, 2.5, RED); sub.rect(7, 7, 9, 11, RED)
        elif name == "damage":
            wrench(sub, 1, 1, AMBER)
        elif name == "radio":
            headset(sub, 2, 2)
        elif name == "pit":
            sub.text_center(0, 0, 16, 16, "PIT", AMBER, 1, 5)
        elif name == "sun":
            sun(sub, 1, 1)
        elif name == "cloud":
            cloud(sub, -1, 1)
        elif name == "rain":
            cloud(sub, -1, 0, rain=True)
        elif name in ("xmode", "zmode"):
            sub.rect(1, 2, 15, 14, AMBER if name == "xmode" else BLUE); sub.text_center(1, 2, 15, 14, name[0].upper(), BG, 2, 5)
        elif name == "arrow_up":
            for k in range(6):
                sub.rect(8 - k, 3 + k, 9 + k, 4 + k, GREEN)
            sub.rect(6, 9, 11, 14, GREEN)
        elif name == "arrow_down":
            for k in range(6):
                sub.rect(8 - k, 12 - k, 9 + k, 13 - k, RED)
            sub.rect(6, 2, 11, 7, RED)
        elif name == "check":
            for k in range(4):
                sub.rect(3 + k, 8 + k, 5 + k, 10 + k, GREEN)
            for k in range(7):
                sub.rect(7 + k, 11 - k, 9 + k, 13 - k, GREEN)
        elif name == "cross":
            for k in range(10):
                sub.rect(3 + k, 3 + k, 5 + k, 5 + k, RED); sub.rect(12 - k, 3 + k, 14 - k, 5 + k, RED)
        elif name == "role_driver":
            helmet(sub, 2, 2, RED)
        elif name == "role_strategist":
            headset(sub, 2, 2, AMBER)
        elif name == "role_engineer":
            laptop(sub, 1, 3, BLUE)
        elif name == "role_mechanic":
            wrench(sub, 1, 1, GREEN)
        elif name == "lock":
            sub.rect(4, 7, 12, 14, DIM); sub.disc(8, 6, 3.5, DIM, 2)
        elif name == "star":
            for k in range(6):
                sub.rect(8 - k // 2, 2 + k, 9 + k // 2, 3 + k, AMBER)
            sub.rect(2, 7, 15, 9, AMBER); sub.rect(4, 9, 7, 14, AMBER); sub.rect(10, 9, 13, 14, AMBER)
        elif name == "warning":
            for k in range(11):
                sub.rect(8 - k // 2, 3 + k, 9 + k // 2, 4 + k, AMBER)
            sub.rect(8, 6, 9, 11, BG); sub.rect(8, 12, 9, 13, BG)
        mask = ~((sub.px[:, :, 0] == 255) & (sub.px[:, :, 1] == 0) & (sub.px[:, :, 2] == 255))
        c.px[y:y + cell, x:x + cell, :3][mask] = sub.px[:, :, :3][mask]
        c.px[y:y + cell, x:x + cell, 3][mask] = 255
        rects.append({"id": name, "rect": [x, y, x + cell, y + cell]})
    c.save(os.path.join(UI_DIR, "T_UI_Icons.png"))
    with open(os.path.join(UI_DIR, "UI_Icons.json"), "w") as f:
        json.dump({"cell": cell, "icons": rects}, f, indent=1)
    # 9-slice panel and buttons
    p = Canvas(16, 16, PANEL)
    p.rect(0, 0, 16, 1, LINE); p.rect(0, 15, 16, 16, LINE); p.rect(0, 0, 1, 16, LINE); p.rect(15, 0, 16, 16, LINE)
    p.px[1:15, 1:15, 3] = 225
    p.save(os.path.join(UI_DIR, "T_UI_Panel.png"))
    for state in ("normal", "hover", "pressed", "selected"):
        b = Canvas(24, 12)
        button(b, 0, 0, 24, 12, "", state)
        b.save(os.path.join(UI_DIR, f"T_UI_Button_{state}.png"))
    # bitmap font sheet (5x7 glyphs in 6x8 cells)
    chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-"
    f = Canvas(len(chars) * 6, 8)
    f.px[:, :, 3] = 0
    for i, ch in enumerate(chars):
        g = FONT7.get(ch)
        if not g:
            continue
        for k, bit in enumerate(g):
            if bit == "1":
                f.px[k // 5, i * 6 + k % 5, :3] = 255
                f.px[k // 5, i * 6 + k % 5, 3] = 255
    f.save(os.path.join(UI_DIR, "T_UI_Font.png"))
    with open(os.path.join(UI_DIR, "UI_Font.json"), "w") as fh:
        json.dump({"cell": [6, 8], "glyph": [5, 7], "chars": chars}, fh)
    return len(ICONS)


# --------------------------------------------------------------------------- screens
TEAM_ROWS = [("VRD", TEAMS["Green"]["primary"], "+0.0", "M", 9), ("NVA", TEAMS["Blue"]["primary"], "+1.2", "S", 4),
             ("DRM", TEAMS["Red"]["primary"], "+2.9", "S", 6), ("BLT", TEAMS["Yellow"]["primary"], "+3.4", "H", 12),
             ("NVA", TEAMS["Blue"]["primary"], "+5.0", "M", 9), ("VRD", TEAMS["Green"]["primary"], "+6.8", "H", 12),
             ("BLT", TEAMS["Yellow"]["primary"], "+8.1", "S", 2), ("DRM", TEAMS["Red"]["primary"], "+9.6", "M", 9)]


def timing_tower(c, x0, y0, rows, you=2, detailed=False, row_h=10):
    for i, (tag, col, gap, comp, age) in enumerate(rows):
        y = y0 + i * row_h
        bgc = shade(AMBER, 0.35) if i == you else (PANEL if i % 2 == 0 else PANEL2)
        blend(c, x0, y, x0 + (150 if detailed else 92), y + row_h - 1, bgc, 0.9)
        txt(c, x0 + 2, y + 1, str(i + 1), AMBER if i == you else DIM, 1, 7)
        c.rect(x0 + 12, y + 1, x0 + 14, y + row_h - 2, col)
        txt(c, x0 + 17, y + 1, tag, TEXT, 1, 7)
        txt_r(c, x0 + 90 if not detailed else x0 + 78, y + 1, gap if i else "LEAD", TEXT if i != you else AMBER, 1, 7 if not detailed else 5)
        if detailed:
            tyre_icon(c, x0 + 90, y + 4.5, comp, 4)
            txt(c, x0 + 97, y + 2, f"{age}L", DIM, 1, 5)
            txt(c, x0 + 114, y + 2, "1 STOP" if i % 3 else "0 STOP", DIM, 1, 5)


def hud_driver():
    c = load_png(os.path.join(MOCK_DIR, "_bg_chase.png"))
    # position + lap
    panel(c, 6, 6, 92, 38, AMBER)
    txt(c, 10, 11, "P3", TEXT, 3, 7); txt(c, 46, 22, "/20", DIM, 1, 7)
    txt(c, 46, 11, "LAP", DIM, 1, 5); txt(c, 62, 10, "7/12", TEXT, 1, 7)
    # timing tower (around you)
    panel(c, 6, 42, 100, 98)
    timing_tower(c, 7, 45, TEAM_ROWS[:5], you=2)
    # radio from the strategist
    panel(c, 140, 6, 340, 30, AMBER)
    headset(c, 146, 12, AMBER)
    txt(c, 162, 10, "STRATEGIST", AMBER, 1, 5)
    txt(c, 162, 18, "BOX THIS LAP - SOFTS READY", TEXT, 1, 7)
    tyre_icon(c, 330, 18, "S", 5)
    # active aero + flag
    panel(c, 404, 6, 474, 28)
    c.rect(408, 10, 432, 24, AMBER); c.text_center(408, 10, 432, 24, "X", BG, 2, 7)
    txt(c, 436, 10, "MODE", DIM, 1, 5); txt(c, 436, 17, "READY", GREEN, 1, 5)
    flag(c, 456, 10, "green", 12, 8)
    # minimap
    panel(c, 384, 32, 474, 112)
    minimap(c, 386, 34, 472, 110, cars=((0.31, TEAMS["Green"]["primary"], 2), (0.30, TEAMS["Blue"]["primary"], 2),
                                         (0.295, AMBER, 2.6), (0.29, TEAMS["Yellow"]["primary"], 2)), col=DIM)
    # RPM LEDs + speed + gear
    for i in range(24):
        col = GREEN if i < 10 else AMBER if i < 17 else RED if i < 22 else BLUE
        lit = i < 19
        c.rect(178 + i * 5, 206, 182 + i * 5, 210, col if lit else shade(col, 0.3))
    panel(c, 182, 214, 298, 262)
    txt(c, 188, 220, "287", TEXT, 4, 7); txt(c, 188, 252, "KMH", DIM, 1, 5)
    c.rect(268, 218, 294, 258, PANEL2); txt(c, 274, 224, "7", AMBER, 4, 7)
    # power unit 50/50: battery + fuel
    panel(c, 6, 214, 132, 262, BLUE)
    txt(c, 10, 220, "BATT", DIM, 1, 5); battery(c, 34, 219, 0.64, 60, 8); txt(c, 100, 220, "64%", TEXT, 1, 7)
    txt(c, 10, 233, "MODE", DIM, 1, 5); button(c, 34, 231, 96, 242, "DEPLOY", "selected", BLUE)
    txt(c, 10, 248, "FUEL", DIM, 1, 5); txt(c, 34, 247, "-0.12 KG", GREEN, 1, 7)
    # tyres
    panel(c, 384, 196, 474, 262)
    txt(c, 388, 200, "TYRES", DIM, 1, 5); tyre_icon(c, 462, 203, "M", 5)
    c.rect(418, 214, 440, 254, (40, 44, 54))                      # car body
    for (x, y, temp, col) in ((404, 212, "96", GREEN), (444, 212, "104", AMBER), (404, 236, "92", GREEN), (444, 236, "95", GREEN)):
        c.rect(x, y, x + 12, y + 18, col)
        txt(c, x + (14 if x > 420 else -12) - (4 if len(temp) > 2 else 0), y + 6, temp, TEXT, 1, 5)
    txt(c, 388, 256, "WEAR 82%", DIM, 1, 5)
    return save_x3(c, "hud_driver.png")


def screen_strategist():
    c = Canvas(W, H, BG)
    panel(c, 0, 0, W, 16, AMBER)
    txt(c, 6, 5, "PIT WALL - STRATEGY", TEXT, 1, 7); txt(c, 150, 5, "LAP 7/12", AMBER, 1, 7)
    cloud(c, 380, 1, rain=True); txt(c, 400, 5, "RAIN IN 6 MIN", BLUE, 1, 7)
    panel(c, 4, 20, 160, 112, None, title="TIMING")
    timing_tower(c, 6, 30, TEAM_ROWS, you=2, detailed=True, row_h=10)
    # tyre strategy chart
    panel(c, 164, 20, 380, 112, None, title="STRATEGY  CAR 1 / CAR 2")
    for row, stints in enumerate(((("S", 0, 8), ("M", 8, 12)), (("M", 0, 10), ("S", 10, 12)))):
        y = 34 + row * 22
        txt(c, 168, y + 2, f"CAR {row + 1}", DIM, 1, 5)
        for comp, a, b in stints:
            x0, x1 = 196 + a * 14, 196 + b * 14
            c.rect(x0, y, x1 - 1, y + 10, shade(COMPOUND[comp], 0.7)); c.text_center(x0, y, x1, y + 10, comp, BG, 1, 7)
    c.rect(196 + 7 * 14, 30, 196 + 7 * 14 + 1, 82, AMBER)             # current lap marker
    blend(c, 196 + 8 * 14, 84, 196 + 11 * 14, 92, GREEN, 0.6); txt(c, 196 + 8 * 14 + 2, 86, "PIT WINDOW", BG, 1, 5, False)
    for lap in range(0, 13, 2):
        txt(c, 194 + lap * 14, 98, str(lap), DIM, 1, 5)
    # weather radar
    panel(c, 384, 20, 476, 112, None, title="RADAR")
    minimap(c, 386, 28, 474, 110, cars=((0.295, AMBER, 2.4),), col=DIM)
    for r, a in ((16, 0.35), (11, 0.5), (6, 0.7)):
        cx, cy = 455, 52
        for yy in range(int(cy - r), int(cy + r)):
            for xx in range(int(cx - r * 1.4), int(cx + r * 1.4)):
                if ((xx - cx) / 1.4) ** 2 + (yy - cy) ** 2 < r * r and 386 < xx < 474 and 28 < yy < 110:
                    blend(c, xx, yy, xx + 1, yy + 1, BLUE, a * 0.5)
    # actions
    panel(c, 4, 116, 476, 266, None, title="ACTIONS")
    button(c, 10, 128, 120, 160, "CALL BOX", "pressed")
    txt(c, 10, 166, "NEXT TYRE", DIM, 1, 5)
    for i, comp in enumerate("SMHIW"):
        x = 14 + i * 22
        if comp == "S":
            c.rect(x - 9, 176, x + 10, 196, AMBER)
        tyre_icon(c, x, 186, comp, 8)
    txt(c, 140, 128, "TEAM ORDERS", DIM, 1, 5)
    for i, label in enumerate(("PUSH", "BALANCED", "SAVE TYRES", "SAVE FUEL", "HARVEST")):
        button(c, 140 + (i % 3) * 112, 138 + (i // 3) * 22, 246 + (i % 3) * 112, 156 + (i // 3) * 22, label,
               "selected" if label == "BALANCED" else "normal")
    txt(c, 140, 190, "PREDICTION", DIM, 1, 5)
    txt(c, 140, 200, "BOX L8 SOFT  -> P2 AT FINISH  +62%", GREEN, 1, 7)
    txt(c, 140, 212, "STAY OUT     -> P4 RAIN RISK   -18%", RED, 1, 7)
    txt(c, 140, 236, "PIT CREW", DIM, 1, 5)
    for i, (role, ok) in enumerate((("GUN FL", 1), ("GUN FR", 1), ("GUN RL", 1), ("GUN RR", 0), ("JACK F", 1), ("JACK R", 1))):
        x = 140 + i * 56
        c.rect(x, 246, x + 52, 258, PANEL2); txt(c, x + 3, 249, role, TEXT, 1, 5)
        c.disc(x + 47, 252, 3, GREEN if ok else AMBER)
    return save_x3(c, "ui_strategist.png")


def screen_engineer():
    c = Canvas(W, H, BG)
    panel(c, 0, 0, W, 16, BLUE)
    txt(c, 6, 5, "ENGINEER - CAR 1 DRM", TEXT, 1, 7); txt(c, 360, 5, "LAP 7/12", AMBER, 1, 7)
    # power unit
    panel(c, 4, 20, 160, 180, BLUE, title="POWER UNIT  50/50")
    txt(c, 10, 34, "ICE", DIM, 1, 5); bar(c, 30, 33, 120, 8, 0.5, AMBER)
    txt(c, 10, 46, "ERS", DIM, 1, 5); bar(c, 30, 45, 120, 8, 0.5, BLUE)
    txt(c, 10, 62, "BATTERY", DIM, 1, 5); battery(c, 10, 70, 0.64, 120, 12); txt(c, 136, 72, "64", TEXT, 1, 7)
    txt(c, 10, 90, "FUEL", DIM, 1, 5); txt(c, 10, 98, "38.2 KG", TEXT, 2, 7); txt(c, 100, 104, "-0.12", GREEN, 1, 7)
    txt(c, 10, 122, "ERS MODE", DIM, 1, 5)
    for i, label in enumerate(("HARVEST", "BALANCED", "DEPLOY", "OVERTAKE")):
        button(c, 10 + (i % 2) * 74, 132 + (i // 2) * 20, 80 + (i % 2) * 74, 148 + (i // 2) * 20, label,
               "selected" if label == "DEPLOY" else "normal", BLUE)
    # car schematic
    panel(c, 164, 20, 316, 180, None, title="CAR STATUS")
    cx = 240
    c.rect(cx - 6, 34, cx + 6, 170, (54, 58, 70)); c.rect(cx - 40, 34, cx + 40, 42, AMBER)          # front wing (damaged)
    c.rect(cx - 30, 150, cx + 30, 158, (54, 58, 70)); c.rect(cx - 22, 92, cx + 22, 130, (54, 58, 70))
    for (x, y, t, b, col) in ((cx - 44, 52, "96", "640", GREEN), (cx + 30, 52, "104", "710", AMBER),
                              (cx - 46, 120, "92", "580", GREEN), (cx + 30, 120, "95", "600", GREEN)):
        c.rect(x, y, x + 16, y + 28, col)
        txt(c, x + (20 if x > cx else -26), y + 4, t + "C", TEXT, 1, 5)
        txt(c, x + (20 if x > cx else -26), y + 14, b, DIM, 1, 5)
    txt(c, cx - 22, 44, "FW -8%", AMBER, 1, 5)
    # mini-game: sensor glitch
    panel(c, 320, 20, 476, 180, AMBER, title="FIX: SENSOR GLITCH")
    for x in range(326, 470):
        y1 = 70 + 18 * math.sin((x - 326) * 0.09)
        y2 = 70 + 14 * math.sin((x - 326) * 0.11 + 0.6)
        c.put(x, int(y1), GREEN); c.put(x, int(y2), AMBER)
    txt(c, 326, 104, "MATCH THE SIGNAL", TEXT, 1, 7)
    bar(c, 326, 118, 144, 6, 0.62, AMBER); c.rect(326 + int(144 * 0.7), 116, 326 + int(144 * 0.7) + 2, 126, GREEN)
    txt(c, 326, 132, "FREQ  0.62 / 0.70", DIM, 1, 5)
    button(c, 326, 150, 470, 170, "LOCK SIGNAL", "hover")
    # radio quick messages
    panel(c, 4, 184, 476, 266, None, title="RADIO TO DRIVER")
    for i, label in enumerate(("PUSH NOW", "LIFT AND COAST", "TYRES OK", "BOX BOX", "WATCH BRAKES", "X-MODE NOW")):
        button(c, 10 + (i % 3) * 156, 196 + (i // 3) * 30, 160 + (i % 3) * 156, 220 + (i // 3) * 30, label,
               "selected" if label == "LIFT AND COAST" else "normal", BLUE)
    return save_x3(c, "ui_engineer.png")


def screen_pitstop():
    c = Canvas(W, H, (22, 24, 30))
    # top: gantry lights + timer
    panel(c, 170, 4, 310, 46, AMBER)
    for i, col in enumerate((RED, AMBER, GREEN)):
        c.disc(186 + i * 14, 16, 5, col if i == 0 else shade(col, 0.3))
    txt(c, 228, 9, "2.41", TEXT, 3, 7); txt(c, 298, 24, "S", DIM, 1, 7)
    txt(c, 176, 34, "BOX 4 - CAR 1 DRM", DIM, 1, 5)
    # top-down car with crew slots
    cx, cy = 240, 140
    c.rect(cx - 7, cy - 62, cx + 7, cy + 62, (60, 64, 76)); c.rect(cx - 42, cy - 66, cx + 42, cy - 58, TEAMS["Red"]["primary"])
    c.rect(cx - 30, cy + 54, cx + 30, cy + 62, (60, 64, 76)); c.rect(cx - 24, cy - 6, cx + 24, cy + 30, TEAMS["Red"]["primary"])
    for (x, y, state) in ((cx - 50, cy - 50, "done"), (cx + 32, cy - 50, "done"), (cx - 52, cy + 22, "work"), (cx + 32, cy + 22, "done")):
        col = GREEN if state == "done" else AMBER
        c.rect(x, y, x + 18, y + 30, (26, 26, 28)); c.rect(x + 2, y + 2, x + 16, y + 28, shade(col, 0.5))
        c.rect(x - 1, y - 1, x + 19, y, col); c.rect(x - 1, y + 30, x + 19, y + 31, col)
    txt(c, cx - 16, cy - 82, "JACK UP", GREEN, 1, 7)
    # role prompt: wheel gun timing bar
    panel(c, 120, 212, 360, 264, AMBER)
    wrench(c, 126, 218, AMBER); txt(c, 144, 219, "WHEEL GUN - REAR LEFT", TEXT, 1, 7)
    c.rect(130, 236, 350, 246, (10, 10, 12)); c.rect(250, 236, 280, 246, shade(GREEN, 0.7))
    c.rect(262, 233, 265, 249, TEXT)
    txt(c, 130, 252, "HOLD [SPACE] - RELEASE IN GREEN", DIM, 1, 5)
    # side panels: crew checklist and penalties
    panel(c, 6, 60, 110, 200, None, title="CREW")
    for i, (role, ok) in enumerate((("GUN FL", "done"), ("GUN FR", "done"), ("GUN RL", "work"), ("GUN RR", "done"),
                                   ("TYRE FL", "done"), ("TYRE RL", "work"), ("JACK F", "done"), ("JACK R", "done"))):
        y = 72 + i * 15
        txt(c, 12, y, role, TEXT, 1, 5)
        c.disc(100, y + 2, 3, GREEN if ok == "done" else AMBER)
    panel(c, 370, 60, 474, 200, None, title="BEST STOPS")
    for i, (team, t, col) in enumerate((("NVA", "2.18", TEAMS["Blue"]["primary"]), ("DRM", "2.33", TEAMS["Red"]["primary"]),
                                         ("VRD", "2.56", TEAMS["Green"]["primary"]), ("BLT", "3.02", TEAMS["Yellow"]["primary"]))):
        y = 74 + i * 16
        c.rect(376, y, 379, y + 8, col); txt(c, 384, y, team, TEXT, 1, 7); txt_r(c, 468, y, t, AMBER if team == "DRM" else TEXT, 1, 7)
    txt(c, 376, 150, "UNSAFE RELEASE", RED, 1, 5); txt(c, 376, 158, "= 5S PENALTY", DIM, 1, 5)
    return save_x3(c, "ui_pitstop.png")


def screen_garage():
    c = Canvas(W, H, BG)
    panel(c, 0, 0, W, 16, TEAMS["Red"]["primary"])
    txt(c, 6, 5, "GARAGE - LIVERY EDITOR", TEXT, 1, 7)
    for i, tab in enumerate(("COLORS", "PATTERN", "NAME", "NUMBER", "STICKERS")):
        button(c, 6 + i * 50, 20, 54 + i * 50, 32, tab, "selected" if tab == "COLORS" else "normal")
    panel(c, 4, 36, 252, 236)
    from pld_lib import TEAMS as TT
    roles = (("PRIMARY", TT["Red"]["primary"]), ("SECONDARY", TT["Red"]["secondary"]), ("ACCENT", TT["Red"]["accent"]))
    for i, (label, col) in enumerate(roles):
        y = 42 + i * 18
        txt(c, 10, y + 3, label, DIM, 1, 5)
        c.rect(60, y, 90, y + 12, col); c.rect(60, y, 90, y + 1, TEXT if i == 0 else LINE)
    palette = [(150, 34, 40), (120, 30, 34), (178, 74, 40), (196, 120, 44), (178, 146, 54), (176, 150, 86), (22, 82, 66),
               (46, 104, 70), (70, 110, 96), (34, 52, 96), (44, 84, 128), (84, 110, 150), (74, 52, 104), (120, 70, 96),
               (214, 210, 202), (176, 172, 164), (110, 112, 118), (62, 64, 70), (36, 36, 40), (26, 26, 30)]
    txt(c, 100, 42, "PALETTE", DIM, 1, 5)
    for i, col in enumerate(palette):
        x, y = 100 + (i % 7) * 20, 52 + (i // 7) * 16
        c.rect(x, y, x + 16, y + 12, col)
        if i == 0:
            c.rect(x - 1, y - 1, x + 17, y, AMBER); c.rect(x - 1, y + 12, x + 17, y + 13, AMBER)
    txt(c, 10, 104, "NAME", DIM, 1, 5)
    c.rect(10, 112, 180, 128, (10, 10, 12)); txt(c, 14, 116, "DREAM", TEXT, 1, 7); c.rect(46, 116, 51, 123, AMBER)
    txt(c, 186, 116, "5/12", DIM, 1, 7); txt(c, 10, 132, "A-Z 0-9 . -  MAX 12", DIM, 1, 5)
    txt(c, 10, 146, "TAG", DIM, 1, 5); c.rect(10, 154, 54, 168, (10, 10, 12)); txt(c, 14, 158, "DRM", TEXT, 1, 7)
    txt(c, 70, 146, "NUMBER", DIM, 1, 5); button(c, 70, 154, 84, 168, "<"); txt(c, 90, 157, "01", TEXT, 1, 7); button(c, 106, 154, 120, 168, ">")
    txt(c, 10, 178, "PATTERN", DIM, 1, 5)
    for i, name in enumerate(("SWOOSH", "LINE", "RISE")):
        x = 10 + i * 80
        c.rect(x, 186, x + 74, 214, (150, 34, 40))
        if name == "SWOOSH":
            for xx in range(74):
                c.rect(x + xx, 186 + int(18 + 6 * math.sin(xx / 12)), x + xx + 1, 214, (36, 36, 40))
        elif name == "LINE":
            c.rect(x, 202, x + 74, 214, (214, 210, 202))
        else:
            for xx in range(74):
                c.rect(x + xx, 186 + int(24 - xx * 0.25), x + xx + 1, 214, (36, 36, 40))
        txt(c, x + 2, 216, name, AMBER if i == 0 else DIM, 1, 5)
        if i == 0:
            c.rect(x - 1, 185, x + 75, 186, AMBER)
    # preview area with the 3D car render
    panel(c, 256, 20, 476, 236, None, title="PREVIEW - DRAG TO ROTATE")
    prev = os.path.join(ART, "previews", "car_front34_left.png")
    if os.path.exists(prev):
        img = load_png(prev)
        crop = img.px[120:600, 150:1210]
        small = crop[::int(480 / 200) or 1, ::int(1060 / 216) or 1][:200, :216]
        h, w = small.shape[:2]
        c.px[30:30 + h, 258:258 + w] = small
    button(c, 260, 242, 340, 262, "SAVE", "pressed")
    button(c, 346, 242, 410, 262, "RANDOM")
    button(c, 416, 242, 474, 262, "BACK")
    txt(c, 6, 246, "STICKERS 5/7   SLOTS: NOSE COVER POD ENDPLATE", DIM, 1, 5)
    return save_x3(c, "ui_garage_livery.png")


def screen_lobby():
    c = Canvas(W, H, BG)
    panel(c, 0, 0, W, 18, TEAMS["Red"]["primary"])
    txt(c, 6, 6, "TEAM LOBBY - DREAM RACING", TEXT, 1, 7); txt(c, 360, 6, "CODE: 7KQ-2PD", AMBER, 1, 7)
    cards = (("DRIVER", "ALEX", "READY", "role_driver"), ("STRATEGIST", "BEK", "READY", "role_strategist"),
             ("ENGINEER", "BOT", "AI", "role_engineer"), ("MECHANIC", "SAM", "READY", "role_mechanic"),
             ("MECHANIC", "BOT", "AI", "role_mechanic"), ("MECHANIC", "", "OPEN", "role_mechanic"))
    for i, (role, name, state, icon) in enumerate(cards):
        x0, y0 = 8 + (i % 3) * 156, 26 + (i // 3) * 96
        panel(c, x0, y0, x0 + 150, y0 + 90, {"READY": GREEN, "AI": DIM, "OPEN": AMBER}[state])
        {"role_driver": lambda: helmet(c, x0 + 8, y0 + 10, TEAMS["Red"]["primary"]),
         "role_strategist": lambda: headset(c, x0 + 8, y0 + 10, AMBER),
         "role_engineer": lambda: laptop(c, x0 + 7, y0 + 11, BLUE),
         "role_mechanic": lambda: wrench(c, x0 + 7, y0 + 9, GREEN)}[icon]()
        txt(c, x0 + 26, y0 + 12, role, TEXT, 1, 7)
        if name:
            txt(c, x0 + 26, y0 + 30, name, AMBER if name != "BOT" else DIM, 2, 7)
        if state == "OPEN":
            button(c, x0 + 26, y0 + 30, x0 + 120, y0 + 50, "JOIN", "hover")
        txt(c, x0 + 26, y0 + 62, {"READY": "READY", "AI": "AI FILLS ROLE", "OPEN": "OPEN SLOT"}[state],
            {"READY": GREEN, "AI": DIM, "OPEN": AMBER}[state], 1, 7)
    panel(c, 8, 222, 330, 264, None, title="NEXT SESSION")
    txt(c, 14, 236, "KINGSFIELD CIRCUIT", TEXT, 1, 7); txt(c, 14, 248, "12 LAPS  5.9 KM", DIM, 1, 7)
    cloud(c, 150, 242, rain=True); txt(c, 172, 248, "CHANGEABLE", BLUE, 1, 7)
    button(c, 340, 226, 472, 262, "START RACE", "pressed")
    return save_x3(c, "ui_lobby.png")


def build_all():
    n = ui_kit()
    out = [hud_driver(), screen_strategist(), screen_engineer(), screen_pitstop(), screen_garage(), screen_lobby()]
    return n, [os.path.basename(p) for p in out]
