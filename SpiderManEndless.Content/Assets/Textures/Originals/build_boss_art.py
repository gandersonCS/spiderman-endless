"""
Builds the boss art (everything in Textures/Bosses/) out of the sprite rips in Originals/Bosses/,
and the boss health bar out of Originals/HealthBar/.

    python build_boss_art.py

Needs numpy, scipy and Pillow (pip install numpy scipy pillow).

The rips are laid out however the ripper liked, with a flat background color. For each boss this:
  1. clears the background,
  2. finds each frame (each separate blob of pixels, see FRAMES below for which ones are used),
  3. flips it to face left (toward Spider-Man) if the rip faces right,
  4. lines every frame up on the same spot: the bottom of the frame (his feet), and across, the
     middle of his body (the median of his colorful pixels, so Doc Ock's gray arms or Goblin's
     glider poking out to one side don't shift him around),
  5. packs them into a grid of same-sized cells, BossSheets.Generated.cs says which cell is which.

The frames are picked by their number in the labeled preview this script writes with --preview
(Originals/Bosses/<name>_labeled.png): blobs sorted into rows by where they end, then left to
right. If a rip changes, rerun with --preview and fix the numbers below.

Output:
  Textures/Bosses/<boss>.png            the packed frames
  Textures/Bosses/boss_bar_frame.png    the health bar's frame (hp_bar_outer_v2) with the "HP"
                                        box emptied out (the boss's face goes there)
  Textures/Bosses/boss_bar_fill.png     the bar's fill (hp_bar_inner_v2), turned from blue to red
  Textures/Bosses/electro_beam.png      Electro's beams: Lightning_Yellow.png laid out like Stages/grid_beam.png
  ../../../SpiderManEndless/Views/BossSheets.Generated.cs   cell sizes and animation frames
"""

import os
import sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.dirname(HERE)
SRC = os.path.join(HERE, "Bosses")
BAR_SRC = os.path.join(HERE, "HealthBar")
OUT = os.path.join(TEXTURES, "Bosses")
CS_OUT = os.path.normpath(os.path.join(TEXTURES, "..", "..", "..", "SpiderManEndless", "Views", "BossSheets.Generated.cs"))

COLUMNS = 8     # cells per row in a packed sheet

# Each boss: the rip, its background color(s) (alpha 0 counts as background too), whether the rip
# faces right (it gets flipped), and the frames for each animation (numbers from --preview)
BOSSES = {
    "rhino": dict(
        file="rhino_snes", background=[], faces_right=False,
        frames=dict(
            idle=[0, 1], run=[2, 3, 4, 5, 6, 7], windup=[8], crouch=[9],
            hurt=[10, 11], down=[12, 13],
        )),
    "green_goblin": dict(
        file="green_goblin_snes", background=[], faces_right=True,
        frames=dict(
            idle=[0, 1, 2], throw=[3, 4], zap=[7, 8, 9], dive=[14],
            hurt=[15], down=[15, 18], bolt=[10],
        )),
    "electro": dict(
        file="electro_arcade", background=[(0, 128, 128)], faces_right=True,
        frames=dict(
            idle=[0, 1, 2], charge=[3, 4, 5], shoot=[6, 7], flash=[8, 9], arms_up=[10],
            hurt=[11], down=[12, 13], front=[26], energy=[27], burst=[32, 45], bolt=[55, 57],
        )),
    "sandman": dict(
        file="sandman_arcade", background=[(0, 128, 128)], faces_right=True,
        frames=dict(
            idle=[1, 2, 3, 4], windup=[10], punch=[12], sand_fist=[16], crouch=[14],
            throw=[18, 19, 20, 21, 22], dissolve=[25, 26, 27, 28, 29], wave=[32, 33, 34, 35, 36],
            reform=[37, 38, 39], hurt=[40, 41, 42], down=[43, 44, 45],
        )),
    "doctor_octopus": dict(
        file="doctor_octopus_snes", background=[], faces_right=True,
        frames=dict(
            idle=[0, 1, 2], reach_up=[3, 4], lunge=[5, 6, 7], walk=[10, 11, 12, 13, 14],
            stilts=[22, 24, 25, 26, 27], spread=[37, 38, 39, 40, 41, 42], jab=[36],
            hurt=[48], shocked=[51, 52], thrown=[61, 62], down=[63, 64], taunt=[49, 50],
        )),
    "venom": dict(
        file="venom_arcade", background=[(0, 128, 255), (24, 224, 32)], faces_right=False,
        frames=dict(
            idle=[0, 1, 2, 3, 4, 5, 6, 7, 8], punch=[9, 10, 15], lunge=[11, 12], uppercut=[13],
            hurt=[17, 18], down=[20, 22], crouch=[57], pounce=[54, 55, 56],
            tendrils=[61, 62, 63, 64, 65], goo_rise=[97, 99, 101, 103, 105], blob=[104, 105, 106, 107],
            reform=[109, 110, 111], drip=[70, 71, 72, 73], spit=[58, 59, 60], taunt=[16],
        )),
}

