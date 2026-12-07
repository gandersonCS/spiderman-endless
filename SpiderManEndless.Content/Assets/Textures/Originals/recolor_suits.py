"""Builds the boss-reward suits (and Peter Parker) from Textures/spiderman.png.

Usage (from this folder):
    python recolor_suits.py            builds every suit
    python recolor_suits.py superior   builds just one (names below)

Suits and the sheets they write (next to spiderman.png):
    ultimate    spiderman_ultimate.png      Ultimate black suit, big white logo   (Venom)
    ff          spiderman_ff.png            Future Foundation, white and black    (Sandman)
    superior    spiderman_superior.png      Superior Spider-Man, red and black    (Doc Ock)
                spiderman_superior_arms.png    his red arms, drawn while he attacks
    electro     spiderman_electroproof.png  Electro-proof suit, navy and orange   (Electro)
    armor       spiderman_armor.png         Spider-Armor MK I, silver and black   (Rhino)
    damaged     spiderman_damaged.png       Battle damaged classic suit           (Green Goblin)
    peter       spiderman_peter.png         Peter Parker in his street clothes    (20000 essence)
    dark        spiderman_darkspider.png    the Dark Spider sheet gets its logo on every frame
                                            (run build_dark_spider.py after it for the boss)

Every frame the game draws is marked by hand (ironspider_emblems.json, plus suit_marks_extra.json for
the frames only the Dark Spider boss uses), and suit_regions.py turns the marks into body parts:
eyes, head, torso, forearm cuffs, hands, boots and knees. Each suit below just says what colour each
part is. Frames the game never draws get the suit's base colours only.
Needs Pillow (pip install pillow).
"""
import os, sys, math, subprocess
from PIL import Image
from suit_regions import Sheet, load_marks, frames, long_leg_spider, full_head, angled_spider, RED, BLUE, SUIT, R_, r_, P_, B_, b_, L_, l_, BLACK
from ironspider_frames import F
from boss_frames import B as BOSS_RECTS

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.dirname(HERE)
SRC = os.path.join(TEX, 'spiderman.png')
RECTS = dict(F); RECTS.update(BOSS_RECTS)

HI_SHADES = {P_, L_, l_, (0, 152, 248)}
DK_SHADES = {r_, b_}


def shade(col):
    return 'hi' if col in HI_SHADES else 'dk' if col in DK_SHADES else 'mid'


def pal(hi, mid, dk):
    return {'hi': hi, 'mid': mid, 'dk': dk}


def tags_for(frs):
    """{pixel: Frame} and {pixel: set of part names} over every marked frame"""
    owner, tags = {}, {}
    for f in frs.values():
        parts = {'eye': f.eyes, 'head': f.head, 'torso': f.torso, 'cuff': f.cuff, 'hand': f.hand, 'boot': f.boot}
        fx, fy, fw, fh = f.rect
        for y in range(fy, fy + fh):            # (trails and web bits too, so they get left alone)
            for x in range(fx, fx + fw):
                owner.setdefault((x, y), f)
        for name, pts in parts.items():
            for p in pts:
                tags.setdefault(p, set()).add(name)
    return owner, tags


def blob(center, r):
    cx, cy = center
    return {(x, y) for y in range(int(cy - r) - 1, int(cy + r) + 2) for x in range(int(cx - r) - 1, int(cx + r) + 2)
            if (x - cx) ** 2 + (y - cy) ** 2 <= r * r}


def torso_point(f, v, u):
    """a point on the torso: v from neck (0) to hip (1), u across (-1..1, times its half width)"""
    (nx, ny), (hx, hy) = f.neck, f.hip
    dx, dy = f.tdir
    return (nx + (hx - nx) * v - dy * u * f.hw, ny + (hy - ny) * v + dx * u * f.hw)


def side_of_torso(f, p):
    rx, ry = p[0] - f.neck[0], p[1] - f.neck[1]
    dx, dy = f.tdir
    return (-rx * dy + ry * dx) / f.hw


