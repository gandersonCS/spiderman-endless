"""Builds Textures/spiderman_ironspider.png (Iron Spider costume) from Textures/spiderman.png.

Usage (from this folder):
    python recolor_ironspider.py ../spiderman.png ../spiderman_ironspider.png ironspider_emblems.json

Gold goes ONLY where it belongs, every spot placed by hand per frame in ironspider_emblems.json:
  - the eyes (nothing else on the head is ever gold)
  - the spider symbol along his torso, its top legs forming the shoulder pads (chest or back)
  - a gauntlet cuff at each wrist ("g")
  - the boots on the lower legs ("b")
Frames the game doesn't draw just get the red suit and gold eyes.
Needs Pillow (pip install pillow).
"""
import sys, json, math
from PIL import Image
from ironspider_frames import F

src, dst, marks_path = sys.argv[1], sys.argv[2], sys.argv[3]
MARKS = {k: v for k, v in json.load(open(marks_path)).items() if not k.startswith('_')}

R_, r_, P_ = (216,0,0), (144,0,0), (248,88,120)
B_, b_, L_, l_ = (0,0,200), (0,0,120), (0,88,248), (80,160,248)
RED = {R_, r_, P_}
BLUE = {B_, b_, L_, l_, (0,0,248), (0,152,248)}
SUIT = RED | BLUE
# the example frame's palette: four reds, two golds
HI, BRIGHT, MID, DARK = (255,120,120), (255,0,0), (201,0,0), (139,0,0)
GOLD, GOLD_D = (248,184,0), (216,160,16)
BASE = {R_: MID, r_: DARK, P_: HI, B_: BRIGHT, (0,0,248): BRIGHT, b_: DARK, L_: MID, (0,152,248): MID, l_: HI}
DARK_SHADES = {r_, b_}            # these become the darker gold

im = Image.open(src).convert('RGBA'); px = im.load(); W, H = im.size
def c(x, y):
    if 0 <= x < W and 0 <= y < H and px[x, y][3]: return px[x, y][:3]
    return None
N8 = [(dx, dy) for dx in (-1,0,1) for dy in (-1,0,1) if dx or dy]

# eyes: the light-blue lenses inside the black head outline, touching the red mask
eyes = set()
for y in range(H):
    for x in range(W):
        if c(x, y) == l_:
            nb = [c(x+dx, y+dy) for dx, dy in N8]
            if (0,0,0) in nb and any(n in RED for n in nb) and not any(n in BLUE and n != l_ for n in nb):
                eyes.add((x, y))
grow = list(eyes)
while grow:
    x, y = grow.pop()
    for dx, dy in N8:
        n = (x+dx, y+dy)
        if n not in eyes and c(*n) == l_: eyes.add(n); grow.append(n)

# the Iron Spider symbol, like the reference: a small body in the middle of the chest, long thin legs
# running across the torso - the top pair up into the shoulder pads, the bottom pair down to his sides
SYMBOL_LEN = 0.95     # the symbol spans this much of the neck -> hip line
CHEST = 0.42          # where the torso mask fill starts, down the neck -> hip line
GAUNTLET_REACH = 3    # pixels up the forearm from the wrist (about 2/3 of it)

