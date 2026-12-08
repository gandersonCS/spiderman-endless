"""
Builds the final boss's art (the dark suit Spider-Man) out of the player's dark suit sheet,
Textures/spiderman_darkspider.png (same frame layout as Textures/spiderman.png).

    python build_dark_spider.py

Needs numpy and Pillow (pip install numpy pillow).

For the boss it:
  1. cuts out the frames below (each region is roughly around one frame on the sheet; the script
     trims it down to the frame's pixels),
  2. fills in the see-through line the erased web left in the swing poses (like
     SpiderFrames.MendSwingFrames does in the game),
  3. flips each one to face left (toward Spider-Man),
  4. lines them all up by their feet (the bottom middle of the frame) and packs them into a grid
     of same-sized cells.

It also makes the costume card's art (Textures/suit_darkspider.png): the dark spider logo big
over a dark red glow, with him standing in front, made out of the same sheet and logo.

Output:
  Textures/Bosses/dark_spider.png       the boss's packed frames (Peter Parker's too, for the end)
  Textures/suit_darkspider.png          the Outfits card's art
  ../../../SpiderManEndless/Views/BossSheets.DarkSpider.Generated.cs   cell size and animations

If the sheet changes (you finish more of it), just run this again.
"""

import os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.dirname(HERE)
SHEET = os.path.join(TEXTURES, "spiderman_darkspider.png")
LOGO = os.path.join(TEXTURES, "dark_spider_logo.png")
OUT = os.path.join(TEXTURES, "Bosses", "dark_spider.png")
PORTRAIT = os.path.join(TEXTURES, "suit_darkspider.png")
CS_OUT = os.path.normpath(os.path.join(TEXTURES, "..", "..", "..", "SpiderManEndless", "Views",
                                       "BossSheets.DarkSpider.Generated.cs"))

COLUMNS = 8
SCALE = 2           # same size as the player (1 sheet pixel = 2 world units)

# regions (x, y, w, h) on the sheet, each around one frame (a little loose is fine)
STANDING = [(6, 249, 33, 37), (49, 249, 34, 37), (94, 250, 34, 35), (135, 250, 34, 35),
            (181, 250, 34, 36), (225, 250, 34, 36), (266, 250, 34, 36), (310, 250, 34, 36)]
GROUND = [(188, 636, 60, 23), (258, 636, 59, 23), (325, 636, 59, 23), (395, 636, 59, 23),
          (469, 636, 59, 23), (542, 636, 60, 23)]
RUN = [(3, 330, 40, 34), (59, 334, 34, 30), (106, 336, 44, 28), (166, 333, 54, 30), (233, 333, 48, 30),
       (295, 334, 33, 30), (342, 334, 44, 30), (397, 334, 52, 30), (466, 332, 46, 31)]
FLIP = [(16, 511, 24, 21), (67, 491, 21, 24), (126, 482, 24, 21)]
APEX = (172, 493, 39, 34)
FALL = (230, 509, 27, 32)
SWING = [(221, 1974, 45, 35), (295, 2268, 42, 34), (459, 2268, 42, 34), (44, 2427, 43, 33)]
JAB = [(8, 1179, 36, 34), (61, 1180, 50, 34), (123, 1180, 49, 34), (181, 1180, 48, 33), (240, 1181, 41, 32),
       (295, 1183, 37, 30), (346, 1180, 30, 33)]
AIR_KICK = [(422, 1162, 47, 47), (484, 1160, 46, 49)]
UP_KICK = [(12, 1423, 35, 38), (68, 1412, 34, 28), (128, 1392, 41, 50), (209, 1383, 35, 58), (276, 1386, 31, 54),
           (337, 1409, 40, 38), (405, 1424, 32, 39)]
UPPERCUT = [(144, 1542, 34, 63), (206, 1525, 28, 75), (267, 1525, 29, 65), (328, 1515, 30, 68), (391, 1510, 30, 75),
            (454, 1515, 31, 72), (510, 1529, 29, 66)]
WEB_SHOOT = [(12, 1764, 34, 39), (61, 1764, 38, 41), (108, 1769, 38, 38), (160, 1769, 45, 37)]
UP_SHOOT = [(263, 1767, 40, 39), (319, 1767, 41, 40), (376, 1766, 41, 40), (435, 1750, 33, 56)]
DAMAGED = [(126, 2535, 36, 40), (186, 2528, 37, 43), (240, 2531, 39, 33), (293, 2530, 39, 30), (348, 2531, 39, 30),
           (405, 2531, 41, 30), (459, 2530, 41, 31), (509, 2533, 39, 40)]