class Suit:
    """paint(frame, pixel, colour, tags) -> new colour (or None to use the base colours)"""
    name = out = None
    base_red = base_blue = None
    eye = None
    reach = 3
    head_r = 3.6
    TRAIL = pal((244, 244, 250), (206, 208, 222), (156, 160, 180))

    def logo(self, f):
        return {}

    def fill_holes(self, f):
        """see-through pixels inside his head to fill in (his face shows through the eye holes)"""
        return {}

    def paint(self, f, p, col, tags, logo):
        return None

    def base(self, col, p=None):
        if col == l_ and p in self.eyes_all and self.eye:
            return self.eye
        if col in RED:
            return self.base_red[shade(col)]
        if col in BLUE:
            return self.base_blue[shade(col)]
        return None

    def build(self):
        s = Sheet(SRC)
        marks = load_marks(os.path.join(HERE, 'ironspider_emblems.json'))
        frs, eyes = frames(s, marks, RECTS, head_r=self.head_r, reach=self.reach)
        self.eyes_all = eyes
        owner, tags = tags_for(frs)
        self.holes = {}
        for f in frs.values():
            self.holes.update(self.fill_holes(f))
        logos = {}
        for f in frs.values():
            logos.update(self.logo(f))
        out = s.im.copy(); op = out.load()
        for y in range(s.H):
            for x in range(s.W):
                col = s.c(x, y)
                p = (x, y)
                if col is None:
                    if p in self.holes:
                        op[x, y] = tuple(self.holes[p]) + (255,)
                    continue
                new = None
                f = owner.get(p)
                if f is not None and p not in f.main:
                    if col in SUIT:             # a swoosh trail: a pale blur, whatever the suit
                        op[x, y] = self.TRAIL[shade(col)] + (255,)
                    continue
                if f is not None:
                    new = self.paint(f, p, col, tags.get(p, set()), logos.get(p))
                if new is None and col in SUIT:
                    new = self.base(col, p)
                if new is not None:
                    op[x, y] = tuple(new) + (255,)
        self.after(out, frs)
        path = os.path.join(TEX, self.out)
        out.save(path)
        print('wrote', path)
        return frs

    def after(self, out, frs):
        pass


def spider_logo(f, width, length, bold=False):
    """the long-legged spider on his torso: at his torso's real angle on slanted frames (marked
    "angled"), otherwise the crisp quarter-turned stamp"""
    if f.m.get('angled'):
        return angled_spider(f, width, length, bold)
    return f.stamp(long_leg_spider(width, length))


def logo_colour(ch, body, legs):
    return body if ch == 'B' else legs


# ------------------------------------------------------------------ the suits

class Ultimate(Suit):
    """Ultimate black suit: black with a purple sheen, white eyes, a big bold white spider front and back"""
    name, out = 'ultimate', 'spiderman_ultimate.png'
    base_red = pal((92, 70, 150), (34, 28, 54), (14, 12, 24))
    base_blue = pal((78, 60, 132), (26, 22, 42), (10, 9, 18))
    eye = (245, 245, 255)
    WHITE, GREY = (250, 250, 255), (196, 196, 214)

    def logo(self, f):
        # wider and fuller than Iron Spider's: it fills the chest, the legs reach right round his sides
        w = max(5, 2 * int(round(f.hw)) + 3)
        h = max(6, int(round(f.tL * 1.05)))
        if f.m.get('angled'):
            return angled_spider(f, w, h, bold=True)
        g = [list(r) for r in long_leg_spider(w, h)]
        mid = w // 2
        top = max(2, int(round(h * 0.35))); bot = min(h - 3, top + max(1, int(round(h * 0.2))))
        for y in range(max(0, top - 2), min(h, bot + 3)):      # a fat body down the middle
            for x in (mid - 1, mid, mid + 1):
                if 0 <= x < w and (y in range(top - 1, bot + 2) or x == mid):
                    g[y][x] = 'B'
        for y in range(0, min(h, 3)):                           # the top legs run down his sides a little
            g[y][0] = '#'; g[y][w - 1] = '#'
        return f.stamp([''.join(r) for r in g])

    def paint(self, f, p, col, tags, logo):
        if logo:
            return self.GREY if col in DK_SHADES or col == BLACK else self.WHITE
        return None


