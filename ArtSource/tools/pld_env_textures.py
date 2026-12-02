"""Environment pixel textures: tiling track surfaces, the trackside prop atlas, and the team garage atlas
(the garage supports runtime team liveries through the same Base/Mask/slot export as the car)."""
import math, os
import numpy as np
from pld_lib import Canvas, Atlas, TEX_DIR, TEAMS, shade
import pld_textures as T

ENV_DIR = os.path.join(TEX_DIR, "Env")
os.makedirs(ENV_DIR, exist_ok=True)

DARK = (22, 22, 26)
WHITE = (222, 220, 212)
YELLOW = (226, 190, 48)
RED = (170, 44, 40)


def _noise(c, x0, y0, x1, y1, amount, seed):
    c.grit(x0, y0, x1, y1, amount, seed)


def _specks(c, x0, y0, x1, y1, col, density, seed):
    rng = np.random.default_rng(seed)
    n = int((x1 - x0) * (y1 - y0) * density)
    for _ in range(n):
        c.put(rng.integers(x0, x1), rng.integers(y0, y1), col)


# ============================================================================ tiling surfaces (64 px = 4 m)
def tiles():
    out = []

    def save(c, name):
        out.append(c.save(os.path.join(ENV_DIR, f"{name}.png")))

    c = Canvas(64, 64, (58, 60, 64)); _noise(c, 0, 0, 64, 64, 5, 1); _specks(c, 0, 0, 64, 64, (44, 46, 50), 0.05, 2)
    _specks(c, 0, 0, 64, 64, (76, 78, 82), 0.02, 3); save(c, "T_Asphalt")
    c = Canvas(64, 64, (72, 74, 78)); _noise(c, 0, 0, 64, 64, 4, 4); _specks(c, 0, 0, 64, 64, (60, 62, 66), 0.04, 5); save(c, "T_AsphaltPit")
    c = Canvas(64, 64, (62, 100, 52)); _noise(c, 0, 0, 64, 64, 6, 6)
    _specks(c, 0, 0, 64, 64, (48, 82, 42), 0.10, 7); _specks(c, 0, 0, 64, 64, (82, 124, 64), 0.05, 8)
    for x in range(0, 64, 16):   # mowing stripes
        c.px[:, x:x + 8, :3] = np.clip(c.px[:, x:x + 8, :3].astype(int) + 6, 0, 255)
    save(c, "T_Grass")
    c = Canvas(64, 64, (172, 156, 128)); _noise(c, 0, 0, 64, 64, 12, 9)
    _specks(c, 0, 0, 64, 64, (130, 118, 98), 0.12, 10); _specks(c, 0, 0, 64, 64, (200, 188, 160), 0.06, 11); save(c, "T_Gravel")
    c = Canvas(64, 64, (148, 148, 144)); _noise(c, 0, 0, 64, 64, 5, 12)
    c.rect(0, 0, 64, 1, (120, 120, 118)); c.rect(0, 32, 64, 33, (120, 120, 118)); c.rect(0, 0, 1, 64, (120, 120, 118)); save(c, "T_Concrete")
    c = Canvas(64, 16, WHITE)
    for x in range(0, 64, 32):
        c.rect(x, 0, x + 16, 16, RED)
    c.rect(0, 0, 64, 2, shade(WHITE, 0.75)); c.rect(0, 14, 64, 16, (60, 60, 64)); _noise(c, 0, 0, 64, 16, 4, 13); save(c, "T_Kerb")
    c = Canvas(64, 64, (86, 88, 94)); _noise(c, 0, 0, 64, 64, 3, 14)
    c.rect(0, 0, 64, 1, (74, 76, 82)); c.rect(0, 0, 1, 64, (74, 76, 82)); save(c, "T_GarageFloor")
    return out


# ============================================================================ trackside atlas (256)
TS_SW = ["white_line", "yellow_line", "armco", "post", "wall", "fence", "tyre", "red", "blue", "green",
         "yellow", "orange", "grey", "dark", "glass", "lamp"]