DEMISE = [(18, 2635, 41, 40), (67, 2635, 40, 40), (116, 2637, 37, 38), (163, 2642, 34, 33), (215, 2640, 34, 35),
          (264, 2640, 37, 35), (313, 2640, 38, 35), (366, 2639, 37, 36), (417, 2639, 36, 36)]
LYING = [(16, 2716, 54, 20)]
PETER = [(5, 45, 23, 49), (29, 42, 26, 49)]       # Peter Parker, from "Level Entrance"

ANIMATIONS = [
    ("idle", STANDING),
    ("crouch", GROUND),
    ("run", RUN),
    ("leap", FLIP + [APEX]),
    ("fall", [FALL]),
    ("swing", SWING),
    ("punch", JAB),
    ("kick", AIR_KICK),
    ("upkick", UP_KICK),
    ("uppercut", UPPERCUT),
    ("shoot", WEB_SHOOT),
    ("upshoot", UP_SHOOT),
    ("hurt", DAMAGED[:2]),
    ("tumble", DAMAGED[2:]),
    ("kneel", DEMISE[3:]),
    ("down", DEMISE[:3]),
    ("lying", LYING),
    ("peter", PETER),
]

# the see-through line the erased web left in the swing poses (pixels from each frame's top left,
# with the frame cut exactly as in SWING): same as SpiderFrames.SwingHoles in the game
SWING_HOLES = [
    [],
    [(20, 7), (20, 8), (19, 10), (18, 11), (18, 12), (18, 13), (17, 14), (17, 15), (16, 16), (16, 17), (16, 18), (15, 19),
     (15, 20), (14, 21), (14, 22), (14, 23), (13, 24), (13, 25), (12, 26), (12, 27), (11, 29)],
    [(16, 7), (16, 8), (16, 9), (16, 10), (15, 11), (15, 12), (15, 13), (15, 14), (14, 15), (14, 16), (14, 17), (14, 18),
     (13, 19), (13, 20), (13, 21), (13, 22), (12, 23), (12, 24), (12, 25), (12, 26), (11, 27), (11, 28), (11, 29)],
    [(6, 3), (6, 4), (6, 5), (8, 14), (8, 15), (8, 16), (8, 17), (8, 18), (8, 19), (8, 20), (9, 21), (9, 22), (9, 23),
     (9, 25), (9, 26), (9, 27), (10, 28), (10, 29)],
]


def is_label(px):
    """The sheet's green label text (not part of any frame)"""
    r, g, b = int(px[0]), int(px[1]), int(px[2])
    return g > 100 and r < 60 and b < 60


def mend(sheet):
    """Fills in the swing poses' see-through line with the suit pixel beside it"""
    for (x, y, w, h), holes in zip(SWING, SWING_HOLES):
        for hx, hy in holes:
            px, py = x + hx, y + hy
            if sheet[py, px, 3] != 0:
                continue
            left, right = sheet[py, px - 1], sheet[py, px + 1]
            suit = lambda c: c[3] != 0 and int(c[0]) + int(c[1]) + int(c[2]) > 60
            sheet[py, px] = left if suit(left) else right if suit(right) else left if left[3] != 0 else right


