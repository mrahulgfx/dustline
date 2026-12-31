"""Draws Dustline's logo from its outlines: the falcon, the slanted wordmark and both together, as SVG, PNG and a Windows icon.
Writes art/brand: the master files, `game-*.png` which the game carries inside itself, and `dustline.res`, the icon as the linker takes it. Run: python native/art/logo.py"""
import os, re, struct
from PIL import Image, ImageChops, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__)); BRAND = os.path.join(HERE, 'brand')
AMBER, BONE = '#FFA305', '#FAF6E6'
# Head and neck, the dark socket cut out of it, the eye inside that.
FALCON = ('M112,57 L1060,262 L1177,404 L1174,435 C1218,468 1244,512 1244,562 C1244,613 1217,663 1181,693 C1183,650 1176,616 1148,603 C1085,575 1012,565 945,565 C868,565 800,567 737,585 L56,866 L437,414 L574,352 Z '
          'M672,303 L760,320 L1150,438 L985,473 C950,481 914,478 885,457 C851,431 823,396 790,366 Z M914,390 L1012,421 C990,437 958,441 940,428 C925,418 917,405 914,390 Z')
# Upright letters, 193 high; the slant is added when they are drawn.
LETTERS = {
    'D': 'M58,0 H248 Q302,0 302,52 V122 C302,165 274,193 236,193 H58 Z M118,43 V143 H229 Q240,143 240,132 V52 Q240,43 231,43 Z',
    'U': 'M328,0 H393 V134 Q393,143 402,143 H486 Q495,143 495,134 V0 H560 V134 C560,170 540,193 508,193 H380 C348,193 328,170 328,134 Z',
    'S': 'M634,0 H806 L789,43 H657 Q648,43 648,52 V61 Q648,70 657,70 H764 C796,70 814,88 814,116 V140 C814,172 794,193 762,193 H576 L601,143 H740 Q749,143 749,134 V122 Q749,113 740,113 H634 C602,113 584,94 584,66 V48 C584,18 604,0 634,0 Z',
    'T': 'M832,0 H1040 V43 H963 V193 H898 V43 H814 Z', 'L': 'M1062,0 H1127 V144 H1261 V193 H1062 Z', 'I': 'M1285,0 H1350 V193 H1285 Z',
    'N': 'M1376,0 H1430 L1550,107 V0 H1614 V193 H1562 L1441,87 V193 H1376 Z', 'E': 'M1640,0 H1860 V43 H1705 V74 H1836 V116 H1705 V144 H1864 V193 H1640 Z',
}
WORD = ' '.join(LETTERS.values()); SLANT = .186
def outlines(d, steps=24):
    """The closed shapes of a path as lists of points."""
    shapes, at = [], (0, 0)
    for c, nums in re.findall(r'([MLHVQCZ])([^MLHVQCZ]*)', d):
        n = [float(v) for v in re.findall(r'-?[\d.]+', nums)]
        if c == 'M': shapes.append([]); at = (n[0], n[1])
        elif c == 'L': at = (n[0], n[1])
        elif c == 'H': at = (n[0], at[1])
        elif c == 'V': at = (at[0], n[0])
        elif c in 'QC':
            p = [at] + list(zip(n[::2], n[1::2])); k = len(p) - 1
            for i in range(1, steps):
                q = p
                while len(q) > 1: q = [tuple(a + (b - a) * i / steps for a, b in zip(u, v)) for u, v in zip(q, q[1:])]
                shapes[-1].append(q[0])
            at = p[k]
        if c != 'Z': shapes[-1].append(at)
    return shapes
def place(shapes, by, x, y, slant=0): return [[((px - slant * py) * by + x, py * by + y) for px, py in s] for s in shapes]
def bounds(shapes): xs, ys = zip(*[p for s in shapes for p in s]); return min(xs), min(ys), max(xs), max(ys)
def draw(parts, width, height, more=4):
    """Shapes over each other leave holes, as in the SVG. Drawn larger and shrunk for smooth edges."""
    out = Image.new('RGBA', (width, height))
    for shapes, colour in parts:
        mask = Image.new('1', (width * more, height * more))
        for s in shapes: one = Image.new('1', mask.size); ImageDraw.Draw(one).polygon([(x * more, y * more) for x, y in s], fill=1); mask = ImageChops.logical_xor(mask, one)
        soft = mask.convert('L').resize((width, height), Image.LANCZOS); flat = Image.new('RGBA', (width, height), colour); flat.putalpha(soft); out = Image.alpha_composite(out, flat)
    return out