class FutureFoundation(Suit):
    """FF: a white suit, black shapes down his sides, black eyes and a black spider"""
    name, out = 'ff', 'spiderman_ff.png'
    base_red = pal((255, 255, 255), (226, 230, 238), (172, 178, 194))
    base_blue = pal((236, 238, 244), (205, 210, 222), (34, 34, 42))
    eye = (36, 38, 48)
    INK = (22, 22, 28)

    def logo(self, f):
        return spider_logo(f, max(5, 2 * int(round(f.hw)) + 1), max(6, int(round(f.tL * 0.9))))

    def paint(self, f, p, col, tags, logo):
        if logo:
            return self.INK
        if 'torso' in tags and abs(side_of_torso(f, p)) > 0.85 and col not in (BLACK,):
            return (40, 40, 50)                     # the black side panels
        if 'hand' in tags:
            return (44, 44, 54)                     # black gloves
        return None


class Superior(Suit):
    """Superior Spider-Man: red head, chest and gloves and boots, black everywhere else, a black spider"""
    name, out = 'superior', 'spiderman_superior.png'
    RED_ = pal((255, 96, 96), (214, 18, 18), (138, 0, 0))
    BLK = pal((74, 74, 86), (30, 30, 38), (14, 14, 18))
    base_red, base_blue = RED_, BLK
    eye = (232, 240, 255)

    def logo(self, f):
        return spider_logo(f, max(5, 2 * int(round(f.hw)) + 1), max(6, int(round(f.tL * 0.95))))

    def paint(self, f, p, col, tags, logo):
        if logo:
            return (10, 10, 12)
        if {'torso', 'head', 'hand', 'boot'} & tags:
            return self.RED_[shade(col)] if col in SUIT else None
        if col in SUIT:
            return self.BLK[shade(col)]          # arms and legs
        return None


class ElectroProof(Suit):
    """Electro-proof suit: dark navy, orange pads on his forearms, sides and shins, a little orange spider"""
    name, out = 'electro', 'spiderman_electroproof.png'
    base_red = pal((96, 116, 158), (46, 58, 90), (24, 30, 50))
    base_blue = pal((86, 104, 146), (40, 50, 80), (20, 26, 44))
    eye = (236, 242, 255)
    ORANGE = pal((255, 176, 70), (236, 112, 24), (168, 58, 10))
    reach = 4

    def logo(self, f):
        small = ['#.#', '.B.', '#.#']
        return f.stamp(small, center=torso_point(f, 0.35, 0))

    def paint(self, f, p, col, tags, logo):
        if col not in SUIT:
            return None
        if logo:
            return self.ORANGE['hi'] if logo == 'B' else self.ORANGE['mid']
        if {'cuff', 'boot'} & tags:
            return self.ORANGE[shade(col)]
        if 'torso' in tags and abs(side_of_torso(f, p)) > 0.8:
            return self.ORANGE[shade(col)]
        if any(p in blob(k, 1.2) for k in f.knees):
            return self.ORANGE[shade(col)]
        return None


class Armor(Suit):
    """Spider-Armor MK I: silver plates up top, black legs and gloves, a black spider"""
    name, out = 'armor', 'spiderman_armor.png'
    SILVER = pal((238, 242, 250), (172, 180, 196), (104, 112, 130))
    BLK = pal((72, 72, 80), (36, 36, 42), (16, 16, 20))
    base_red, base_blue = SILVER, BLK
    eye = (255, 255, 255)

    def logo(self, f):
        return spider_logo(f, max(5, 2 * int(round(f.hw)) + 1), max(6, int(round(f.tL * 0.8))))

    def paint(self, f, p, col, tags, logo):
        if logo:
            return (30, 30, 36)
        if 'hand' in tags and col in SUIT:
            return self.BLK[shade(col)]
        if 'torso' in tags and col in BLUE:
            return self.SILVER[shade(col)]     # his chest plate is all silver
        if 'head' in tags and col in BLUE:
            return self.SILVER[shade(col)]
        return None


SKIN = pal((248, 200, 144), (232, 168, 112), (192, 120, 56))
HAIR = pal((150, 92, 44), (120, 72, 32), (56, 32, 16))