# How the game draws each boss (world units per sprite pixel). Spider-Man is drawn at 2x
SCALES = {"rhino": 2, "green_goblin": 2, "electro": 2, "sandman": 1, "doctor_octopus": 2, "venom": 1}


def load(name, background):
    image = np.array(Image.open(os.path.join(SRC, name + ".png")).convert("RGBA"))
    mask = image[..., 3] > 0
    for color in background:
        mask &= ~np.all(image[..., :3] == color, axis=-1)
    image[~mask] = 0
    return image, mask


def blobs(mask):
    """Each separate blob of pixels (frames), sorted into rows by where they end, then left to right"""
    labels, _ = ndimage.label(ndimage.binary_dilation(mask, iterations=1))
    found = []
    for i, box in enumerate(ndimage.find_objects(labels)):
        if box is None:
            continue
        piece = (labels[box] == i + 1) & mask[box]
        if piece.sum() < 20:
            continue
        found.append((box[1].start, box[0].start, box[1].stop, box[0].stop, i + 1))
    found.sort(key=lambda b: b[3])
    rows = []
    for b in found:
        if rows and abs(b[3] - rows[-1][0][3]) <= 18:
            rows[-1].append(b)
        else:
            rows.append([b])
    ordered = []
    for row in rows:
        ordered += sorted(row, key=lambda b: b[0])
    return labels, ordered


def anchor_x(frame):
    """Across: the middle of his body (median of the colorful pixels, or of all of them for Rhino)"""
    rgb = frame[..., :3].astype(np.float32) / 255
    alpha = frame[..., 3] > 0
    high, low = rgb.max(-1), rgb.min(-1)
    saturation = np.where(high > 0, (high - low) / np.maximum(high, 1e-6), 0)
    colorful = alpha & (saturation > 0.3)
    use = colorful if colorful.sum() > 0.3 * alpha.sum() else alpha
    xs = np.nonzero(use)[1]
    return int(np.median(xs)) if len(xs) else frame.shape[1] // 2


def build_boss(key, spec, preview):
    image, mask = load(spec["file"], spec["background"])
    labels, ordered = blobs(mask)

    if preview:
        pic = Image.new("RGBA", (image.shape[1], image.shape[0]), (60, 60, 70, 255))
        pic.alpha_composite(Image.fromarray(image))
        draw = ImageDraw.Draw(pic)
        for n, (x0, y0, x1, y1, _) in enumerate(ordered):
            draw.rectangle((x0, y0, x1, y1), outline=(255, 0, 0))
            draw.text((x0 + 1, y0 + 1), str(n), fill=(255, 255, 0))
        pic.save(os.path.join(SRC, spec["file"] + "_labeled.png"))

    # cut out each frame used (only its own blob's pixels), facing left
    frames, names = [], {}
    for anim, numbers in spec["frames"].items():
        names[anim] = []
        for n in numbers:
            x0, y0, x1, y1, label = ordered[n]
            piece = image[y0:y1, x0:x1].copy()
            piece[labels[y0:y1, x0:x1] != label] = 0
            if spec["faces_right"]:
                piece = piece[:, ::-1]
            names[anim].append(len(frames))
            frames.append(piece)

    # line them all up on (body middle, feet) and find the cell that fits them all
    anchors = [anchor_x(f) for f in frames]
    left = max(a for a in anchors) + 1
    right = max(f.shape[1] - a for f, a in zip(frames, anchors)) + 1
    up = max(f.shape[0] for f in frames) + 1
    cell_w, cell_h = left + right, up + 1
    rows = (len(frames) + COLUMNS - 1) // COLUMNS
    sheet = Image.new("RGBA", (cell_w * min(COLUMNS, len(frames)), cell_h * rows), (0, 0, 0, 0))
    for i, (f, a) in enumerate(zip(frames, anchors)):
        cx, cy = i % COLUMNS * cell_w, i // COLUMNS * cell_h
        x, y = left - a, up - f.shape[0]
        sheet.alpha_composite(Image.fromarray(f), (cx + x, cy + y))


    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, key + ".png"))
    print("wrote", key + ".png", sheet.size, "cell", (cell_w, cell_h), len(frames), "frames")
    return dict(cell_w=cell_w, cell_h=cell_h, anchor=(left, up), names=names, count=len(frames))