def spider_stamp(w, h):
    grid = [['.'] * w for _ in range(h)]
    def put(x, y):
        if 0 <= x < w and 0 <= y < h: grid[y][x] = '#'
    def line(x0, y0, x1, y1):                     # 1-pixel line on the grid
        n = max(abs(x1 - x0), abs(y1 - y0))
        for t in range(n + 1):
            put(int(round(x0 + (x1 - x0) * t / n)) if n else x0, int(round(y0 + (y1 - y0) * t / n)) if n else y0)
    mid = w // 2
    top = max(2, int(round(h * 0.35)))            # body: a short spine just above the middle
    bot = min(h - 3, top + max(1, int(round(h * 0.2))))
    line(mid, top - 1, mid, bot + 1)              # body down the middle
    if w >= 7: put(mid - 1, (top + bot) // 2); put(mid + 1, (top + bot) // 2)   # a little thorax bump
    line(mid, top, 0, 0); line(mid, top, w - 1, 0)              # top legs up to the shoulders
    line(mid, bot, 0, h - 1); line(mid, bot, w - 1, h - 1)      # bottom legs down to his sides
    put(1, 0); put(w - 2, 0)                      # shoulder pads: 2 pixels wide on top
    return [''.join(r) for r in grid]

gold = set()
for key, m in MARKS.items():
    g, i = key.split(':'); fx, fy, fw, fh = F[g][int(i)]
    inside = lambda x, y: fx <= x < fx+fw and fy <= y < fy+fh
    # the head: everything near the eyes stays gold-free (except the eyes themselves)
    fe = [p for p in eyes if inside(*p)]
    head = set()
    if fe:
        ex = sum(p[0] for p in fe) / len(fe); ey = sum(p[1] for p in fe) / len(fe)
        for y in range(int(ey) - 5, int(ey) + 6):
            for x in range(int(ex) - 5, int(ex) + 6):
                if (x - ex) ** 2 + (y - ey) ** 2 <= 3.6 ** 2: head.add((x, y))
    def ok(x, y, allowed):
        return inside(x, y) and c(x, y) in allowed and (x, y) not in head and (x, y) not in eyes
    # spider symbol: a hand-drawn pixel stamp, turned in quarter turns only (so it stays crisp) to the
    # one closest to his torso's angle, centred on his chest (or back). Its top corners are the
    # shoulder pads. "center" in the marks can nudge it.
    nx, ny, hx, hy, hw, view = m['torso']
    ang = math.degrees(math.atan2(hy - ny, hx - nx))          # 90 = upright (hip below neck)
    turns = int(round((ang - 90) / 90)) % 4                    # quarter turns clockwise
    # the symbol is drawn upright at this torso's size, then given the quarter turn that matches him
    sw = max(5, 2 * int(round(hw)) + 1)
    sh = max(6, int(round(math.hypot(hx - nx, hy - ny) * SYMBOL_LEN)))
    stamp = spider_stamp(sw, sh)
    for _ in range(turns):                                     # rotate 90 degrees clockwise
        stamp = [''.join(stamp[len(stamp) - 1 - r][col] for r in range(len(stamp))) for col in range(len(stamp[0]))]
    # torso mask: flood out from the chest through suit pixels (black outlines stop it, so arms and
    # legs drawn over the torso stay out), kept inside the marked torso box
    tax, tay = hx - nx, hy - ny; tL = math.hypot(tax, tay); tdx, tdy = tax / tL, tay / tL
    def in_box(x, y):
        rx, ry = x - fx - nx, y - fy - ny
        v = (rx * tdx + ry * tdy) / tL; u = (-rx * tdy + ry * tdx) / hw
        return -0.15 <= v <= 1.05 and abs(u) <= 1.25
    sx, sy = m.get('center', (nx + tax * CHEST, ny + tay * CHEST))
    seed = min(((x, y) for y in range(fy + int(sy) - 2, fy + int(sy) + 3) for x in range(fx + int(sx) - 2, fx + int(sx) + 3)
                if ok(x, y, SUIT) and in_box(x, y)), key=lambda p: (p[0] - fx - sx) ** 2 + (p[1] - fy - sy) ** 2, default=None)
    torso = set()
    if seed:
        torso = {seed}; stack = [seed]
        while stack:
            x, y = stack.pop()
            for ddx, ddy in ((1,0),(-1,0),(0,1),(0,-1)):
                q = (x + ddx, y + ddy)
                if q not in torso and ok(*q, SUIT) and in_box(*q): torso.add(q); stack.append(q)
    if m.get('mask') == 'box':   # torso split by creases: use every suit pixel in the (tight) torso box
        torso = {(x, y) for y in range(fy, fy + fh) for x in range(fx, fx + fw)
                 if in_box(x, y) and (ok(x, y, SUIT) or (c(x, y) == (0, 0, 0) and inside(x, y) and (x, y) not in head
                     and all(c(x + a, y + b) is not None for a, b in N8)))}   # interior crease lines too, never the outline
    # the symbol spans the torso: centred halfway down the neck -> hip line (or the "center" nudge)
    cx, cy = m.get('center', (nx + (hx - nx) * 0.5, ny + (hy - ny) * 0.5))
    sh, sw = len(stamp), len(stamp[0])
    left, top = int(round(cx - (sw - 1) / 2)), int(round(cy - (sh - 1) / 2))
    for r in range(sh):
        for col in range(sw):
            x, y = fx + left + col, fy + top + r
            if stamp[r][col] == '#' and (x, y) in torso: gold.add((x, y))
    # gauntlet cuffs (red glove pixels at the wrist) and boots (lower leg)
    shoulder = (fx + nx, fy + ny)
    for (wx, wy) in m.get('g', []):
        # gauntlet: start at the wrist and walk up the arm (only toward his shoulder, never into the
        # hand) for GAUNTLET_REACH pixels - about 2/3 of his forearm
        start = (fx + wx, fy + wy)
        if not ok(*start, SUIT):
            near = [(x, y) for y in range(start[1] - 2, start[1] + 3) for x in range(start[0] - 2, start[0] + 3) if ok(x, y, SUIT)]
            if not near: continue
            start = min(near, key=lambda p: (p[0] - fx - wx) ** 2 + (p[1] - fy - wy) ** 2)
        d0 = math.hypot(start[0] - shoulder[0], start[1] - shoulder[1])
        seen = {start: 0}; queue = [start]
        while queue:
            p = queue.pop(0)
            if seen[p] >= GAUNTLET_REACH: continue
            for ddx, ddy in N8:
                q = (p[0] + ddx, p[1] + ddy)
                if q in seen or not ok(*q, SUIT) or q in torso: continue
                if math.hypot(q[0] - shoulder[0], q[1] - shoulder[1]) > d0 + 0.75: continue   # that's the hand side
                seen[q] = seen[p] + 1; queue.append(q)
        gold.update(seen)
    for kind, pts in (('b', m.get('b', [])),):
        rad = 2.3
        allowed = RED if kind == 'g' else SUIT
        for (bx, by) in pts:
            cx, cy = fx + bx, fy + by
            hit = [(x, y) for y in range(cy - 3, cy + 4) for x in range(cx - 3, cx + 4)
                   if (x - cx) ** 2 + (y - cy) ** 2 <= rad * rad and ok(x, y, allowed)]
            if kind == 'g' and not hit:     # mark landed a pixel off the glove: look a little wider
                hit = [(x, y) for y in range(cy - 3, cy + 4) for x in range(cx - 3, cx + 4)
                       if (x - cx) ** 2 + (y - cy) ** 2 <= 2.3 ** 2 and ok(x, y, SUIT)]
            gold.update(hit)

out = im.copy(); op = out.load()
for y in range(H):
    for x in range(W):
        col = c(x, y)
        if col is None: continue
        if (x, y) in eyes: op[x, y] = GOLD + (255,)
        elif (x, y) in gold: op[x, y] = (GOLD_D if col in DARK_SHADES else GOLD) + (255,)
        elif col in BASE: op[x, y] = BASE[col] + (255,)
out.save(dst)
