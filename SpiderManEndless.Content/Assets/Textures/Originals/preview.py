"""Contact sheet of every marked frame: python preview.py sheet.png out.png [scale] [keys-prefix]"""
import sys
from PIL import Image, ImageDraw
from ironspider_frames import F
from suit_regions import load_marks
import os

def contact(sheet_path, out, scale=6, rects=None, marks=None, cols=10, bg=(70, 110, 70, 255), only=None):
    im = Image.open(sheet_path).convert('RGBA')
    keys = [k for k in marks if (only is None or k.split(':')[0] in only)]
    tiles = []
    for k in keys:
        g, i = k.split(':'); x, y, w, h = rects[g][int(i)]
        t = Image.new('RGBA', (w, h), bg); t.alpha_composite(im.crop((x, y, x + w, y + h)))
        tiles.append((k, t.resize((w * scale, h * scale), Image.NEAREST)))
    cw = max(t.width for _, t in tiles) + 8; ch = max(t.height for _, t in tiles) + 20
    rows = (len(tiles) + cols - 1) // cols
    sheet = Image.new('RGBA', (cw * cols, ch * rows), (40, 40, 48, 255)); d = ImageDraw.Draw(sheet)
    for n, (k, t) in enumerate(tiles):
        cx, cy = (n % cols) * cw, (n // cols) * ch
        sheet.paste(t, (cx + 4, cy + 16)); d.text((cx + 4, cy + 2), k, fill=(255, 255, 255, 255))
    sheet.save(out)

if __name__ == '__main__':
    here = os.path.dirname(os.path.abspath(__file__))
    marks = load_marks(os.path.join(here, 'ironspider_emblems.json'))
    contact(sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 6, F, marks)
