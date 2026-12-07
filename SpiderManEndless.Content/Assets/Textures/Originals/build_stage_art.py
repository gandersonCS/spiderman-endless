"""
Builds the art for the stages (everything in Textures/Stages/) out of the asset packs.

    python build_stage_art.py PACKS_DIR

PACKS_DIR is a folder with the packs unzipped into it (each pack keeps its own folder name):

    craftpix-net-219100-free-futuristic-city-pixel-art-backgrounds/
    craftpix-net-917640-free-underwater-world-pixel-art-backgrounds/
    Power-Station-Free-Tileset-Pixel-Art/
    pixel_cyberpunk_interior_free_1.0.1/
    seoul-subway-mini-v1.0.0/
    factory asset v.2 - chemical lab/   (the .rar)
    loose/   the single images: techy-tiles-alpha.png, techy-bg.png, slime.png, Water.png,
             symbiotepod.png, png_bg.png (cave), cave_texture_nucron.png,
             train_engine.gif, passenger_car.gif, cargo_car.gif

It also reads the game's own Textures/tileset_city_free.png, task_force_soldier.png and
task_force_pylon.png (recolored for some stages).

Every output keeps the layout the game already uses, so the drawing code doesn't change per stage:
  - *_tiles.png: same size and slots as tileset_city_free.png (WorldView.Panels + window)
  - backdrop layers: 576x324, sky first, then far to near (like dawn1..6)
  - *_soldier.png: same 64x64 cells as task_force_soldier.png
  - pylon sheets: 6 frames, 2 across and 3 down (the size of a frame is in StageArt.cs)
"""

import os
import sys
import glob
import colorsys
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
TEXTURES = os.path.dirname(HERE)
OUT = os.path.join(TEXTURES, "Stages")

PACKS = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "stage_packs")
LOOSE = os.path.join(PACKS, "loose")

W, H = 576, 324     # backdrop layer size (what CityBackdrop expects)


def pack(*parts):
    return os.path.join(PACKS, *parts)


def load(path):
    return Image.open(path).convert("RGBA")


def save(image, name):
    os.makedirs(OUT, exist_ok=True)
    image.save(os.path.join(OUT, name))
    print("wrote", name, image.size)


def arr(image):
    return np.array(image).astype(np.float32)


def img(a):
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA")


def first_frame(path):
    gif = Image.open(path)
    gif.seek(0)
    return gif.convert("RGBA")


def crop_to_content(image):
    box = image.getbbox()
    return image.crop(box) if box else image


def recolor(image, fn):
    """Calls fn(r, g, b) -> (r, g, b) in 0..1 on every visible pixel"""
    a = arr(image)
    out = a.copy()
    h, w = a.shape[:2]
    for y in range(h):
        for x in range(w):
            if a[y, x, 3] > 0:
                r, g, b = fn(*(a[y, x, :3] / 255))
                out[y, x, :3] = (r * 255, g * 255, b * 255)
    return img(out)