def head_parts(f):
    """splits his whole head (see full_head) into face and hair: hair on top and at the back (away
    from the eyes). Cached on the frame"""
    if hasattr(f, '_hp'):
        return f._hp
    f._hp = (set(), set())
    if not f.eye_c:
        return f._hp
    ex, ey = f.eye_c
    mask = [p for p in full_head(f) if p not in f.eyes]
    if not mask:
        return f._hp
    hx = sum(p[0] for p in mask) / len(mask); hy = sum(p[1] for p in mask) / len(mask)
    fx_, fy_ = ex - hx, ey - hy
    fl = math.hypot(fx_, fy_) or 1; fx_, fy_ = fx_ / fl, fy_ / fl
    ux, uy = -f.tdir[0], -f.tdir[1]                 # up = from hip to neck
    hair, face = set(), set()
    for p in mask:
        rx, ry = p[0] - hx, p[1] - hy
        if rx * fx_ + ry * fy_ < -0.4 or rx * ux + ry * uy > 1.0:
            hair.add(p)
        else:
            face.add(p)
    f._hp = (face, hair)
    return f._hp


class Damaged(Suit):
    """Battle damaged: the classic suit, scuffed, torn at the mask, a shoulder, a forearm and a knee"""
    name, out = 'damaged', 'spiderman_damaged.png'
    base_red = pal((222, 76, 98), (186, 10, 10), (118, 0, 0))
    base_blue = pal((10, 70, 200), (8, 8, 160), (6, 6, 92))
    eye = (236, 236, 236)
    head_r = 4.2

    def paint(self, f, p, col, tags, logo):
        if 'eye' in tags:
            return None
        face, hair = head_parts(f)
        if p in face or p in hair:
            if p in self._torn(f):              # the mask is ripped open here: his hair and face show
                if p in hair:
                    return HAIR['dk'] if col == BLACK else HAIR[shade(col)]
                return SKIN['dk'] if col == BLACK else SKIN[shade(col)]
            return None
        if col not in SUIT:
            return None
        shoulder = blob(torso_point(f, 0.15, 0.85), 1.6)
        if 'torso' in tags and p in shoulder:
            return SKIN[shade(col)]
        if f.knees and p in blob(f.knees[0], 1.3):
            return SKIN[shade(col)]
        if 'cuff' in tags and f.wrists and math.dist(p, f.wrists[0]) <= 1.5:
            return SKIN[shade(col)]
        # scuffs: a few darker specks scattered over the suit
        if (p[0] * 7 + p[1] * 13) % 11 == 0:
            return (90, 20, 26) if col in RED else (20, 20, 60)
        return None

    def _head(self, f):
        if not hasattr(f, '_hp'):
            f._hp = head_parts(f)
        return f._hp

    def _torn(self, f):
        """the top of the mask, toward the back of his head, is ripped open (one eye stays covered)"""
        if not hasattr(f, '_tear'):
            face, hair = head_parts(f)
            pts = face | hair
            f._tear = set()
            if pts and f.eye_c:
                cx = sum(p[0] for p in pts) / len(pts); cy = sum(p[1] for p in pts) / len(pts)
                ux, uy = -f.tdir[0], -f.tdir[1]
                ex, ey = f.eye_c
                bx, by = cx - ex, cy - ey             # toward the back of his head
                f._tear = {p for p in pts if (p[0] - cx) * ux + (p[1] - cy) * uy > -0.5
                           and (p[0] - cx) * bx + (p[1] - cy) * by > -0.8}
        return f._tear