TS_RECTS = {n: (i * 16, 0, i * 16 + 16, 16) for i, n in enumerate(TS_SW)}
TS_RECTS.update({
    "tyre_wall": (0, 16, 64, 48), "fence_tex": (64, 16, 128, 48), "wall_ad": (128, 16, 256, 48),
    "ad_0": (0, 48, 128, 80), "ad_1": (128, 48, 256, 80), "ad_2": (0, 80, 128, 112), "ad_3": (128, 80, 256, 112),
    "seats": (0, 112, 64, 144), "start_lights": (64, 112, 128, 144), "windows": (128, 112, 192, 144),
    "foliage": (192, 112, 256, 176), "pit_sign": (0, 144, 64, 160), "checker": (64, 144, 96, 160),
    "grid_box": (96, 144, 128, 160), "roof": (0, 160, 64, 176), "marshal": (64, 160, 128, 176),
    "bark": (128, 144, 144, 176), "sign_back": (144, 144, 192, 176),
})
TS_ATLAS = Atlas(256, 256, TS_RECTS)
ADS = [("GRIPMAX", (28, 28, 32), (222, 196, 70)), ("OCTANE", (150, 40, 36), (235, 230, 220)),
       ("VOLTA", (40, 70, 120), (230, 230, 225)), ("ZENITH", (24, 60, 52), (210, 206, 190))]


