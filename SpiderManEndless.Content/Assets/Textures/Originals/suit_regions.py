"""Finds the parts of Spider-Man's body on every frame the game draws, so a suit can be painted
part by part (shared by recolor_suits.py; the Iron Spider script works the same way).

Every drawn frame is marked by hand in ironspider_emblems.json (plus boss-only frames in
suit_marks_extra.json):
  torso [neckX, neckY, hipX, hipY, halfWidth, front|back]  frame-local pixels
  g     wrist points (one per visible forearm)
  b     boot points (one per visible lower leg)
From those this works out, per frame:
  eyes    the lenses (light blue inside the black head outline)
  head    the mask around the eyes
  torso   the chest/back between neck and hip (creases inside included, outline never)
  cuff    up the forearm from each wrist (toward the shoulder, never the hand)
  hand    the glove past each wrist (away from the shoulder)
  boot    the lower legs
  knee    a spot halfway down each leg (hip -> boot)
and stamp(...) places a logo along the torso, turned in quarter turns only so it stays crisp.
Needs Pillow.
"""
import json, math
from PIL import Image

R_, r_, P_ = (216, 0, 0), (144, 0, 0), (248, 88, 120)
B_, b_, L_, l_ = (0, 0, 200), (0, 0, 120), (0, 88, 248), (80, 160, 248)
RED = {R_, r_, P_}
BLUE = {B_, b_, L_, l_, (0, 0, 248), (0, 152, 248)}
SUIT = RED | BLUE
BLACK = (0, 0, 0)
N8 = [(dx, dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy]
N4 = [(1, 0), (-1, 0), (0, 1), (0, -1)]


class Sheet:
    def __init__(self, path):
        self.im = Image.open(path).convert('RGBA')
        self.px = self.im.load()
        self.W, self.H = self.im.size

    def c(self, x, y):
        if 0 <= x < self.W and 0 <= y < self.H and self.px[x, y][3]:
            return self.px[x, y][:3]
        return None


def find_eyes(s):
    """the light-blue lenses inside the black head outline, touching the red mask"""
    eyes = set()
    for y in range(s.H):
        for x in range(s.W):
            if s.c(x, y) == l_:
                nb = [s.c(x + dx, y + dy) for dx, dy in N8]
                if BLACK in nb and any(n in RED for n in nb) and not any(n in BLUE and n != l_ for n in nb):
                    eyes.add((x, y))
    grow = list(eyes)
    while grow:
        x, y = grow.pop()
        for dx, dy in N8:
            n = (x + dx, y + dy)
            if n not in eyes and s.c(*n) == l_:
                eyes.add(n); grow.append(n)
    return eyes


def load_marks(*paths):
    marks = {}
    for p in paths:
        marks.update({k: v for k, v in json.load(open(p)).items() if not k.startswith('_')})
    return marks


class Frame:
    """The body parts of one frame (all sets of sheet pixels)"""

    def __init__(self, s, eyes, key, rect, m, head_r=3.6, reach=3):
        self.s, self.key, self.rect, self.m = s, key, rect, m
        fx, fy, fw, fh = rect
        self.fx, self.fy = fx, fy
        c = s.c
        inside = self.inside = lambda x, y: fx <= x < fx + fw and fy <= y < fy + fh
        self.eyes = {p for p in eyes if inside(*p)}
        # head: everything near the eyes
        self.head = set()
        self.eye_c = None
        if self.eyes:
            ex = sum(p[0] for p in self.eyes) / len(self.eyes); ey = sum(p[1] for p in self.eyes) / len(self.eyes)
            self.eye_c = (ex, ey)
            for y in range(int(ey) - 6, int(ey) + 7):
                for x in range(int(ex) - 6, int(ex) + 7):
                    if (x - ex) ** 2 + (y - ey) ** 2 <= head_r ** 2 and inside(x, y):
                        self.head.add((x, y))
        ok = self.ok = lambda x, y, allowed=SUIT: inside(x, y) and c(x, y) in allowed and (x, y) not in self.head \
            and (x, y) not in self.eyes
        nx, ny, hx, hy, hw, view = m['torso']
        self.view = view
        self.neck, self.hip = (fx + nx, fy + ny), (fx + hx, fy + hy)
        tax, tay = hx - nx, hy - ny
        tL = math.hypot(tax, tay); tdx, tdy = tax / tL, tay / tL
        self.tL, self.hw, self.tdir = tL, hw, (tdx, tdy)
        self.ang = math.degrees(math.atan2(tay, tax))

        def in_box(x, y):
            rx, ry = x - fx - nx, y - fy - ny
            v = (rx * tdx + ry * tdy) / tL; u = (-rx * tdy + ry * tdx) / hw
            return -0.15 <= v <= 1.05 and abs(u) <= 1.25
        self.in_box = in_box
        # torso: every suit pixel in the torso box (and the black creases inside it, never the outline)
        self.torso = {(x, y) for y in range(fy, fy + fh) for x in range(fx, fx + fw)
                      if in_box(x, y) and (ok(x, y) or (c(x, y) == BLACK and inside(x, y) and (x, y) not in self.head
                                                         and all(c(x + a, y + b) is not None for a, b in N8)))}
        if m.get('mask') != 'box':      # flood from the chest instead (outlines stop it)
            sx, sy = m.get('center', (nx + tax * 0.42, ny + tay * 0.42))
            seeds = [(x, y) for y in range(fy + int(sy) - 2, fy + int(sy) + 3) for x in range(fx + int(sx) - 2, fx + int(sx) + 3)
                     if ok(x, y) and in_box(x, y)]
            torso = set()
            if seeds:
                seed = min(seeds, key=lambda p: (p[0] - fx - sx) ** 2 + (p[1] - fy - sy) ** 2)
                torso = {seed}; st = [seed]
                while st:
                    x, y = st.pop()
                    for a, b in N4:
                        q = (x + a, y + b)
                        if q not in torso and ok(*q) and in_box(*q):
                            torso.add(q); st.append(q)
            self.torso = torso
        # cuffs (wrist up the forearm) and hands (past the wrist)
        sh = self.neck
        self.cuff, self.hand, self.wrists = set(), set(), []
        for (wx, wy) in m.get('g', []):
            start = (fx + wx, fy + wy)
            if not ok(*start):
                near = [(x, y) for y in range(start[1] - 2, start[1] + 3) for x in range(start[0] - 2, start[0] + 3) if ok(x, y)]
                if not near:
                    continue
                start = min(near, key=lambda p: (p[0] - fx - wx) ** 2 + (p[1] - fy - wy) ** 2)
            self.wrists.append(start)
            d0 = math.hypot(start[0] - sh[0], start[1] - sh[1])
            seen = {start: 0}; q = [start]
            while q:
                p = q.pop(0)
                if seen[p] >= reach:
                    continue
                for a, b in N8:
                    n = (p[0] + a, p[1] + b)
                    if n in seen or not ok(*n) or n in self.torso:
                        continue
                    if math.hypot(n[0] - sh[0], n[1] - sh[1]) > d0 + 0.75:
                        continue
                    seen[n] = seen[p] + 1; q.append(n)
            self.cuff |= set(seen)
            # the hand: suit pixels near the wrist, farther from the shoulder than it
            for y in range(start[1] - 5, start[1] + 6):
                for x in range(start[0] - 5, start[0] + 6):
                    if (x - start[0]) ** 2 + (y - start[1]) ** 2 <= 4.6 ** 2 and ok(x, y) and (x, y) not in self.torso \
                            and math.hypot(x - sh[0], y - sh[1]) > d0 + 0.5:
                        self.hand.add((x, y))
        self.hand -= self.cuff
        # boots and knees
        self.boot, self.boots, self.knees = set(), [], []
        for (bx, by) in m.get('b', []):
            cx, cy = fx + bx, fy + by
            self.boots.append((cx, cy))
            self.boot |= {(x, y) for y in range(cy - 3, cy + 4) for x in range(cx - 3, cx + 4)
                          if (x - cx) ** 2 + (y - cy) ** 2 <= 2.3 ** 2 and ok(x, y)}
            hx_, hy_ = self.hip
            self.knees.append((round((hx_ + cx) / 2), round((hy_ + cy) / 2)))
        # his body: the biggest connected blob in the frame (swoosh trails and web bits aren't him)
        opaque = {(x, y) for y in range(fy, fy + fh) for x in range(fx, fx + fw) if c(x, y) is not None}
        self.main, left = set(), set(opaque)
        while left:
            st = [left.pop()]; comp = set(st)
            while st:
                x, y = st.pop()
                for a, b in N8:
                    q = (x + a, y + b)
                    if q in left:
                        left.discard(q); comp.add(q); st.append(q)
            if len(comp) > len(self.main):
                self.main = comp
        # swoosh trails touch him sometimes: suit-coloured runs with (almost) no black outline
        left = {p for p in self.main if c(*p) in SUIT}
        while left:
            st = [left.pop()]; comp = set(st)
            while st:
                x, y = st.pop()
                for a, b in N8:
                    q = (x + a, y + b)
                    if q in left:
                        left.discard(q); comp.add(q); st.append(q)
            edged = sum(1 for (x, y) in comp if any(c(x + a, y + b) == BLACK for a, b in N8))
            if len(comp) >= 8 and edged < 0.2 * len(comp):
                self.main -= comp
        # every suit pixel of this frame
        self.body = {(x, y) for y in range(fy, fy + fh) for x in range(fx, fx + fw) if c(x, y) in SUIT}

    def stamp(self, grid, center=None, rotate=True, clip=True):
        """Places a pixel stamp (list of strings, any chars but '.' are drawn) centred on the torso
        (upright = head at the top), turned in quarter turns to his torso. Returns {pixel: char}"""
        turns = int(round((self.ang - 90) / 90)) % 4 if rotate else 0
        st = grid
        for _ in range(turns):
            st = [''.join(st[len(st) - 1 - r][col] for r in range(len(st))) for col in range(len(st[0]))]
        nx, ny = self.neck; hx, hy = self.hip
        cx, cy = center if center else self.m.get('center_abs', ((nx + hx) / 2, (ny + hy) / 2))
        if 'center' in self.m and not center:
            cx, cy = self.fx + self.m['center'][0], self.fy + self.m['center'][1]
        h, w = len(st), len(st[0])
        left, top = int(round(cx - (w - 1) / 2)), int(round(cy - (h - 1) / 2))
        out = {}
        for r in range(h):
            for col in range(w):
                ch = st[r][col]
                p = (left + col, top + r)
                if ch != '.' and (not clip or p in self.torso):
                    out[p] = ch
        return out


def frames(sheet, marks, rects, head_r=3.6, reach=3):
    """{key: Frame} for every marked frame; rects maps a group name to its list of frame rects"""
    eyes = find_eyes(sheet)
    out = {}
    for key, m in marks.items():
        g, i = key.split(':')
        out[key] = Frame(sheet, eyes, key, rects[g][int(i)], m, head_r, reach)
    return out, eyes


def long_leg_spider(w, h):
    """The Iron Spider style symbol: a short body, long thin legs to the shoulders and the sides"""
    grid = [['.'] * w for _ in range(h)]

    def put(x, y, ch='#'):
        if 0 <= x < w and 0 <= y < h:
            grid[y][x] = ch

    def line(x0, y0, x1, y1, ch='#'):
        n = max(abs(x1 - x0), abs(y1 - y0))
        for t in range(n + 1):
            put(int(round(x0 + (x1 - x0) * t / n)) if n else x0, int(round(y0 + (y1 - y0) * t / n)) if n else y0, ch)
    mid = w // 2
    top = max(2, int(round(h * 0.35)))
    bot = min(h - 3, top + max(1, int(round(h * 0.2))))
    line(mid, top, 0, 0); line(mid, top, w - 1, 0)
    line(mid, bot, 0, h - 1); line(mid, bot, w - 1, h - 1)
    put(1, 0); put(w - 2, 0)
    line(mid, top - 1, mid, bot + 1, 'B')            # body ('B' so a suit can colour it apart)
    if w >= 7:
        put(mid - 1, (top + bot) // 2, 'B'); put(mid + 1, (top + bot) // 2, 'B')
    return [''.join(r) for r in grid]


def full_head(f, max_r=5.0):
    """The whole head, for suits that show his face: the mask pixels near the eyes (joined to them),
    the black lines and see-through holes inside it, but never the outline or the torso"""
    if not f.eye_c:
        return set()
    c = f.s.c
    ex, ey = f.eye_c
    fx, fy, fw, fh = f.rect
    # see-through pixels that reach the edge of the frame are outside him; the rest are holes in him
    outside = set(); st = []
    for x in range(fx, fx + fw):
        for y in (fy, fy + fh - 1):
            if c(x, y) is None: outside.add((x, y)); st.append((x, y))
    for y in range(fy, fy + fh):
        for x in (fx, fx + fw - 1):
            if c(x, y) is None and (x, y) not in outside: outside.add((x, y)); st.append((x, y))
    while st:
        x, y = st.pop()
        for a, b in N4:
            q = (x + a, y + b)
            if q not in outside and f.inside(*q) and c(*q) is None:
                outside.add(q); st.append(q)
    near = lambda p: (p[0] - ex) ** 2 + (p[1] - ey) ** 2 <= max_r ** 2
    edge = lambda p: any((p[0] + a, p[1] + b) in outside or not f.inside(p[0] + a, p[1] + b) for a, b in N8)
    def ok(p):
        if not f.inside(*p) or not near(p) or p in f.torso or p in outside:
            return False
        col = c(*p)
        return col is None or col in RED or col == l_ or (col == BLACK and not edge(p))
    seen = set(f.eyes); st = list(f.eyes)
    while st:
        x, y = st.pop()
        for a, b in N8:
            q = (x + a, y + b)
            if q not in seen and ok(q):
                seen.add(q); st.append(q)
    return seen


def angled_spider(f, width, length, bold=False, center=None):
    """The long-legged spider drawn straight along his torso at its real angle (not just quarter turns),
    as 1-pixel lines, for frames whose torso is on a slant (marked "angled": true). Same shape as
    long_leg_spider: body a little above the middle, top legs to the shoulders, bottom legs to his sides.
    Returns {pixel: '#' (legs) or 'B' (body)}, clipped to the torso"""
    tdx, tdy = f.tdir                       # down his body, neck -> hip
    px_, py_ = -tdy, tdx                    # across him
    if center is None:
        if 'center' in f.m:
            center = (f.fx + f.m['center'][0], f.fy + f.m['center'][1])
        else:
            center = ((f.neck[0] + f.hip[0]) / 2, (f.neck[1] + f.hip[1]) / 2)
    cx, cy = center
    W, H = (width - 1) / 2, (length - 1) / 2

    def at(x, y):                           # x across, y down the body (from the middle)
        return (cx + x * px_ + y * tdx, cy + x * py_ + y * tdy)
    yt = -H + 0.35 * 2 * H
    yb = yt + max(1, 0.2 * 2 * H)
    out = {}

    def line(a, b, ch):
        (x0, y0), (x1, y1) = at(*a), at(*b)
        n = int(max(abs(x1 - x0), abs(y1 - y0)) * 2) + 1
        for t in range(n + 1):
            p = (int(round(x0 + (x1 - x0) * t / n)), int(round(y0 + (y1 - y0) * t / n)))
            if ch == 'B' or out.get(p) != 'B':
                out[p] = ch
    for sx in (-1, 1):
        line((0, yt), (sx * W, -H), '#')            # top legs up to the shoulders
        line((sx * W, -H), (sx * (W - 1), -H), '#')  # shoulder pads
        line((0, yb), (sx * W, H), '#')             # bottom legs down to his sides
    for off in ((-1, 0, 1) if bold else (0,)):
        line((off * 0.8, yt - 1), (off * 0.8, yb + 1), 'B')
    return {p: ch for p, ch in out.items() if p in f.torso}