class Peter(Suit):
    """Peter Parker in his street clothes (like the Level Entrance frames): brown jacket over a blue shirt,
    black trousers and shoes, his own face and hair"""
    name, out = 'peter', 'spiderman_peter.png'
    JACKET = pal((216, 160, 16), (192, 128, 40), (120, 72, 32))
    SHIRT = pal((80, 216, 248), (0, 152, 248), (0, 0, 248))
    PANTS = pal((64, 64, 72), (26, 26, 30), (8, 8, 10))
    SHOES = pal((70, 46, 30), (56, 32, 16), (30, 18, 8))
    base_red, base_blue = JACKET, PANTS
    eye = SKIN['mid']
    head_r = 4.4

    def paint(self, f, p, col, tags, logo):
        if 'eye' in tags:
            # skin, with a dark pupil at the middle of each lens
            return (40, 24, 12) if p in self._pupils(f) else SKIN['hi']
        face, hair = head_parts(f)
        if p in hair:
            return HAIR['dk'] if col == BLACK else HAIR[shade(col)]
        if p in face:
            return SKIN['dk'] if col == BLACK else SKIN[shade(col)]
        if col not in SUIT:
            return None
        if 'hand' in tags:
            return SKIN[shade(col)]
        if 'boot' in tags:
            return self.SHOES[shade(col)]
        if 'torso' in tags:
            if abs(side_of_torso(f, p)) < 0.5:
                return self.SHIRT[shade(col)]
            return self.JACKET[shade(col)]
        return None

    def fill_holes(self, f):
        face, hair = head_parts(f)
        return {p: (HAIR['mid'] if p in hair else SKIN['hi']) for p in face | hair if f.s.c(*p) is None}

    def _pupils(self, f):
        if not hasattr(f, '_pu'):
            pts = sorted(f.eyes)
            groups = []
            for p in pts:
                for g in groups:
                    if any(math.dist(p, q) <= 1.5 for q in g):
                        g.append(p); break
                else:
                    groups.append([p])
            pu = set()
            for g in groups:
                cx = sum(p[0] for p in g) / len(g); cy = sum(p[1] for p in g) / len(g)
                pu.add(min(g, key=lambda p: (p[0] - cx) ** 2 + (p[1] - cy) ** 2))
            f._pu = pu
        return f._pu


class Dark(Suit):
    """Dark Spider: the hand-made dark sheet, with the long red spider on his chest and back in every
    frame (the boss's own frames too)"""
    name, out = 'dark', 'spiderman_darkspider.png'
    LEGS, BODY = (178, 0, 0), (232, 24, 24)
    EYE = (91, 0, 0)                  # the red the dark sheet's own swing frames had for his eyes
    OLD_RED = (91, 0, 0)
    SUIT_GREY = (38, 38, 38)

    def build(self):
        s = Sheet(SRC)
        marks = load_marks(os.path.join(HERE, 'ironspider_emblems.json'), os.path.join(HERE, 'suit_marks_extra.json'))
        frs, eyes = frames(s, marks, RECTS)
        dark_path = os.path.join(TEX, self.out)
        out = Image.open(dark_path).convert('RGBA'); op = out.load()
        # the old red bits come out (the hand-placed ones were only on some frames), then the logo goes on
        for y in range(out.height):
            for x in range(out.width):
                if op[x, y][3] and op[x, y][:3] in (self.OLD_RED, self.LEGS, self.BODY) and (x, y) not in eyes:   # (so running it again is safe)
                    op[x, y] = self.SUIT_GREY + (255,)
        n = 0
        for f in frs.values():
            st = spider_logo(f, max(5, 2 * int(round(f.hw)) + 1), max(6, int(round(f.tL * 0.95))))
            for (x, y), ch in st.items():
                if op[x, y][3] and op[x, y][:3] != (0, 0, 0):
                    op[x, y] = (self.BODY if ch == 'B' else self.LEGS) + (255,); n += 1
        # red eyes on every frame, like the ones on the swing frames
        for (x, y) in eyes:
            if op[x, y][3]:
                op[x, y] = self.EYE + (255,)
        out.save(dark_path)
        print('wrote', dark_path, n, 'logo pixels')
        return frs


def superior_arms():
    """Superior's red arms: Iron Spider's arm overlay, drawn again in red"""
    src = os.path.join(TEX, 'spiderman_ironspider_arms.png')
    im = Image.open(src).convert('RGBA'); px = im.load()
    swap = {(248, 184, 0): (214, 18, 18), (216, 160, 16): (140, 0, 0), (255, 224, 96): (255, 140, 120)}
    for y in range(im.height):
        for x in range(im.width):
            p = px[x, y]
            if p[3] and p[:3] in swap:
                px[x, y] = swap[p[:3]] + (p[3],)
    path = os.path.join(TEX, 'spiderman_superior_arms.png')
    im.save(path); print('wrote', path)


SUITS = {c.name: c for c in (Ultimate, FutureFoundation, Superior, ElectroProof, Armor, Damaged, Peter, Dark)}

if __name__ == '__main__':
    names = sys.argv[1:] or list(SUITS)
    for n in names:
        SUITS[n]().build()
        if n == 'superior':
            superior_arms()
