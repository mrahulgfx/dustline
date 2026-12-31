"""Paints the night and dusk skies for the last two missions as cube faces stacked top to bottom, like sky.py. Run: python native/art/skies.py"""
import os
import numpy as np
from PIL import Image
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'textures'); rng = np.random.default_rng(5)
SUN = np.array([24, 21, -39.]) / np.linalg.norm([24, 21, -39.]); LOW = np.array([24, 5, -39.]) / np.linalg.norm([24, 5, -39.])
def noise(p, seed):
    """Smooth value noise over 3-D points."""
    i = np.floor(p).astype(np.int64); f = p - i; f = f * f * (3 - 2 * f); total = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                n = (i[..., 0] + a) * 374761393 + (i[..., 1] + b) * 668265263 + (i[..., 2] + c) * 2147483647 + seed * 1274126177
                n = ((n ^ (n >> 13)) * 1274126177) & 0x7fffffff; n = ((n ^ (n >> 16)) & 0xffff) / 65535.
                total = total + n * np.where(a, f[..., 0], 1 - f[..., 0]) * np.where(b, f[..., 1], 1 - f[..., 1]) * np.where(c, f[..., 2], 1 - f[..., 2])
    return total
def cloud(d, stretch, seed, octaves=5):
    # Seen on a flat layer overhead, so clouds bunch up toward the horizon.
    q = np.stack([d[..., 0], np.zeros_like(d[..., 0]), d[..., 2]], -1) / (np.maximum(d[..., 1:2], 0) + .16) * stretch
    return sum(noise(q * 2 ** k + k * 7.3, seed + k) * .5 ** k for k in range(octaves)) / (2 - .5 ** (octaves - 1))
def ramp(y, stops): xs, cs = zip(*stops); cs = np.array([[int(c[k:k + 2], 16) for k in (0, 2, 4)] for c in cs], float); return np.stack([np.interp(y, xs, cs[:, k]) for k in range(3)], -1)
step = lambda x, a, b: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
def night(d, size):
    y = d[..., 1]; c = ramp(y, [(-1, '0b0d11'), (-.03, '141a22'), (0, '3a4c62'), (.1, '26364b'), (.35, '131e2e'), (1, '080c16')])
    s = (d @ SUN)[..., None]; veil = step(cloud(d, 1.1, 3), .5, .82)[..., None] * step(y, .0, .1)[..., None]
    if size > 300:
        g = d * 190; cell = np.floor(g).astype(np.int64); h = ((cell[..., 0] * 73856093) ^ (cell[..., 1] * 19349663) ^ (cell[..., 2] * 83492791)) & 0xfffff
        near = np.linalg.norm(g - cell - .5, axis=-1); bright = ((h >> 10) / 1023.) ** 4; star = (h % 1000 < 9) * np.clip(1 - near / (.25 + .3 * bright), 0, 1) * (.35 + 1.1 * bright) * step(y, .02, .25)
        c = c + star[..., None] * np.array([214, 228, 255.]) * (1 - veil)
    c = c * (1 - .35 * veil) + veil * np.array([30, 39, 54.]) * (.7 + 1.6 * np.clip(s, 0, 1) ** 24)
    c = c + np.array([120, 155, 220.]) * (.5 * np.clip(s, 0, 1) ** 420 + .16 * np.clip(s, 0, 1) ** 40)
    disc = step(s, .99965, .99972); return c * (1 - disc) + disc * np.array([238, 244, 255.]) * (.82 + .18 * noise(d * 240, 9)[..., None])
def dusk(d, size):
    y = d[..., 1]; c = ramp(y, [(-1, '3a342f'), (-.05, '5a5450'), (0, 'd3a283'), (.07, 'bd8d7c'), (.2, '8a8392'), (.5, '4f6181'), (1, '2c3d5c')])
    flat = d * [1, 0, 1]; flat /= np.linalg.norm(flat, axis=-1, keepdims=True) + 1e-9; west = np.clip(flat @ (LOW * [1, 0, 1] / np.hypot(LOW[0], LOW[2])), 0, 1)[..., None]; s = np.clip(d @ LOW, 0, 1)[..., None]
    c = c + np.array([110, 52, 12.]) * west ** 3 * np.exp(-np.abs(y[..., None] - .04) * 7) + np.array([255, 170, 90.]) * (.55 * s ** 900 + .3 * s ** 30)
    bars = step(cloud(d * [1, 1, .55], .8, 21), .47, .74)[..., None] * step(y, .01, .09)[..., None]
    lit = np.array([68, 72, 96.]) + (np.array([255, 168, 118.]) - [68, 72, 96.]) * np.clip(west ** 2 * np.exp(-np.maximum(y, 0)[..., None] * 3.2) * 1.15, 0, 1)
    return c * (1 - .82 * bars) + lit * .82 * bars
for name, paint in (('night', night), ('dusk', dusk)):
    for size, file in ((1024, name), (256, name + '_light')):
        t = (np.arange(size) + .5) / size * 2 - 1; s, v = np.meshgrid(t, t); one = np.ones_like(s); faces = []
        for x, y, z in ((one, -v, -s), (-one, -v, s), (s, one, v), (s, -one, -v), (s, -v, one), (-s, -v, -one)):
            d = np.stack([x, y, -z], -1); faces.append(paint(d / np.linalg.norm(d, axis=-1, keepdims=True), size))  # cube maps are left-handed, the world is right-handed
        out = np.concatenate(faces); out = out + rng.uniform(-.8, .8, out.shape)  # breaks up banding
        Image.fromarray(out.clip(0, 255).astype(np.uint8)).save(os.path.join(OUT, file + '.jpg'), quality=94, subsampling=0)