def cut(sheet, region):
    """The frame in a region, trimmed to its pixels (labels left out)"""
    x, y, w, h = region
    crop = sheet[y:y + h, x:x + w].copy()
    for j in range(crop.shape[0]):
        for i in range(crop.shape[1]):
            if crop[j, i, 3] and is_label(crop[j, i]):
                crop[j, i] = 0
    ys, xs = np.nonzero(crop[:, :, 3])
    if len(ys) == 0:
        raise ValueError(f"nothing in region {region}")
    return crop[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


def main():
    sheet = np.array(Image.open(SHEET).convert("RGBA"))
    mend(sheet)

    frames, animations = [], []
    for name, regions in ANIMATIONS:
        indices = []
        for region in regions:
            frame = cut(sheet, region)[:, ::-1]       # flipped: faces left, toward Spider-Man
            indices.append(len(frames))
            frames.append(frame)
        animations.append((name, indices))

    cell_w = max(f.shape[1] for f in frames) + 4
    cell_h = max(f.shape[0] for f in frames) + 4
    anchor_x, anchor_y = cell_w // 2, cell_h - 2
    rows = (len(frames) + COLUMNS - 1) // COLUMNS
    packed = np.zeros((rows * cell_h, COLUMNS * cell_w, 4), np.uint8)
    for n, frame in enumerate(frames):
        cx, cy = n % COLUMNS * cell_w, n // COLUMNS * cell_h
        h, w = frame.shape[:2]
        left = cx + anchor_x - w // 2
        top = cy + anchor_y - h
        region = packed[top:top + h, left:left + w]
        mask = frame[:, :, 3:4] > 0
        packed[top:top + h, left:left + w] = np.where(mask, frame, region)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    Image.fromarray(packed).save(OUT)

    # his face for the health bar: the middle of the top of his head in the first hurt frame
    def face(index):
        frame = frames[index]
        h, w = frame.shape[:2]
        return anchor_x, anchor_y - h + 8

    # ...but in the idle frames his arm's out to the right of his head, so the middle isn't his head:
    # take the leftmost part of his top few rows (he faces left), a few pixels in and down
    def idle_head(index):
        frame = frames[index]
        h, w = frame.shape[:2]
        solid = frame[:, :, 3] > 0
        top = int(np.argmax(solid.any(axis=1)))
        left = int(np.argmax(solid[top:top + 8].any(axis=0)))
        return anchor_x - w // 2 + left + 3, anchor_y - h + top + 4
    idle_face = idle_head(dict(animations)["idle"][0])
    hurt_face = face(dict(animations)["hurt"][0])

    lines = [
        "// <auto-generated> by SpiderManEndless.Content/Assets/Textures/Originals/build_dark_spider.py.",
        "// Don't edit by hand: change the script and run it again. </auto-generated>",
        "",
        "namespace SpiderManEndless.Views;",
        "",
        "public static partial class BossSheets",
        "{",
        "    /// <summary>The final boss, the dark suit Spider-Man (Textures/Bosses/dark_spider.png), and Peter Parker under the mask</summary>",
        f"    public static readonly SheetLayout DarkSpider = new(\"Textures/Bosses/dark_spider\", {cell_w}, {cell_h}, {COLUMNS}, "
        f"{anchor_x}, {anchor_y}, {SCALE}f, new({idle_face[0]}, {idle_face[1]}), new({hurt_face[0]}, {hurt_face[1]}), 14)",
        "    {",
    ]
    for name, indices in animations:
        lines.append(f"        [\"{name}\"] = new[] {{ {', '.join(str(i) for i in indices)} }},")
    lines += ["    };", "}", ""]
    with open(CS_OUT, "w", newline="\n") as f:
        f.write("\n".join(lines))

    # the costume card: only made if there isn't one (the one there now is a comic panel, picked by hand)
    if not os.path.exists(PORTRAIT):
        make_portrait(sheet, frames[dict(animations)["idle"][0]])
    print(f"{len(frames)} frames, {cell_w}x{cell_h} cells -> {OUT}")


def make_portrait(sheet, standing):
    """The Outfits card's art (320x400, like the other suits'): logo, glow, and him"""
    w, h = 320, 400
    y, x = np.mgrid[0:h, 0:w]
    glow = np.clip(1 - np.hypot((x - w / 2) / 190, (y - h * 0.45) / 230), 0, 1) ** 1.6
    card = np.zeros((h, w, 4), np.uint8)
    card[:, :, 0] = (10 + 120 * glow).astype(np.uint8)
    card[:, :, 1] = (8 + 10 * glow).astype(np.uint8)
    card[:, :, 2] = (12 + 18 * glow).astype(np.uint8)
    card[:, :, 3] = 255
    image = Image.fromarray(card)
    if os.path.exists(LOGO):
        logo = Image.open(LOGO).convert("RGBA")
        logo = logo.resize((logo.width * 5, logo.height * 5), Image.NEAREST)
        faded = np.array(logo)
        faded[:, :, 3] = (faded[:, :, 3] * 0.55).astype(np.uint8)
        logo = Image.fromarray(faded)
        image.alpha_composite(logo, ((w - logo.width) // 2, 20))
    him = Image.fromarray(standing[:, ::-1].copy())       # (facing right again, like the other cards)
    him = him.resize((him.width * 5, him.height * 5), Image.NEAREST)
    image.alpha_composite(him, ((w - him.width) // 2, h - him.height - 18))
    image.convert("RGB").save(PORTRAIT)


if __name__ == "__main__":
    main()