def hue_shift(image, degrees, sat=1.0, light=1.0):
    def fn(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        h = (h + degrees / 360) % 1
        return colorsys.hls_to_rgb(h, min(1, l * light), min(1, s * sat))
    return recolor(image, fn)


def tint(image, color, amount):
    a = arr(image)
    a[..., :3] = a[..., :3] * (1 - amount) + np.array(color, np.float32) * amount
    return img(a)


def darken(image, factor):
    a = arr(image)
    a[..., :3] *= factor
    return img(a)


def outline(image, color, alpha=255, cell=None):
    """
    Adds a 1px outline around the visible pixels. For a sprite sheet, pass the frame size as
    cell so each frame is outlined on its own (nothing bleeds into the frame next to it)
    """
    if cell is not None:
        cw, ch = cell
        out = image.copy()
        for y in range(0, image.height, ch):
            for x in range(0, image.width, cw):
                out.paste(outline(image.crop((x, y, x + cw, y + ch)), color, alpha), (x, y))
        return out
    a = arr(image)
    mask = a[..., 3] > 40
    padded = np.pad(mask, 1)
    grown = mask.copy()
    for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
        grown |= padded[1 + dy:1 + dy + mask.shape[0], 1 + dx:1 + dx + mask.shape[1]]
    ring = grown & ~mask
    a[ring] = (*color, alpha)
    return img(a)


def tile_fill(size, tile):
    out = Image.new("RGBA", size)
    for y in range(0, size[1], tile.height):
        for x in range(0, size[0], tile.width):
            out.alpha_composite(tile, (x, y))
    return out


# ================================================================================
# tilesets (same slots as tileset_city_free.png)
# ================================================================================

CITY = load(os.path.join(TEXTURES, "tileset_city_free.png"))
PANEL_COLUMNS = (2, 8, 12)        # first column of each building style's 3-column panel
PANEL_ROWS = (1, 2, 5)            # roof row, the row under it, body row (blue uses 2 for its body)
WINDOW = (32, 160)                # 2x2 tile window


def build_tileset(roof, second, body, window, left_edge=None, right_edge=None, variants=None):
    """
    Makes a tileset in the city tileset's layout. roof/second/body are 16x16 tiles (or a list of
    3, one per building style). left_edge/right_edge (optional) are drawn over the panel's edge
    columns. window is 32x32
    """
    sheet = Image.new("RGBA", CITY.size)
    for style, first in enumerate(PANEL_COLUMNS):
        def pick(tile):
            return tile[style] if isinstance(tile, list) else tile
        rows = {1: pick(roof), 2: pick(second), 5: pick(body)}
        if style == 0:
            rows[2] = pick(body) if first == 2 else rows[2]
        for row, tile in rows.items():
            for column in range(3):
                t = tile.copy()
                if column == 0 and left_edge:
                    t.alpha_composite(left_edge(t, row))
                if column == 2 and right_edge:
                    t.alpha_composite(right_edge(t, row))
                sheet.alpha_composite(t, ((first + column) * 16, row * 16))
    # the blue panel uses row 2 for both the row under the roof and its body
    sheet.alpha_composite(Image.new("RGBA", (32, 32)), WINDOW)
    sheet.paste(window, WINDOW)
    return sheet


def edge_line(color, width=2, side="left"):
    def draw(tile, row):
        e = Image.new("RGBA", (16, 16))
        a = np.array(e)
        if side == "left":
            a[:, :width] = (*color, 255)
        else:
            a[:, 16 - width:] = (*color, 255)
        return Image.fromarray(a, "RGBA")
    return draw




def tiles_future():
    # New York's tileset in 2099's colors: steel blue-gray walls, electric blue and violet lights
    def fn(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        if s < 0.12:
            return colorsys.hls_to_rgb(0.64, min(1, l * 1.02), 0.22)
        if 0.5 < h < 0.75:      # blues stay blue, a little deeper
            h = 0.6
        elif 0.2 < h <= 0.5:    # greens -> violet
            h = 0.73
        else:                   # reds/oranges -> indigo
            h = 0.68
        return colorsys.hls_to_rgb(h, min(1, l * 1.08), min(1, s * 1.2))
    save(recolor(CITY, fn), "future_tiles.png")


def tiles_underwater():
    """
    A flooded sewer: the Power Station pack's capped brick walls, turned to mossy green-gray stone,
    with drain grates in place of windows
    """
    ps = load(pack("Power-Station-Free-Tileset-Pixel-Art", "1 Tiles", "Tileset.png"))

    def sewer(tile):
        def fn(r, g, b):
            h, l, s_ = colorsys.rgb_to_hls(r, g, b)
            r2, g2, b2 = colorsys.hls_to_rgb(0.33, l * 0.85, 0.12)
            return (r2 * 0.9, g2 * 0.95 + 0.02, b2 * 0.85 + 0.03)
        return recolor(tile, fn)

    def t(x, y):
        return sewer(ps.crop((x, y, x + 16, y + 16)))

    # capped brick wall: the cap along the top (with moss and drips), plain stone below
    roof = [t(0, 0), t(32, 0), t(80, 0)]
    body = [t(0, 32), t(32, 32), t(80, 32)]
    for tile in roof:
        a = np.array(tile)
        for x in range(16):
            for y in range(0, 3 + (x * 5) % 3):
                if (x * 7 + y) % 4 != 0:
                    a[y, x, :3] = (58 + (x * 13) % 25, 112 + (x * 11) % 30, 70)
        tile.paste(Image.fromarray(a, "RGBA"))

    # a drain grate in the wall
    grate = Image.new("RGBA", (32, 32))
    ga = np.array(grate)
    ga[:, :] = (40, 46, 42, 255)
    ga[2:30, 2:30] = (18, 22, 20, 255)
    for x in range(4, 30, 5):
        ga[3:29, x:x + 2] = (78, 88, 80, 255)
    ga[29:32, 6:26] = (50, 105, 70, 255)        # slime dribbling out
    grate = Image.fromarray(ga, "RGBA")

    sheet = Image.new("RGBA", CITY.size)
    for style, first in enumerate(PANEL_COLUMNS):
        for column in range(3):
            for row in (1, 2, 5):
                tile = roof[column] if row == 1 else body[column]
                if row != 1 and style == 1:
                    tile = darken(tile, 0.9)
                if row != 1 and style == 2:
                    tile = tint(tile, (60, 80, 90), 0.15)
                sheet.alpha_composite(tile, ((first + column) * 16, row * 16))
    sheet.alpha_composite(Image.new("RGBA", (32, 32)), WINDOW)
    sheet.paste(grate, WINDOW)
    save(sheet, "underwater_tiles.png")


def tiles_subway():
    seoul = pack("seoul-subway-mini-v1.0.0", "seoul-subway-mini")
    floor = load(os.path.join(seoul, "tiles", "16x16", "floor_platform.png"))
    door = load(os.path.join(seoul, "tiles", "16x16", "screen_door_run.png"))
    cave = load(os.path.join(LOOSE, "cave_texture_nucron.png"))

    # platform edge: the floor tiles with the yellow safety line along the top
    roof = floor.copy()
    a = np.array(roof)
    yellow = np.array(door)[14:16, :, :]       # the yellow strip at the bottom of the door tile
    a[0:2, :, :] = yellow
    roof = Image.fromarray(a, "RGBA")

    # under it: dark concrete and gravel (the cave texture's gray rocks, darkened)
    rock = cave.crop((80, 96, 128, 128))        # gray rock cluster
    rock = darken(rock, 0.55)
    concrete = Image.new("RGBA", (16, 16), (52, 54, 64, 255))
    second = concrete.copy()
    second.alpha_composite(rock.crop((8, 4, 24, 20)))
    second = darken(second, 0.9)
    body = Image.new("RGBA", (16, 16), (34, 34, 42, 255))
    body.alpha_composite(darken(rock.crop((20, 10, 36, 26)), 0.7))
    window = Image.new("RGBA", (32, 32), (30, 30, 38, 255))
    window.alpha_composite(darken(rock.crop((8, 0, 40, 32)), 0.8))
    save(build_tileset(roof, second, body, window,
                       left_edge=edge_line((20, 20, 26)), right_edge=edge_line((20, 20, 26), side="right")),
         "subway_tiles.png")


def tiles_oscorp():
    """
    A factory floor: a steel walkway with yellow-and-black hazard stripes on top, the Power
    Station pack's machinery panels below, and inspection hatches for windows
    """
    ps = load(pack("Power-Station-Free-Tileset-Pixel-Art", "1 Tiles", "Tileset.png"))

    roof = Image.new("RGBA", (16, 16))
    a = np.array(roof)
    a[:, :] = (62, 68, 80, 255)
    a[0, :] = (190, 198, 210, 255)               # lit edge
    a[1:3, :] = (128, 136, 150, 255)
    for x in range(16):
        for y in range(3, 8):
            a[y, x] = (235, 190, 30, 255) if ((x + y) // 3) % 2 == 0 else (28, 28, 30, 255)
    a[8, :] = (30, 32, 38, 255)
    for x in (3, 12):
        a[11, x] = (150, 156, 168, 255)          # rivets
    roof = Image.fromarray(a, "RGBA")

    def panel(x, y):
        return darken(ps.crop((x, y, x + 16, y + 16)), 0.85)

    second = panel(32, 208)
    body = [panel(48, 224), panel(96, 208), panel(240, 224)]
    window = darken(ps.crop((128, 192, 160, 224)), 0.9)
    save(build_tileset(roof, second, body, window,
                       left_edge=edge_line((24, 26, 32)), right_edge=edge_line((24, 26, 32), side="right")),
         "oscorp_tiles.png")


def tiles_grid():
    techy = load(os.path.join(LOOSE, "techy-tiles-alpha.png"))
    circuit = techy.crop((96, 0, 144, 96))
    base = Image.new("RGBA", (16, 16), (4, 8, 20, 255))

    def circuit_tile(x, y, brightness=1.0):
        t = base.copy()
        t.alpha_composite(circuit.crop((x, y, x + 16, y + 16)))
        return darken(t, brightness)

    roof = circuit_tile(0, 0)
    a = np.array(roof)
    a[0, :] = (180, 250, 255, 255)
    a[1:3, :] = (40, 200, 255, 255)
    a[3, :] = (10, 90, 160, 255)
    roof = Image.fromarray(a, "RGBA")
    second = circuit_tile(16, 16)
    body = circuit_tile(16, 64, 0.85)
    window = Image.new("RGBA", (32, 32), (4, 8, 20, 255))
    window.alpha_composite(techy.crop((8, 8, 40, 40)))
    cyan = (40, 200, 255)
    save(build_tileset(roof, second, body, window,
                       left_edge=edge_line(cyan, 1), right_edge=edge_line(cyan, 1, "right")),
         "grid_tiles.png")


# ================================================================================
# backdrops
# ================================================================================

def numbered_layers(folder):
    files = [f for f in glob.glob(os.path.join(folder, "*.png")) if os.path.basename(f)[:-4].isdigit()]
    files.sort(key=lambda f: int(os.path.basename(f)[:-4]))
    # the last one in the futuristic city packs is a big flattened preview, not a layer
    return [load(f) for f in files if Image.open(f).size == (W, H)]


def save_layers(layers, prefix):
    for i, layer in enumerate(layers):
        save(layer, f"{prefix}{i + 1}.png")


def backdrops_future():
    fut = pack("craftpix-net-219100-free-futuristic-city-pixel-art-backgrounds")
    save_layers([cool(layer) for layer in numbered_layers(os.path.join(fut, "city 3"))], "future_day")
    save_layers([cool(layer) for layer in numbered_layers(os.path.join(fut, "city 1"))], "future_night")


def cool(image):
    """2099's palette: greens turn cyan-blue and pinks/reds turn violet, so it's all blues, grays and purples"""
    alpha = image.getchannel("A")
    hsv = np.array(image.convert("RGB").convert("HSV"), np.int32)
    h = hsv[..., 0]                                 # 0..255
    green = (h >= 40) & (h < 115)
    pink = (h >= 205) | (h < 20)
    h = np.where(green, 135, h)                     # cyan-blue
    h = np.where(pink, 190, h)                      # violet
    hsv[..., 0] = h
    hsv[..., 1] = np.where(pink | green, hsv[..., 1] * 0.85, hsv[..., 1])
    out = Image.fromarray(hsv.astype(np.uint8), "HSV").convert("RGBA")
    out.putalpha(alpha)
    return out


def backdrops_underwater():
    uw = pack("craftpix-net-917640-free-underwater-world-pixel-art-backgrounds")
    save_layers(numbered_layers(os.path.join(uw, "background 2")), "underwater")      # the mines


def backdrops_grid():
    ps = pack("Power-Station-Free-Tileset-Pixel-Art", "2 Background")
    circuit = load(os.path.join(LOOSE, "techy-bg.png"))
    for name, sky_tint, mix in (("day", (150, 200, 235), 0.45), ("night", (10, 14, 40), 0.3)):
        layers = [load(os.path.join(ps, name.capitalize(), f"{i}.png")) for i in range(1, 6)]
        # the sky becomes the circuit board, faded into the sky's own colors
        sky = layers[0]
        board = circuit.resize((W, int(circuit.height * W / circuit.width)), Image.NEAREST)
        board = tile_fill((W, H), board)
        a = arr(sky) * (1 - mix) + arr(board) * mix
        a[..., :3] = a[..., :3] * 0.85 + np.array(sky_tint) * 0.15
        a[..., 3] = 255
        layers[0] = img(a)
        # and the buildings pick up an electric blue
        for i in range(1, len(layers)):
            layers[i] = tint(layers[i], (40, 90, 200) if name == "day" else (20, 40, 120), 0.18)
        save_layers(layers, f"grid_{name}")


def backdrops_subway():
    """
    A subway tunnel doesn't really have layers, so this builds them: the dark cave tunnel at the
    back, then a station wall that goes by fast (pillars, screen doors, benches, exit signs) with
    handgrips hanging from the ceiling
    """
    seoul = pack("seoul-subway-mini-v1.0.0", "seoul-subway-mini")
    icon = lambda name, size=32: load(os.path.join(seoul, "icons", f"{size}x{size}", f"{name}.png"))
    door_tile = load(os.path.join(seoul, "tiles", "16x16", "screen_door_run.png"))
    floor_tile = load(os.path.join(seoul, "tiles", "16x16", "floor_platform.png"))

    # 1: the tunnel (the cave picture, darkened and cooled, squeezed down to a layer)
    cave = load(os.path.join(LOOSE, "png_bg.png")).resize((W, H), Image.LANCZOS)
    cave = tint(darken(cave, 1.25), (20, 22, 40), 0.25)
    a = arr(cave)
    a[..., 3] = 255
    save(img(a), "subway1.png")

    # 2: far wall of the tunnel, tiled tiles with lit signs every so often (slow)
    wall = Image.new("RGBA", (W, H))
    wall_band = Image.new("RGBA", (W, 120), (38, 40, 52, 255))
    tiles_row = tile_fill((W, 32), darken(floor_tile, 0.45))
    wall_band.alpha_composite(tiles_row, (0, 0))
    wall_band.alpha_composite(tiles_row, (0, 88))
    for x in range(40, W, 192):
        wall_band.alpha_composite(icon("exit_sign", 48), (x, 36))
    wall.alpha_composite(darken(wall_band, 0.8), (0, 120))
    save(wall, "subway2.png")

    # 3: the station going by (faster): pillars, screen doors, benches, handgrips
    station = Image.new("RGBA", (W, H))
    door = tile_fill((64, 96), door_tile)
    for i, x in enumerate(range(0, W, 144)):
        # a pillar
        pillar = Image.new("RGBA", (20, H - 20), (70, 72, 86, 255))
        pa = np.array(pillar)
        pa[:, :3] = (95, 98, 112, 255)
        pa[:, -3:] = (45, 46, 58, 255)
        station.alpha_composite(Image.fromarray(pa, "RGBA"), (x, 0))
        # screen doors and a bench between pillars
        station.alpha_composite(door, (x + 34, H - 20 - 96 - 24))
        station.alpha_composite(icon("bench_metro", 48), (x + 92, H - 20 - 48 - 22))
        # handgrips from the ceiling
        for gx in (x + 40, x + 70, x + 100):
            station.alpha_composite(icon("handgrip", 16).resize((24, 24), Image.NEAREST), (gx, 8 + (gx // 7) % 6))
    rail = Image.new("RGBA", (W, 6), (110, 112, 126, 255))
    station.alpha_composite(rail, (0, 4))
    station = darken(station, 0.7)
    save(station, "subway3.png")


def backdrops_oscorp():
    """
    Oscorp's chemical lab (like Spider-Man Unlimited's): a dim steel back wall with big pipes
    running along it and down into a glowing green chemical channel, then the chemical rigs and
    factory machines with their liquids all turned chemical green, then a few low vats close by.
    Kept dark and low-contrast so the hazards in front stand out. (The green gas rising out of
    the vats is drawn by the game, in front of the middle layer)
    """
    lab = glob.glob(pack("factory asset v.2 - chemical lab", "*.png"))
    by_name = {os.path.basename(f): load(f) for f in lab}
    ps = pack("Power-Station-Free-Tileset-Pixel-Art", "3 Objects")

    def greenify(image):
        # any coloured liquid or light (orange, cyan, pink, red...) becomes chemical green;
        # the grey steel stays grey
        a = arr(image)
        rgb = a[..., :3] / 255
        mx, mn = rgb.max(axis=2), rgb.min(axis=2)
        sat = np.where(mx > 0, (mx - mn) / np.maximum(mx, 1e-6), 0)
        coloured = (sat > 0.25) & (a[..., 3] > 0)
        light = (mx + mn) / 2
        green = np.stack([0.35 * light, 0.55 + 0.45 * light, 0.3 * light], axis=2) * np.minimum(1, mx[..., None] * 1.1)
        rgb = np.where(coloured[..., None], green, rgb)
        a[..., :3] = rgb * 255
        return img(a)

    # 1: the back wall
    wall = np.zeros((H, W, 4), np.float32)
    wall[..., 3] = 255
    wall[..., :3] = (34, 38, 44)
    # big wall panels with seams, and a lighter band of panels up top
    for x in range(0, W, 72):
        wall[:, x:x + 2, :3] = (24, 27, 32)
        wall[:, x + 2, :3] = (46, 51, 58)
    for y in (88, 176):
        wall[y:y + 2, :, :3] = (24, 27, 32)
        wall[y + 2, :, :3] = (46, 51, 58)
    # a green glow coming up from the chemical channel along the floor
    for y in range(H):
        glow = max(0.0, (y - 150) / (H - 150)) ** 2
        wall[y, :, :3] = wall[y, :, :3] * (1 - 0.6 * glow) + np.array((60, 140, 60)) * 0.6 * glow

    def pipe(a, x0, y0, x1, y1, r, color):
        # a straight pipe (horizontal or vertical) with a highlight and shadow down its length
        color = np.array(color, np.float32)
        if y0 == y1:
            for k in range(-r, r + 1):
                shade = 1.25 if k == -r + 1 else 0.6 if k >= r - 1 else 1.0
                a[y0 + k, x0:x1, :3] = color * shade
            # flanges every so often
            for x in range(x0 + 20, x1, 64):
                a[y0 - r - 2:y0 + r + 3, x:x + 4, :3] = color * 0.75
        else:
            for k in range(-r, r + 1):
                shade = 1.25 if k == -r + 1 else 0.6 if k >= r - 1 else 1.0
                a[y0:y1, x0 + k, :3] = color * shade
            for y in range(y0 + 24, y1, 56):
                a[y:y + 4, x0 - r - 2:x0 + r + 3, :3] = color * 0.75

    steel = (70, 82, 84)
    pipe(wall, 0, 42, W, 42, 10, steel)               # two big pipes along the top...
    pipe(wall, 0, 66, W, 66, 4, (60, 74, 70))
    for x in (52, 196, 340, 484):                     # ...dropping down into the channel
        pipe(wall, x, 42, x, H - 34, 7, steel)
        wall[30:55, x - 10:x + 11, :3] = np.array(steel) * 0.8      # the joint where they meet
    # the channel of green chemicals along the floor, with a hazard band above it
    for y in range(H - 34, H):
        wall[y, :, :3] = (36, 112, 50) if y > H - 30 else (20, 54, 28)
    stripe = H - 44
    for x in range(W):
        for y in range(stripe, stripe + 8):
            wall[y, x, :3] = (120, 105, 40) if ((x + y) // 6) % 2 == 0 else (26, 26, 28)
    save(img(wall), "oscorp1.png")

    # 2: the big chemical rigs and the factory machines between them, liquids gone green, pushed
    # back into the haze
    rig = by_name.get("Sprite-0011.png")
    layer2 = Image.new("RGBA", (W, H))
    deco = {os.path.basename(f): load(f) for f in glob.glob(os.path.join(ps, "2 Decoration", "*.png"))}
    big = sorted(deco.values(), key=lambda d: -d.width * d.height)[:3]
    for i, (thing, x) in enumerate(zip(big, (W // 2 - 70, W - 60, 230))):
        thing = thing.resize((thing.width * 2, thing.height * 2), Image.NEAREST)
        # the machines keep their shapes but lose their colours (steel grey)
        ta = arr(thing)
        grey = ta[..., :3].mean(axis=2, keepdims=True)
        ta[..., :3] = grey * np.array((0.9, 1.0, 0.95))
        layer2.alpha_composite(img(ta), (x - thing.width // 2, H - thing.height - 30))
    layer2 = greenify(layer2)
    if rig:
        rig = rig.resize((int(rig.width * 0.55), int(rig.height * 0.55)), Image.NEAREST)
        rig = greenify(rig)
        layer2.alpha_composite(rig, (10, H - rig.height - 30))
        layer2.alpha_composite(rig, (W // 2 + 40, H - rig.height - 30))
    layer2 = tint(darken(layer2, 0.6), (34, 52, 44), 0.5)
    save(layer2, "oscorp2.png")

    # 3: a few low vats close by, only along the bottom, joined by a pipe
    layer3 = Image.new("RGBA", (W, H))
    l3 = np.zeros((H, W, 4), np.float32)
    pipe_y = H - 22
    l3[pipe_y - 5:pipe_y + 6, :, 3] = 255
    pipe(l3, 0, pipe_y, W, pipe_y, 5, (52, 62, 62))
    layer3.alpha_composite(img(l3))
    vats = [by_name[n] for n in ("part-0003.png", "part-0001.png", "part-0007.png") if n in by_name]
    for i, x in enumerate((60, 330)):
        vat = greenify(vats[i % len(vats)])
        layer3.alpha_composite(vat, (x, H - vat.height + 6))
    layer3 = tint(darken(layer3, 0.55), (30, 50, 40), 0.35)
    save(layer3, "oscorp3.png")


# ================================================================================
# sprites
# ================================================================================

SOLDIER = load(os.path.join(TEXTURES, "task_force_soldier.png"))
PYLON = load(os.path.join(TEXTURES, "task_force_pylon.png"))


def soldier_venom():
    """
    Symbiote task force: glossy black (the shine keeps the shape readable), white eyes and the
    Venom grin on the helmet, and a thin pale outline so they don't vanish against the night city
    """
    a = arr(SOLDIER)
    out = a.copy()
    lum = (a[..., 0] * 0.3 + a[..., 1] * 0.59 + a[..., 2] * 0.11) / 255
    visible = a[..., 3] > 0
    shade = np.clip(lum * 1.4, 0, 1)
    out[..., 0] = 8 + shade * 60
    out[..., 1] = 8 + shade * 58
    out[..., 2] = 14 + shade * 82
    out[~visible] = a[~visible]
    sheet = img(out)

    # the grin and eyes go on each frame's head: the head is the top of the figure
    o = np.array(sheet)
    cell = 64
    for row in range(SOLDIER.height // cell):
        for col in range(SOLDIER.width // cell):
            x0, y0 = col * cell, row * cell
            alpha = o[y0:y0 + cell, x0:x0 + cell, 3]
            ys, xs = np.nonzero(alpha)
            if len(ys) == 0:
                continue
            top = ys.min()
            head = xs[ys <= top + 3]
            if len(head) == 0:
                continue
            hx = int(head.min())            # they face left: the face is the left side of the head
            # eyes: a white slash
            for dx, dy in ((1, 3), (2, 3), (3, 4), (2, 4)):
                x, y = x0 + hx + dx, y0 + top + dy
                if alpha[top + dy, hx + dx] > 0:
                    o[y, x] = (245, 245, 250, 255)
            # grin: jagged white teeth along the jaw
            for i, dx in enumerate(range(0, 6)):
                y = y0 + top + 7 + (i % 2)
                x = x0 + hx + dx
                if 0 <= top + 7 + (i % 2) < cell and alpha[top + 7 + (i % 2), hx + dx] > 0:
                    o[y, x] = (240, 240, 240, 255)
            # a lick of red tongue
            if alpha[top + 9, hx + 1] > 0:
                o[y0 + top + 9, x0 + hx + 1] = (200, 30, 50, 255)
    sheet = outline(Image.fromarray(o, "RGBA"), (205, 210, 235), 170, cell=(64, 64))
    save(sheet, "venom_soldier.png")


def soldier_future():
    """2099 task force: white armor with cyan lights instead of navy and red"""
    def fn(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        if s > 0.35 and (h < 0.08 or h > 0.9):      # the red trim -> cyan glow
            return colorsys.hls_to_rgb(0.5, min(1, l * 1.4 + 0.15), 1.0)
        return colorsys.hls_to_rgb(0.6, min(0.92, 0.35 + l * 1.6), 0.18)
    save(outline(recolor(SOLDIER, fn), (20, 30, 60), 200, cell=(64, 64)), "future_soldier.png")


def pylon_sheet(frames, size):
    """Six frames, 2 across and 3 down"""
    w, h = size
    sheet = Image.new("RGBA", (w * 2, h * 3))
    for i in range(6):
        f = frames[i % len(frames)]
        sheet.alpha_composite(f, ((i % 2) * w, (i // 2) * h))
    return sheet


def pylons():
    # symbiote pod: the 2x2 sheet's 4 frames, played 0 1 2 3 2 1
    pod = load(os.path.join(LOOSE, "symbiotepod.png"))
    frames = [pod.crop(((i % 2) * 32, (i // 2) * 32, (i % 2) * 32 + 32, (i // 2) * 32 + 32)) for i in range(4)]
    frames = [outline(f, (150, 150, 175), 120) for f in frames]
    save(pylon_sheet([frames[i] for i in (0, 1, 2, 3, 2, 1)], (32, 32)), "venom_pod.png")

    # recolored task force pylons
    def neon(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        if s > 0.3:
            return colorsys.hls_to_rgb(0.55 if h < 0.15 or h > 0.85 else 0.74, min(1, l * 1.25), 1)
        return colorsys.hls_to_rgb(0.62, min(1, l * 1.3 + 0.08), 0.2)
    save(recolor(PYLON, neon), "future_pylon.png")

    def algae(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        return colorsys.hls_to_rgb(0.42 if s > 0.3 else 0.48, l * 0.85, min(1, s * 0.7 + 0.15))
    save(recolor(PYLON, algae), "underwater_pylon.png")

    def electric(r, g, b):
        h, l, s = colorsys.rgb_to_hls(r, g, b)
        if s > 0.3:
            return colorsys.hls_to_rgb(0.15, min(1, l * 1.3 + 0.1), 1)     # warning yellow lights
        return colorsys.hls_to_rgb(0.6, l * 0.9, 0.45)
    save(recolor(PYLON, electric), "grid_pylon.png")

    # Oscorp: chemical tanks, shrunk to about a pylon's height (64 world units), one per frame
    lab = {os.path.basename(f): load(f) for f in glob.glob(pack("factory asset v.2 - chemical lab", "*.png"))}
    tanks = []
    for name in ("part-0002.png", "part-0003.png", "part-0004.png", "part-0011.png", "part-0009.png", "part-0001.png"):
        if name in lab:
            t = crop_to_content(lab[name])
            scale = 66 / t.height
            t = t.resize((max(1, round(t.width * scale)), 66), Image.LANCZOS)
            frame = Image.new("RGBA", (48, 66))
            frame.alpha_composite(t, ((48 - t.width) // 2, 0))
            tanks.append(frame)
    save(pylon_sheet(tanks, (48, 66)), "oscorp_tank.png")

    # subway: a turnstile on the track (ground), stalactites from the tunnel roof (falling)
    seoul = pack("seoul-subway-mini-v1.0.0", "seoul-subway-mini")
    turnstile = load(os.path.join(seoul, "icons", "32x32", "turnstile.png"))
    save(pylon_sheet([turnstile], (32, 32)), "subway_turnstile.png")

    # stalactite, drawn here in the cave picture's colors (its background isn't transparent, so
    # one can't be cut out cleanly): a jagged spike, lit from the left
    frame = Image.new("RGBA", (32, 64))
    fa = np.array(frame)
    rng = np.random.default_rng(7)
    for y in range(1, 62):
        half = 11 * (1 - y / 62) ** 0.85 + 0.5
        wobble = rng.integers(-1, 2) if y % 3 == 0 else 0
        left, right = int(16 - half + wobble), int(16 + half + wobble)
        for x in range(max(0, left), min(32, right + 1)):
            t = (x - left) / max(1, right - left)
            shade = 0.95 - 0.55 * t + rng.uniform(-0.06, 0.06)
            fa[y, x] = (int(118 * shade), int(112 * shade), int(140 * shade), 255)
        if right - left > 2:
            fa[y, left] = (150, 146, 172, 255)         # lit edge
    frame = outline(Image.fromarray(fa, "RGBA"), (18, 16, 24), 255)
    save(pylon_sheet([frame], (32, 64)), "subway_stalactite.png")
    # once one lands it smashes into a heap of rubble on the track (something to jump)
    from PIL import ImageDraw
    rubble = Image.new("RGBA", (40, 32))
    draw = ImageDraw.Draw(rubble)
    rng = np.random.default_rng(11)
    # (center x, center y, size) of each chunk: big ones at the bottom, smaller on top
    chunks = [(8, 26, 8), (20, 25, 10), (32, 26, 8), (13, 17, 7), (26, 17, 8), (20, 9, 6), (5, 28, 4), (36, 28, 4)]
    for cx, cy, size in chunks:
        sides = rng.integers(5, 8)
        angle0 = rng.uniform(0, 2 * np.pi)
        points = []
        for k in range(sides):
            angle = angle0 + 2 * np.pi * k / sides
            r = size * rng.uniform(0.7, 1.0)
            points.append((cx + r * np.cos(angle), cy + r * 0.8 * np.sin(angle)))
        shade = rng.uniform(0.6, 0.9)
        draw.polygon(points, fill=(int(118 * shade), int(112 * shade), int(140 * shade), 255))
        # light on the upper left of each chunk
        draw.line(points[:2], fill=(150, 146, 172, 255))
    ra = np.array(rubble)
    ra[31, :, 3] = np.where(ra[30, :, 3] > 0, 255, 0)            # flat on the ground
    rubble = outline(Image.fromarray(ra, "RGBA"), (18, 16, 24), 255)
    save(pylon_sheet([rubble], (40, 32)), "subway_rubble.png")


def backdrops_venom():
    """
    VenomWorld: New York swallowed by the symbiote. Its skylines go dark gray in a heavy haze
    (sickly green-gray by day, burning orange-red at dusk, near black at night), with black
    tendrils crawling over the buildings, and the symbiote task force swarming far off in the sky
    (small, dark and slow) so they're never mistaken for real ones
    """
    def lum_of(a):
        return (a[..., 0] * 0.3 + a[..., 1] * 0.59 + a[..., 2] * 0.11) / 255

    def sky(layer, top, bottom):
        a = arr(layer)
        lum = lum_of(a)
        visible = a[..., 3] > 0
        lum = (lum - lum[visible].mean()) if visible.any() else lum
        t = np.linspace(0, 1, a.shape[0])[:, None, None]
        grad = np.array(top, np.float32) * (1 - t) + np.array(bottom, np.float32) * t
        a[..., :3] = np.clip(grad * (1 + lum[..., None] * 0.9), 0, 255)
        return img(a)

    def buildings(layer, depth, haze, dark, window):
        """depth 0 = farthest (lost in the haze), 1 = nearest (darkest)"""
        a = arr(layer)
        lum = lum_of(a)
        visible = a[..., 3] > 0
        mean = lum[visible].mean() if visible.any() else 0.5
        k = 0.5 + 0.5 * depth
        base = np.array(haze, np.float32) * (1 - k) + np.array(dark, np.float32) * k
        color = base * np.clip(1 + (lum - mean)[..., None] * 0.9, 0.6, 1.3)
        # windows: pixels much brighter than the wall around them glow faintly
        def box(v):
            return np.array(Image.fromarray(np.clip(v * 255, 0, 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(3)),
                            np.float32) / 255
        weight = box(visible.astype(np.float32))
        blur = box(lum * visible) / np.maximum(weight, 1e-3)
        lit = (((lum - blur) > 0.12) & (weight > 0.97))[..., None]     # not the edges against the sky
        color = np.where(lit, color * 0.55 + np.array(window, np.float32) * 0.45, color)
        a[..., :3] = np.clip(color, 0, 255)
        return img(a)

    def tendrils(layer, depth, seed, color):
        """Thick black symbiote tendrils climbing up the buildings on a layer and draping over their tops"""
        from PIL import ImageDraw
        rng = np.random.default_rng(seed)
        a = arr(layer)
        solid = a[..., 3] > 200
        if solid.sum() < 500:
            return layer
        mask = Image.new("L", layer.size)
        draw = ImageDraw.Draw(mask)
        h = a.shape[0]
        tops = [(x, int(np.argmax(solid[:, x]))) for x in range(0, a.shape[1]) if solid[:, x].any()]
        width0 = 3 + 6 * depth
        for _ in range(int(5 + 9 * depth)):
            if rng.random() < 0.6:
                # climbing up from the bottom of the layer
                x, y = float(rng.uniform(0, a.shape[1])), float(h + 2)
                angle = -np.pi / 2 + rng.normal(0, 0.35)
                length = int(rng.uniform(0.4, 0.9) * h)
            else:
                # draped over a rooftop, hanging down its face
                x, y = map(float, tops[rng.integers(len(tops))])
                angle = np.pi / 2 + rng.normal(0, 0.3)
                length = int(rng.uniform(30, 90) * (0.6 + 0.6 * depth))
            turn = 0.0
            for step in range(length):
                frac = step / length
                turn = turn * 0.95 + rng.normal(0, 0.02)
                angle += turn
                nx, ny = x + np.cos(angle) * 1.5, y + np.sin(angle) * 1.5
                w = max(1, width0 * (1 - frac) ** 0.6)
                draw.ellipse((nx - w / 2, ny - w / 2, nx + w / 2, ny + w / 2), fill=255)
                x, y = nx, ny
                if rng.random() < 0.02 and w > 2:          # a thinner offshoot
                    bx, by = x, y
                    ba = angle + rng.choice((-1, 1)) * rng.uniform(0.6, 1.3)
                    bw = w * 0.55
                    for bstep in range(int(rng.uniform(15, 45))):
                        ba += rng.normal(0, 0.06)
                        bx, by = bx + np.cos(ba) * 1.5, by + np.sin(ba) * 1.5
                        bw = max(1, bw * 0.97)
                        draw.ellipse((bx - bw / 2, by - bw / 2, bx + bw / 2, by + bw / 2), fill=255)
        m = np.array(mask) > 0
        # only on the buildings (a pixel past their edges, so they wrap over roofs)
        grown = solid.copy()
        grown[1:] |= solid[:-1]; grown[:, 1:] |= solid[:, :-1]; grown[:, :-1] |= solid[:, 1:]
        m &= grown
        # a glossy edge on the upper left side, so they read as wet and round
        edge = m & ~np.roll(m, 1, 0) | m & ~np.roll(m, 1, 1)
        a[m, :3] = color
        a[m, 3] = 255
        a[edge, :3] = np.minimum(255, np.array(color) + 34 + 20 * depth)
        return img(a)

    flyer = SOLDIER.crop((128, 64, 192, 128))        # the jump frame
    def far_flyers(sky_layer, color, seed):
        rng = np.random.default_rng(seed)
        out = sky_layer.copy()
        shape = np.array(flyer)[..., 3] > 0
        for _ in range(16):
            scale = rng.uniform(0.18, 0.32)
            w = max(4, int(64 * scale))
            f = Image.fromarray(np.where(shape[..., None], np.array((*color, 255), np.uint8),
                                         np.zeros(4, np.uint8)), "RGBA").resize((w, w), Image.NEAREST)
            fa = np.array(f)
            fa[w // 4, w // 3] = (200, 30, 40, 255)          # a red glint for an eye
            out.alpha_composite(Image.fromarray(fa, "RGBA"),
                                (int(rng.uniform(0, W - w)), int(rng.uniform(15, H * 0.42))))
        return out

    #        name     source  n  sky top          sky bottom       haze             dark          windows        tendrils     flyers
    sets = (("day",   "day",  6, (104, 112, 98),  (160, 166, 142), (112, 118, 106), (30, 32, 34), (170, 182, 140), (6, 6, 8), (40, 42, 40)),
            ("dusk",  "dawn", 6, (110, 28, 16),   (232, 104, 40),  (128, 62, 44),   (26, 22, 24), (255, 130, 50),  (6, 4, 6), (40, 12, 10)),
            ("night", "night", 5, (8, 8, 12),     (38, 34, 44),    (40, 38, 48),    (12, 12, 16), (120, 28, 36),   (1, 1, 3), (4, 4, 6)))
    for name, source, count, top, bottom, haze, dark, window, tendril, flyer_color in sets:
        for i in range(1, count + 1):
            layer = load(os.path.join(TEXTURES, f"{source}{i}.png"))
            if i == 1:
                layer = far_flyers(sky(layer, top, bottom), flyer_color, i + len(name))
            else:
                depth = (i - 2) / max(1, count - 2)
                layer = buildings(layer, depth, haze, dark, window)
                if depth > 0.3:
                    layer = tendrils(layer, depth, 17 * i + len(name), tendril)
            save(layer, f"venom_{name}{i}.png")


def tiles_venom():
    """New York's tileset gone dark gray, its windows dim"""
    a = arr(CITY)
    lum = (a[..., 0] * 0.3 + a[..., 1] * 0.59 + a[..., 2] * 0.11) / 255
    g = 14 + lum ** 1.15 * 120
    a[..., 0] = g
    a[..., 1] = g
    a[..., 2] = g * 1.06 + 3
    save(img(a), "venom_tiles.png")


def venom_goo():
    """
    Black symbiote goo for VenomWorld's tiles (puddles and blobs from the slime packs), and the
    flying goo that replaces its pumpkin bombs (the blob slime with its red eye)
    """
    def black(image, sheen=70):
        a = arr(image)
        lum = (a[..., 0] * 0.3 + a[..., 1] * 0.59 + a[..., 2] * 0.11) / 255
        red_eye = (a[..., 0] > 150) & (a[..., 1] < 90)
        a[..., 0] = np.where(red_eye, 220, 6 + lum ** 1.5 * sheen)
        a[..., 1] = np.where(red_eye, 30, 6 + lum ** 1.5 * (sheen - 4))
        a[..., 2] = np.where(red_eye, 40, 12 + lum ** 1.5 * (sheen + 26))
        return img(a)

    # building goo, all cut from slime.png (black and glossy), a strip of 32x48 cells:
    #   0-2: three slices of one long drippy mass, laid one after another along a roof so the
    #        whole roof is covered
    #   3-5: the whole slime shrunk to a tile, splattered over the walls near the top
    mass = black(crop_to_content(load(os.path.join(LOOSE, "slime.png"))), 38)
    long = mass.resize((96, 48), Image.LANCZOS)
    cells = [long.crop((i * 32, 0, i * 32 + 32, 48)) for i in range(3)]
    for width, flip in ((32, False), (28, True), (24, False)):
        splat = mass.resize((width, int(width * mass.height / mass.width)), Image.LANCZOS)
        if flip:
            splat = splat.transpose(Image.FLIP_LEFT_RIGHT)
        cell = Image.new("RGBA", (32, 48))
        cell.alpha_composite(splat, ((32 - width) // 2, 4))
        cells.append(cell)
    strip = Image.new("RGBA", (32 * len(cells), 48))
    for i, cell in enumerate(cells):
        strip.alpha_composite(cell, (i * 32, 0))
    save(strip, "venom_goo.png")

    # flying goo (VenomWorld's pumpkin bombs): the Tiny_Slime pack's 2-frame slime, 32x16 frames
    tiny = load(pack("Tiny_Slime", "Slime", "slime.png"))
    save(outline(black(tiny, 90), (150, 150, 175), 140, cell=(32, 16)), "venom_flying_goo.png")

    # the symbiote soldiers' bullets: the blob slime with its red eye, 4 frames of 32x25 it
    # wobbles through (drawn small, about the size of a bullet)
    frames = sorted(glob.glob(pack("Slime", "Individual Sprites", "slime*.png")),
                    key=lambda f: int(os.path.basename(f)[5:-4]))[:4]
    sheet = Image.new("RGBA", (32 * len(frames), 25))
    for i, f in enumerate(frames):
        sheet.alpha_composite(black(load(f), 90), (i * 32, 0))
    save(outline(sheet, (150, 150, 175), 140, cell=(32, 25)), "venom_bullet.png")


def venom_slime():
    # the green slime, made black and glossy, small enough to sit along a roof edge
    s = load(os.path.join(LOOSE, "slime.png"))
    s = crop_to_content(s)
    a = arr(s)
    lum = a[..., 1] / 255
    a[..., 0] = 6 + lum ** 2 * 70
    a[..., 1] = 6 + lum ** 2 * 66
    a[..., 2] = 12 + lum ** 2 * 96
    s = img(a).resize((48, int(48 * s.height / s.width)), Image.LANCZOS)
    save(s, "venom_slime.png")


# where each frame is on the SNES Oscorp Guard sheets (both have the same layout): x, y, w, h
GUARD_BOXES = [
    (2, 2, 48, 63),                                                                     # 0 stand
    (2, 67, 32, 64), (35, 67, 48, 64), (84, 67, 64, 64), (149, 67, 32, 64),
    (182, 67, 48, 64), (231, 67, 48, 64),                                               # 1-6 run
    (2, 133, 64, 64), (67, 133, 64, 64), (133, 133, 64, 64), (198, 133, 64, 64),
    (264, 133, 64, 64), (329, 133, 64, 64),                                             # 7-12 fire punch
    (2, 199, 48, 48), (51, 199, 80, 48),                                                # 13 crouch, 14 lunging punch
    (2, 315, 48, 64), (51, 315, 64, 48),                                                # 15 hit, 16 knocked flying
]

# which of those go in each cell of the game's guard sheet (see SoldierArt.Guard in StageArt.cs)
GUARD_CELLS = [1, 2, 3, 4, 5, 6,     # 0-5 run
               0,                    # 6 stand
               13,                   # 7 duck
               15,                   # 8 jump
               16,                   # 9 hurt (knocked away)
               8, 12, 10,            # 10-12 aiming level / up / down (charging a fire punch)
               13, 14]               # 13 punch wind-up (crouched), 14 punch (lunging, fist out)
GUARD_CELL = (112, 72)

# the flying guard's frames on the sheets: aiming, firing, after, and (first in the game's sheet)
# hovering with the gun lowered
GUARD_FLYER_BOXES = [(2, 545, 50, 80), (2, 381, 64, 80), (2, 463, 64, 80), (67, 463, 64, 80)]
GUARD_HEAD_X = 64                    # every frame's helmet lines up here, facing left


def guards():
    """
    The Oscorp guards from the SNES Spider-Man sheets (ripped by Neon Streak): flipped to face
    left, background removed, each frame lined up by its helmet with the feet on the bottom of
    a 112x72 cell, 8 cells across
    """
    for source, name in (("oscorp_guard_sheet.png", "oscorp_guard.png"),
                         ("oscorp_guard_beta_sheet.png", "oscorp_guard_beta.png")):
        sheet = arr(load(os.path.join(HERE, source)))
        cw, ch = GUARD_CELL
        out = Image.new("RGBA", (cw * 8, ch * ((len(GUARD_CELLS) + 7) // 8)))
        for cell, index in enumerate(GUARD_CELLS):
            x, y, w, h = GUARD_BOXES[index]
            a = sheet[y:y + h, x:x + w].copy()
            background = np.all(a[..., :3] == (64, 32, 64), axis=2)
            a[background] = 0
            a = a[:, ::-1]                                  # face left
            visible = a[..., 3] > 0
            rows = np.nonzero(visible.any(axis=1))[0]
            top = rows[0]
            head = np.nonzero(visible[top:top + 8].any(axis=0))[0]
            head_x = (head[0] + head[-1]) / 2
            frame = img(a)
            px = int(round(GUARD_HEAD_X - head_x)) + (cell % 8) * cw
            py = (cell // 8) * ch + ch - h
            out.alpha_composite(frame, (max((cell % 8) * cw, px), py))
        save(outline(out, (20, 18, 26), 160, cell=GUARD_CELL), name)

    # the flying guards with their bazookas: 72x72 cells, 4 across: hovering (gun lowered),
    # aiming, firing (muzzle flash), just after
    for source, name in (("oscorp_guard_sheet.png", "oscorp_guard_flyer.png"),
                         ("oscorp_guard_beta_sheet.png", "oscorp_guard_beta_flyer.png")):
        sheet = arr(load(os.path.join(HERE, source)))
        out = Image.new("RGBA", (72 * 4, 72))
        head_target = None
        for cell, (x, y, w, h) in enumerate(GUARD_FLYER_BOXES):
            a = sheet[y:y + h, x:x + w].copy()
            a[np.all(a[..., :3] == (64, 32, 64), axis=2)] = 0
            a = a[:, ::-1]
            visible = a[..., 3] > 0
            bottom = np.nonzero(visible.any(axis=1))[0][-1]
            top = np.nonzero(visible.any(axis=1))[0][0]
            head = np.nonzero(visible[top + 4:top + 14].any(axis=0))[0]      # under the antenna
            head_x = (head[0] + head[-1]) / 2
            if head_target is None:
                head_target = head_x + 4
            out.alpha_composite(img(a), (cell * 72 + int(round(head_target - head_x)), 70 - bottom))
        save(outline(out, (20, 18, 26), 160, cell=(72, 72)), name)


def train():
    """The engine (turned to face left, the way it's coming) and the two kinds of car, side by side"""
    engine = crop_to_content(first_frame(os.path.join(LOOSE, "train_engine.gif"))).transpose(Image.FLIP_LEFT_RIGHT)
    passenger = crop_to_content(first_frame(os.path.join(LOOSE, "passenger_car.gif")))
    cargo = crop_to_content(first_frame(os.path.join(LOOSE, "cargo_car.gif")))
    # one strip, each part bottom-aligned in its own cell (StageArt.cs knows the cells):
    # engine 39x26 at x 0, passenger car 51x20 at x 40, cargo car 51x20 at x 92
    sheet = Image.new("RGBA", (40 + 52 + 52, 26))
    sheet.alpha_composite(engine, (0, 26 - engine.height))
    sheet.alpha_composite(passenger, (40, 26 - passenger.height))
    sheet.alpha_composite(cargo, (92, 26 - cargo.height))
    save(sheet, "subway_train.png")
    print("  train parts were", engine.size, passenger.size, cargo.size)


def transitions():
    """
    The stage-change cutscenes' art and the Grid's lightning:
      portal.png    - the free "Portal" pack (Originals/Portal, by Kroote: free for personal or
                      commercial use), its 16 300x300 frames halved to 150x150, 8 across, 2 down
      grid_beam.png - Lightning_Cyan.png's two bolts growing over 6 frames (100x175 cells), turned
                      a quarter so they shoot right to left: 175x100 cells, 6 across, 2 down
    """
    frames = sorted(glob.glob(os.path.join(HERE, "Portal", "MegaPortal*.png")))
    sheet = Image.new("RGBA", (150 * 8, 150 * 2))
    for i, f in enumerate(frames):
        frame = load(f).resize((150, 150), Image.NEAREST)
        sheet.alpha_composite(frame, (i % 8 * 150, i // 8 * 150))
    save(sheet, "portal.png")

    bolts = load(os.path.join(HERE, "Lightning_Cyan.png"))
    sheet = Image.new("RGBA", (175 * 6, 100 * 2))
    for row in range(2):
        for col in range(6):
            cell = bolts.crop((col * 100, row * 175, col * 100 + 100, row * 175 + 175))
            sheet.alpha_composite(cell.rotate(-90, expand=True), (col * 175, row * 100))
    save(sheet, "grid_beam.png")

    # the portal to VenomWorld: the same machine, its light turned red
    def redden(r, g, b):
        h, l, sat = colorsys.rgb_to_hls(r, g, b)
        if 0.45 < h < 0.75 and sat > 0.2:
            return colorsys.hls_to_rgb(0.99, l, min(1, sat * 1.05))
        return r, g, b
    save(recolor(load(os.path.join(OUT, "portal.png")), redden), "portal_red.png")

    # the tentacles that drag him through (tentacle4.png: 5 of them, 120x96 cells, base at the
    # bottom): black symbiote ones for VenomWorld, and robotic blue spider legs for 2099
    tentacles = arr(load(os.path.join(HERE, "tentacle4.png")))
    lum = tentacles[..., :3].astype(np.float32).mean(axis=2) / 255
    visible = tentacles[..., 3] > 0
    lum = lum / max(1e-3, lum[visible].max())

    black_t = tentacles.copy()
    shade = (0.08 + 0.32 * lum ** 1.5)[..., None]
    black_t[..., :3] = np.clip(np.array([150, 140, 190]) * shade, 0, 255)
    save(outline(img(black_t), (90, 20, 30), 110, cell=(120, 96)), "tentacles_symbiote.png")

    tech = tentacles.copy()
    ramp = np.array([16, 26, 58]) + (np.array([96, 140, 205]) - np.array([16, 26, 58])) * lum[..., None] ** 1.4
    tech[..., :3] = np.clip(ramp, 0, 255)
    # segments: a dark joint every 10 pixels down its length, with a cyan light on it
    rows = np.arange(tech.shape[0])[:, None]
    joint = (rows % 10 < 2) & visible
    tech[joint, :3] = (18, 28, 52)
    light = (rows % 10 == 5) & visible & (lum > 0.45)
    tech[light, :3] = (120, 255, 255)
    save(outline(img(tech), (10, 20, 40), 200, cell=(120, 96)), "tentacles_tech.png")

    # the missile in the bay (Originals/Missile, 8 frames of its engine lighting): stood on end,
    # nose up, cropped to the same box, 8 across
    frames = []
    for i in range(8):
        f = arr(load(os.path.join(HERE, "Missile", f"missile_{i}.png")))
        if f.shape[2] == 3:
            f = np.dstack([f, np.full(f.shape[:2], 255, np.uint8)])
        white = np.all(f[..., :3] == 255, axis=2)
        f[white] = 0
        frames.append(f)
    union = np.zeros(frames[0].shape[:2], bool)
    for f in frames:
        union |= f[..., 3] > 0
    ys, xs = np.nonzero(union)
    box = (xs.min(), ys.min(), xs.max() + 1, ys.max() + 1)
    upright = [img(f).crop(box).rotate(90, expand=True) for f in frames]
    w, h = upright[0].size
    sheet = Image.new("RGBA", (w * 8, h))
    for i, f in enumerate(upright):
        sheet.alpha_composite(f, (i * w, 0))
    save(sheet, "missile.png")
    print("missile frame", w, h)


if __name__ == "__main__":
    tiles_future()
    tiles_underwater()
    tiles_subway()
    tiles_oscorp()
    tiles_grid()
    backdrops_future()
    backdrops_underwater()
    backdrops_grid()
    backdrops_subway()
    backdrops_oscorp()
    backdrops_venom()
    tiles_venom()
    venom_goo()
    soldier_venom()
    soldier_future()
    pylons()
    venom_slime()
    guards()
    train()
    transitions()


def break_in_wall():
    """
    The wall at the end of the subway tunnel that Spider-Man slingshots through into Doc Ock's
    base under the bay (Originals/UnderwaterWall/underwater_tiles.png): rows of its brick tile in
    a brick bond (every other row shifted half a tile), with a grate low down. 144 wide (3 tiles),
    240 tall; the game draws it at 2x, so it fills the screen top to bottom
    """
    tiles = load(os.path.join(HERE, "UnderwaterWall", "underwater_tiles.png"))
    brick = tiles.crop((32, 80, 80, 96))          # 48x16
    grate = tiles.crop((32, 160, 64, 192))        # 32x32
    W2, H2 = 144, 240
    wall = Image.new("RGBA", (W2, H2))
    for row in range(H2 // 16):
        for x in range(0, W2, 48):
            wall.alpha_composite(brick, (x, row * 16))
    wall.alpha_composite(grate, (W2 // 2 - 16, H2 - 64))
    # its left face in shadow, so it reads as a wall across the tunnel
    a = arr(wall)
    for x in range(10):
        a[:, x, :3] *= 0.55 + 0.045 * x
    save(img(a), "underwater_breakwall.png")