def trackside_texture():
    c = Canvas(256, 256, (90, 92, 98), res=T.RES["trackside"])
    R = c.R
    sw = {"white_line": WHITE, "yellow_line": YELLOW, "armco": (160, 164, 170), "post": (70, 72, 78),
          "wall": (196, 194, 186), "fence": (90, 92, 98), "tyre": (30, 30, 33), "red": RED, "blue": (44, 76, 140),
          "green": (40, 110, 60), "yellow": YELLOW, "orange": (210, 120, 40), "grey": (120, 122, 128), "dark": DARK,
          "glass": (70, 100, 130), "lamp": (255, 236, 190)}
    for n, col in sw.items():
        c.rect(*TS_RECTS[n], col)
    # tyre wall: stacked tyres with coloured conveyor belt band
    c.rect(0, 16, 64, 48, (20, 20, 22))
    for row in range(4):
        for i in range(8):
            c.disc(i * 8 + 4 + (row % 2) * 4, 16 + row * 8 + 4, 3.8, (36, 36, 40))
            c.disc(i * 8 + 4 + (row % 2) * 4, 16 + row * 8 + 4, 1.6, (16, 16, 18))
    c.rect(0, 26, 64, 30, (200, 40, 36)); c.rect(0, 40, 64, 44, (220, 218, 210))
    # catch fence: transparent with wire diamonds
    c.px[16 * R:48 * R, 64 * R:128 * R, 3] = 0
    for Y in range(16 * R, 48 * R):            # fine wire mesh at output resolution
        for X in range(64 * R, 128 * R):
            if (X + Y) % (6 * R) == 0 or (X - Y) % (6 * R) == 0:
                c.px[Y, X, :3] = (120, 124, 130)
                c.px[Y, X, 3] = 255
    for x in (64, 95, 127):
        c.rect(x, 16, x + 1, 48, (70, 72, 78)); c.px[16 * R:48 * R, x * R:(x + 1) * R, 3] = 255
    # wall advert strip
    c.rect(128, 16, 256, 48, (196, 194, 186))
    c.rect(128, 22, 256, 42, (34, 52, 96)); c.text_center(128, 22, 256, 42, "PIT LANE DREAMS", (214, 210, 202), 1, 7)
    # billboards
    for i, (txt, bg, fg) in enumerate(ADS):
        x0, y0, x1, y1 = TS_RECTS[f"ad_{i}"]
        c.rect(x0, y0, x1, y1, bg); c.rect(x0, y0, x1, y0 + 2, shade(bg, 0.6)); c.rect(x0, y1 - 2, x1, y1, shade(bg, 0.6))
        c.text_center(x0, y0, x1, y1, txt, fg, 2, 7, shade(bg, 0.5))
    # grandstand seats with crowd
    rng = np.random.default_rng(21)
    c.rect(0, 112, 64, 144, (60, 62, 70))
    for y in range(112, 144, 4):
        c.rect(0, y + 3, 64, y + 4, (40, 42, 48))
        for x in range(0, 64, 3):
            if rng.random() < 0.8:
                col = [(200, 60, 50), (40, 80, 150), (220, 200, 60), (230, 230, 230), (60, 140, 80), (30, 30, 30)][rng.integers(0, 6)]
                c.rect(x, y + 1, x + 2, y + 3, col)
                c.put(x, y, (214, 170, 130) if rng.random() < 0.7 else (110, 80, 60))
    # start lights panel (unlit)
    c.rect(64, 112, 128, 144, (16, 16, 18))
    for i in range(5):
        for j in range(2):
            c.disc(64 + 7 + i * 12.5, 112 + 9 + j * 13, 4.5, (70, 18, 16))
    # control tower windows
    c.rect(128, 112, 192, 144, (196, 194, 186))
    for y in (116, 130):
        for x in range(130, 190, 10):
            c.rect(x, y, x + 8, y + 10, (70, 100, 130)); c.put(x + 1, y + 1, (150, 180, 210))
    # foliage
    c.rect(192, 112, 256, 176, (46, 86, 44)); _noise(c, 192, 112, 256, 176, 10, 22)
    _specks(c, 192, 112, 256, 176, (70, 120, 60), 0.15, 23); _specks(c, 192, 112, 256, 176, (30, 60, 32), 0.15, 24)
    # pit sign, chequered, grid box, roof, marshal post
    c.rect(0, 144, 64, 160, (30, 30, 34)); c.text_center(0, 144, 64, 160, "PIT IN", YELLOW, 1, 7)
    for y in range(144, 160):
        for x in range(64, 96):
            c.put(x, y, WHITE if ((x // 4) + (y // 4)) % 2 else DARK)
    c.rect(96, 144, 128, 160, (58, 60, 64)); c.rect(98, 146, 126, 148, WHITE); c.rect(98, 146, 100, 158, WHITE); c.rect(124, 146, 126, 158, WHITE)
    c.rect(0, 160, 64, 176, (150, 152, 158))
    for x in range(0, 64, 4):
        c.rect(x, 160, x + 1, 176, (120, 122, 128))
    c.rect(64, 160, 128, 176, (220, 120, 40)); c.text_center(64, 160, 128, 176, "MARSHAL", DARK, 1, 5)
    c.rect(128, 144, 144, 176, (92, 70, 50)); _noise(c, 128, 144, 144, 176, 8, 25)
    c.rect(144, 144, 192, 176, (70, 72, 78))
    return c.save(os.path.join(ENV_DIR, "T_Trackside.png"))


# ============================================================================ garage atlas (team livery)
GA_SW = ["primary", "secondary", "accent", "floor", "wall", "dark", "metal", "light", "screen", "rubber",
         "red", "yellow", "white", "grey", "wood", "glass"]
GA_RECTS = {n: (i * 16, 0, i * 16 + 16, 16) for i, n in enumerate(GA_SW)}
GA_RECTS.update({
    "wall_panel": (0, 16, 128, 80), "banner": (128, 16, 256, 80), "floor_tex": (0, 80, 128, 144),
    "door": (128, 80, 192, 112), "screens": (192, 80, 256, 112), "bench": (0, 144, 64, 176),
    "rack": (64, 144, 128, 176), "lightpanel": (128, 112, 160, 128), "boxes": (160, 112, 256, 144),
    "pitwall_screens": (128, 144, 256, 176), "hazard": (0, 176, 64, 192), "pegboard": (64, 176, 128, 208),
})
GA_ATLAS = Atlas(256, 256, GA_RECTS)


def garage_texture(team="Red", path=None):
    t = TEAMS[team] if isinstance(team, str) else team
    P, S, A = t["primary"], t["secondary"], t["accent"]
    c = Canvas(256, 256, (120, 122, 128), res=T.RES["garage"])
    T.LIV["R"] = c.R
    for n, col in {"primary": P, "secondary": S, "accent": A, "floor": (86, 88, 94), "wall": (168, 168, 166),
                   "dark": DARK, "metal": (170, 172, 178), "light": (255, 246, 220), "screen": (16, 30, 24),
                   "rubber": (30, 30, 33), "red": RED, "yellow": YELLOW, "white": WHITE, "grey": (110, 112, 118),
                   "wood": (120, 90, 60), "glass": (70, 100, 130)}.items():
        c.rect(*GA_RECTS[n], col)
    # wall panel: grey upper wall, team band with name
    c.rect(0, 16, 128, 80, (168, 168, 166)); _noise(c, 0, 16, 128, 80, 3, 30)
    for x in range(0, 128, 32):
        c.rect(x, 16, x + 1, 80, (140, 140, 138))
    c.rect(0, 52, 128, 76, P); c.rect(0, 50, 128, 52, S); c.rect(0, 76, 128, 78, A); c.rect(0, 78, 128, 80, (60, 60, 64))
    T.dyn_text(c, "name_wall", (0, 54, 128, 74), "sponsor", t, "secondary", 2, 7, "accent")
    # back banner
    c.rect(128, 16, 256, 80, P); c.rect(128, 16, 256, 19, S); c.rect(128, 77, 256, 80, S)
    for y in range(19, 77, 2):
        c.rect(128, y, 256, y + 1, shade(P, 0.92))
    T.dyn_text(c, "name_banner", (128, 22, 256, 52), "sponsor", t, "secondary", 3, 7, "accent")
    T.dyn_text(c, "tag_banner", (128, 54, 256, 74), "tag", t, "secondary", 2, 7)
    # floor with team stripe border
    c.rect(0, 80, 128, 144, (86, 88, 94)); _noise(c, 0, 80, 128, 144, 3, 31)
    c.rect(0, 80, 128, 84, P); c.rect(0, 140, 128, 144, P); c.rect(0, 84, 128, 85, S); c.rect(0, 139, 128, 140, S)
    c.rect(62, 85, 66, 139, (200, 198, 190))
    # door frame hazard + dark
    for y in range(80, 112):
        for x in range(128, 192):
            c.put(x, y, YELLOW if ((x + y) // 4) % 2 else DARK)
    # screens
    c.rect(192, 80, 256, 112, (12, 22, 18))
    for x in range(193, 255):
        c.put(x, int(92 + 6 * math.sin(x * 0.3)), (90, 255, 140)); c.put(x, int(104 + 3 * math.cos(x * 0.5)), (255, 190, 60))
    c.rect(194, 82, 220, 86, P)
    # workbench / rack / light / boxes
    c.rect(0, 144, 64, 160, (170, 172, 178)); c.rect(0, 160, 64, 176, P)
    for i in range(4):
        c.rect(i * 16 + 2, 165, i * 16 + 14, 166, (200, 200, 205))
    for x in range(4, 60, 7):
        c.rect(x, 147, x + 4, 149, [(200, 40, 40), (40, 80, 160), (220, 200, 60)][x % 3])
    c.rect(64, 144, 128, 176, (60, 62, 68))
    for i in range(4):
        c.disc(72 + i * 16, 160, 7, (30, 30, 33)); c.disc(72 + i * 16, 160, 3, (90, 92, 98))
    c.rect(128, 112, 160, 128, (255, 246, 220)); c.rect(128, 112, 160, 114, (120, 122, 128)); c.rect(128, 126, 160, 128, (120, 122, 128))
    rng = np.random.default_rng(32)
    for y in range(112, 144, 8):
        for x in range(160, 256, 12):
            col = [P, (120, 122, 128), (180, 150, 110), S][rng.integers(0, 4)]
            c.rect(x, y, x + 11, y + 7, col); c.rect(x, y, x + 11, y + 1, shade(col, 1.15))
    # pit-wall screens (timing, map, weather)
    c.rect(128, 144, 256, 176, (12, 16, 22))
    for i in range(6):
        c.rect(130, 147 + i * 4, 170, 149 + i * 4, (60, 70, 90)); c.rect(131, 147 + i * 4, 140, 149 + i * 4, (230, 230, 230))
    for k in range(40):
        a = k / 40 * 2 * math.pi
        c.put(int(200 + 14 * math.cos(a)), int(160 + 9 * math.sin(a) * (1 + 0.3 * math.sin(2 * a))), (230, 200, 60))
    c.rect(226, 150, 252, 170, (30, 50, 80)); c.disc(239, 160, 5, (240, 200, 70))
    # hazard + pegboard
    for y in range(176, 192):
        for x in range(0, 64):
            c.put(x, y, YELLOW if ((x + y) // 4) % 2 else DARK)
    c.rect(64, 176, 128, 208, (150, 140, 120))
    for y in range(178, 208, 4):
        for x in range(66, 128, 4):
            c.put(x, y, (110, 100, 86))
    for x, y, col in ((70, 182, (200, 40, 40)), (84, 186, (170, 172, 178)), (100, 180, (40, 80, 160)), (112, 190, (220, 200, 60))):
        c.rect(x, y, x + 3, y + 12, col)
    return c.save(path or os.path.join(ENV_DIR, f"T_Garage_{team}.png"))


def build_all():
    paths = tiles() + [trackside_texture(), garage_texture("Red")]
    return paths