falcon, word = outlines(FALCON), place(outlines(WORD), 1, 0, 0, SLANT)
def fit(shapes, colour, height, pad=0):
    a, b, c, d = bounds(shapes); by = height / (d - b); return draw([(place(shapes, by, pad - a * by, pad - b * by), colour)], round((c - a) * by) + 2 * pad, height + 2 * pad)
def square(size):
    a, b, c, d = bounds(falcon); by = size * (.96 if size > 32 else 1) / max(c - a, d - b); return draw([(place(falcon, by, (size - (a + c) * by) / 2, (size - (b + d) * by) / 2), AMBER)], size, size, 8)
def svg(name, box, body): open(os.path.join(BRAND, name), 'w', encoding='utf8', newline='\n').write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{" ".join(f"{v:g}" for v in box)}" role="img" aria-label="Dustline">{body}</svg>\n')
os.makedirs(BRAND, exist_ok=True)
a, b, c, d = bounds(falcon); e, f, g, h = bounds(word); bird = f'<path fill="{AMBER}" fill-rule="evenodd" d="{FALCON}"/>'; name = lambda more: f'<path fill="{BONE}" transform="{more}matrix(1 0 {-SLANT} 1 0 0)" d="{WORD}" fill-rule="evenodd"/>'
svg('dustline-falcon.svg', (a, b, c - a, d - b), bird); svg('dustline-wordmark.svg', (e, f, g - e, h - f), name(''))
# Together: the word is a little under half as tall as the bird and stands on its middle.
size = 2.05; gap = 250; x, y = c + gap - e * size, (b + d) / 2 - 193 * size / 2 + 10
svg('dustline-logo.svg', (a, b, x + g * size - a, d - b), bird + name(f'translate({x:g} {y:g}) scale({size}) '))
wide = 2400; by = wide / (x + g * size - a); both = draw([(place(falcon, by, -a * by, -b * by), AMBER), (place(word, size * by, (x - a) * by, (y - b) * by), BONE)], wide, round((d - b) * by) + 1); both.save(os.path.join(BRAND, 'dustline-logo.png'))
for n in (1024, 512, 256, 128, 64, 32): square(n).save(os.path.join(BRAND, f'dustline-falcon-{n}.png'))
fit(word, BONE, 300).save(os.path.join(BRAND, 'dustline-wordmark.png'))
sizes = (256, 128, 64, 48, 32, 24, 16); square(256).save(os.path.join(BRAND, 'dustline.ico'), sizes=[(n, n) for n in sizes], append_images=[square(n) for n in sizes[1:]])
# Close to the sizes they are shown at, because the game shrinks pictures without smoothing them. A clear edge keeps their sides soft.
fit(falcon, AMBER, 300, 2).save(os.path.join(BRAND, 'game-falcon.png')); fit(word, BONE, 130, 2).save(os.path.join(BRAND, 'game-wordmark.png')); fit(word, BONE, 48, 2).save(os.path.join(BRAND, 'game-wordmark-small.png'))
def entry(kind, name, data): head = struct.pack('<IIHHHHIHHII', len(data), 32, 0xffff, kind, 0xffff, name, 0, 0x1030, 1033, 0, 0); return head + data + bytes(-len(data) % 4)
ico = open(os.path.join(BRAND, 'dustline.ico'), 'rb').read(); count = struct.unpack('<HHH', ico[:6])[2]; group, res = ico[:6], entry(0, 0, b'')
for i in range(count): line = ico[6 + i * 16:22 + i * 16]; size, at = struct.unpack('<II', line[8:]); res += entry(3, i + 1, ico[at:at + size]); group += line[:12] + struct.pack('<H', i + 1)
open(os.path.join(BRAND, 'dustline.res'), 'wb').write(res + entry(14, 1, group))
print({n: os.path.getsize(os.path.join(BRAND, n)) for n in sorted(os.listdir(BRAND))})