def build_bar():
    """The health bar: the HP box emptied out for the boss's face, and the fill turned red"""
    frame = np.array(Image.open(os.path.join(BAR_SRC, "hp_bar_outer_v2.png")).convert("RGBA"))
    # the box on the left (inside its gray rim) is filled in plain dark, painting over the "HP"
    # letters, so the boss's face can go there (see BossHealthBar.FaceBox)
    frame[8:24, 4:36] = (54, 54, 54, 255)
    Image.fromarray(frame).save(os.path.join(OUT, "boss_bar_frame.png"))

    fill = np.array(Image.open(os.path.join(BAR_SRC, "hp_bar_inner_v2.png")).convert("RGBA"))
    recolor = {(161, 231, 255): (255, 96, 84), (63, 204, 255): (214, 28, 32)}
    for old, new in recolor.items():
        fill[np.all(fill[..., :3] == old, axis=-1), :3] = new
    Image.fromarray(fill).save(os.path.join(OUT, "boss_bar_fill.png"))
    print("wrote boss_bar_frame.png, boss_bar_fill.png")


def build_electro_beam():
    """Electro's lightning beams: the Grid's beam sheet (grid_beam.png) made the same way, from the yellow bolts"""
    bolts = Image.open(os.path.join(HERE, "Lightning_Yellow.png")).convert("RGBA")
    sheet = Image.new("RGBA", (175 * 6, 100 * 2))
    for row in range(2):
        for col in range(6):
            cell = bolts.crop((col * 100, row * 175, col * 100 + 100, row * 175 + 175))
            sheet.alpha_composite(cell.rotate(-90, expand=True), (col * 175, row * 100))
    sheet.save(os.path.join(OUT, "electro_beam.png"))
    print("wrote electro_beam.png")


def pascal(name):
    return "".join(part.capitalize() for part in name.split("_"))


def write_cs(sheets):
    lines = [
        "// <auto-generated> by SpiderManEndless.Content/Assets/Textures/Originals/build_boss_art.py.",
        "// Don't edit by hand: change the script and run it again. </auto-generated>",
        "",
        "namespace SpiderManEndless.Views;",
        "",
        "/// <summary>Where each boss's frames are on its packed sheet (Textures/Bosses/&lt;boss&gt;.png)</summary>",
        "public static partial class BossSheets",
        "{",
    ]
    for key, s in sheets.items():
        lines.append(f"    public static readonly SheetLayout {pascal(key)} = new(\"Textures/Bosses/{key}\", "
                     f"{s['cell_w']}, {s['cell_h']}, {COLUMNS}, {s['anchor'][0]}, {s['anchor'][1]}, {SCALES[key]}f)")
        lines.append("    {")
        for anim, frames in s["names"].items():
            lines.append(f"        [\"{anim}\"] = new[] {{ {', '.join(map(str, frames))} }},")
        lines.append("    };")
        lines.append("")
    lines[-1] = "}"
    with open(CS_OUT, "w", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("wrote", CS_OUT)


if __name__ == "__main__":
    preview = "--preview" in sys.argv
    sheets = {key: build_boss(key, spec, preview) for key, spec in BOSSES.items()}
    build_bar()
    build_electro_beam()
    write_cs(sheets)
