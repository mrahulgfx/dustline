"""Draws the picture on the boughs of a pine: a flat spray of needles with see-through gaps (left three quarters), and bark (right quarter).
Run: python native/art/needles.py"""
import math, os, random
from PIL import Image, ImageDraw, ImageFilter
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); N, S = 1024, 2; random.seed(7)
wide, tall = 768 * S, N * S
spray = Image.new('RGBA', (wide, tall), (0, 0, 0, 0)); pen = ImageDraw.Draw(spray)
def green(k): return tuple(int(v * k) for v in random.choice(((74, 104, 62), (66, 98, 60), (86, 112, 64), (60, 88, 62)))) + (255,)
def twig(x, y, angle, length, needle):
    """A twig from a point, bending a little towards the tip, with needles on both sides."""
    steps = max(4, int(length / (4.2 * S))); bend = random.uniform(-.12, .12); points = [(x, y)]
    for i in range(steps):
        a = angle + bend * i / steps; points.append((points[-1][0] + math.cos(a) * length / steps, points[-1][1] - math.sin(a) * length / steps))
    for i, (px, py) in enumerate(points):
        u = i / steps; a = angle + bend * u; size = needle * (1 - .45 * u ** 3) * random.uniform(.8, 1.15)
        for side in (-1, 1):
            b = a + side * random.uniform(.55, .95) * (1 - .55 * u); end = (px + math.cos(b) * size, py - math.sin(b) * size)
            pen.line([(px, py), end], fill=green(random.uniform(.7, 1.25)), width=round(2.3 * S))
    pen.line(points, fill=(84, 66, 48, 255), width=round(3 * S))
rows = 21
for i in range(rows):
    v = .03 + .83 * i / (rows - 1); y = tall * (1 - v); reach = wide * .47 * min(1, .45 + v * 2.2) * (1 - v ** 2.2) + 26 * S
    for side in (-1, 1):
        angle = math.pi / 2 - side * random.uniform(.8, 1.0); length = reach / max(.5, abs(math.cos(angle))) * random.uniform(.8, 1)
        twig(wide / 2, y - random.uniform(0, 14) * S, angle, length, 30 * S)
        # Smaller twigs fork off the long ones.
        for f in (.3, .52, .74):
            if length > 90 * S: q = (wide / 2 + math.cos(angle) * length * f, y - math.sin(angle) * length * f); twig(*q, angle + random.choice((-1, 1)) * random.uniform(.45, .7), length * .34 * (1.1 - f), 25 * S)
twig(wide / 2, tall * .99, math.pi / 2, tall * .9, 27 * S); pen.line([(wide / 2, tall), (wide / 2, tall * .35)], fill=(78, 60, 44, 255), width=7 * S)
spray = spray.resize((768, N), Image.LANCZOS)
# The gaps carry the green of the needles round them, so that no dark edge shows.
a = np.asarray(spray).astype(float); alpha = a[..., 3:] / 255; blur = lambda x: np.asarray(Image.fromarray(np.clip(x, 0, 255).astype('uint8')).filter(ImageFilter.GaussianBlur(9))).astype(float)
around = (blur(a[..., :3] * alpha) + np.array([70, 98, 60]) * .02) / (blur(a[..., 3])[..., None] / 255 + .02); rgb = a[..., :3] * alpha + around * (1 - alpha)
sheet = np.zeros((N, N, 4)); sheet[:, :768, :3], sheet[:, :768, 3] = rgb, a[..., 3]
# Bark: long plates with dark cracks, repeating from top to bottom.
rng = np.random.default_rng(3); y, x = np.mgrid[0:N, 0:256] / 256.; crack = 0
for k in range(9): f, g = int(rng.integers(3, 14)), int(rng.integers(1, 5)); crack = crack + np.sin(math.tau * (x * f + .35 * np.sin(math.tau * y * g / 4 * 1 + k)) + rng.uniform(0, 6)) / 3
tone = np.clip(.62 + .3 * crack, .25, 1.1) + rng.normal(0, .05, crack.shape); sheet[:, 768:, :3] = np.array([112, 88, 70]) * tone[..., None]; sheet[:, 768:, 3] = 255
Image.fromarray(np.clip(sheet, 0, 255).astype('uint8')).save(os.path.join(HERE, '..', 'assets', 'textures', 'needles.png'), optimize=True)
