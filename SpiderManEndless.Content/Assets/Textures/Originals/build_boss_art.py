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
        face=dict(idle=(15, 14), hurt=(16, 9), size=22),
        frames=dict(
            idle=[0, 1], run=[2, 3, 4, 5, 6, 7], windup=[8], crouch=[9],
            hurt=[10, 11], down=[12, 13],
        )),
    "green_goblin": dict(
        file="green_goblin_snes", background=[], faces_right=True,
        face=dict(idle=(54, 14), hurt=(38, 14), size=20),
        frames=dict(
            idle=[0, 1, 2], throw=[3, 4], zap=[7, 8, 9], dive=[14],
            hurt=[15], down=[15, 18], bolt=[10],
        )),
    "electro": dict(
        file="electro_custom", background=[(4, 53, 165)], faces_right=True,
        # his flying and shooting poses face the other way in the rip: flipped so he faces (and
        # shoots at) Spider-Man
        flip=("fly", "shoot"),
        face=dict(idle=(20, 14), hurt=(27, 15), size=18),
        frames=dict(
            idle=[0], fly=[6], charge=[5, 9], shoot=[7, 8], arms_up=[13, 12], burst=[14, 15],
            energy=[16], hurt=[1], dive=[2], down=[3, 4], taunt=[11], front=[24],
            discharge=[27, 28], bolt=[19, 20],
        )),
    "sandman": dict(
        file="sandman_arcade", background=[(0, 128, 128)], faces_right=True,
        face=dict(idle=(31, 9), hurt=(28, 8), size=26),
        frames=dict(
            idle=[1, 2, 3, 4], windup=[10], punch=[12], sand_fist=[16], crouch=[14],
            throw=[18, 19, 20, 21, 22], dissolve=[25, 26, 27, 28, 29], wave=[32, 33, 34, 35, 36],
            reform=[37, 38, 39], hurt=[40, 41, 42], down=[43, 44, 45],
        )),
    "doctor_octopus": dict(
        file="doctor_octopus_snes", background=[], faces_right=True,
        face=dict(idle=(42, 25), hurt=(45, 27), size=20),
        frames=dict(
            idle=[0, 1, 2], reach_up=[3, 4], lunge=[5, 6, 7], walk=[10, 11, 12, 13, 14],
            stilts=[22, 24, 25, 26, 27], spread=[37, 38, 39, 40, 41, 42], jab=[36],
            hurt=[48], shocked=[51, 52], thrown=[61, 62], down=[63, 64], taunt=[49, 50],
        )),
    "venom": dict(
        # Sega Genesis "Spider-Man vs. The Kingpin" (ripped by the Frankete): drawn at the same
        # chunky pixel size as everyone else (a clean 2x, like Rhino), unlike the old SNES rip.
        # Two backgrounds: the purple sheet and the gray box behind each frame. The "WANTED"
        # credit card at the bottom is cropped off
        file="venom_genesis_kingpin", background=[(71, 37, 110), (94, 80, 110)], faces_right=True,
        crop=(0, 0, 160, 365),
        face=dict(idle=(32, 5), hurt=(25, 7), size=14),
        frames=dict(
            idle=[3], walk=[3, 0], hang=[2], swing=[2], leap=[1], crouch=[4], lunge=[6],
            punch=[5, 6], fling=[5], spread=[1], hurt=[0], down=[4], taunt=[0], curl=[4],
            front=[0],
        )),
}

# How big each boss is drawn, as a multiple of the rip's pixels. Everyone's about Spider-Man's size
# (he's about 62 tall standing) except Rhino and Venom, who are meant to be big. Rhino stays a
# clean 2x; the rest are resampled to their size here, and drawn 1:1
RESIZE = {"rhino": 1, "green_goblin": 1.1, "electro": 1.0, "sandman": 0.8, "doctor_octopus": 1.4, "venom": 1}

# How the game draws each (world units per sheet pixel, after RESIZE)
SCALES = {"rhino": 2, "green_goblin": 1, "electro": 1, "sandman": 1, "doctor_octopus": 1, "venom": 2}


def resize(piece, factor):
    """Pixel art to a new size: blown up blocky to a whole multiple, then averaged down (premultiplied)"""
    if factor == 1:
        return piece
    h, w = piece.shape[:2]
    nw, nh = max(1, round(w * factor)), max(1, round(h * factor))
    k = max(1, int(np.ceil(factor)) * 2)
    big = np.repeat(np.repeat(piece, k, axis=0), k, axis=1).astype(np.float32)
    big[..., :3] *= big[..., 3:4] / 255
    image = Image.fromarray(np.clip(big, 0, 255).astype(np.uint8), "RGBA").resize((nw, nh), Image.BOX)
    out = np.array(image).astype(np.float32)
    a = out[..., 3:4]
    out[..., :3] = np.where(a > 0, out[..., :3] * 255 / np.maximum(a, 1), 0)
    out[..., 3] = np.where(out[..., 3] < 40, 0, np.minimum(255, out[..., 3] * 1.15))
    return np.clip(out, 0, 255).astype(np.uint8)


def load(name, background, crop=None):
    image = np.array(Image.open(os.path.join(SRC, name + ".png")).convert("RGBA"))
    if crop:
        image = image[crop[1]:crop[3], crop[0]:crop[2]].copy()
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
    image, mask = load(spec["file"], spec["background"], spec.get("crop"))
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
    frames, names, sizes = [], {}, []
    factor = RESIZE[key]
    for anim, numbers in spec["frames"].items():
        names[anim] = []
        for n in numbers:
            x0, y0, x1, y1, label = ordered[n]
            piece = image[y0:y1, x0:x1].copy()
            piece[labels[y0:y1, x0:x1] != label] = 0
            # (a few poses in a rip face the other way from the rest: "flip" turns those round)
            if spec["faces_right"] != (anim in spec.get("flip", ())):
                piece = piece[:, ::-1]
            sizes.append(piece.shape[:2])
            names[anim].append(len(frames))
            frames.append(resize(piece, factor))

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


    # the face for the health bar: from where it is in the rip's idle and hurt frames to the cell
    faces = []
    for anim in ("idle", "hurt"):
        i = names[anim][0]
        fx, fy = spec["face"][anim]
        h, w = sizes[i]
        if spec["faces_right"]:
            fx = w - 1 - fx
        f = frames[i]
        faces += [round(left - anchors[i] + fx * factor), round(up - f.shape[0] + fy * factor)]
    face_size = round(spec["face"]["size"] * factor)

    os.makedirs(OUT, exist_ok=True)
    sheet.save(os.path.join(OUT, key + ".png"))
    print("wrote", key + ".png", sheet.size, "cell", (cell_w, cell_h), len(frames), "frames")
    return dict(cell_w=cell_w, cell_h=cell_h, anchor=(left, up), names=names, count=len(frames), faces=faces,
                face_size=face_size)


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
                     f"{s['cell_w']}, {s['cell_h']}, {COLUMNS}, {s['anchor'][0]}, {s['anchor'][1]}, {SCALES[key]}f, "
                     f"new({s['faces'][0]}, {s['faces'][1]}), new({s['faces'][2]}, {s['faces'][3]}), {s['face_size']})")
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
