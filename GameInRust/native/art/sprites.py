"""Paints the small effect pictures: glow, muzzle star, smoke, bullet hole, spark. Run: python native/art/sprites.py"""
import os
import numpy as np
from PIL import Image
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'textures'); N = 256; rng = np.random.default_rng(3)
y, x = np.mgrid[0:N, 0:N] / (N - 1) * 2 - 1; r, a = np.hypot(x, y), np.arctan2(y, x)
def noise(cells):
    out = np.zeros((N, N))
    for k in range(4):
        g = rng.random((cells * 2 ** k, cells * 2 ** k)).astype(np.float32); out += np.asarray(Image.fromarray(g).resize((N, N), Image.BICUBIC)) / 2 ** k
    return (out - out.min()) / (out.max() - out.min())
def save(name, alpha, shade=1.):
    rgb = np.repeat((np.clip(np.broadcast_to(shade, (N, N)), 0, 1) * 255)[..., None], 3, 2); Image.fromarray(np.dstack([rgb, np.clip(alpha, 0, 1) * 255]).astype(np.uint8)).save(os.path.join(OUT, 'fx_' + name + '.png'))
edge = np.clip(1 - r, 0, 1)
save('glow', edge ** 2.4)
star = sum(np.exp(-np.abs(np.sin((a - t) / 2)) * w) * np.clip(1 - r / l, 0, 1) ** 1.6 for t, w, l in zip(rng.permutation(9) * .698 + rng.random(9) * .3, rng.uniform(9, 22, 9), rng.uniform(.55, 1, 9)))
save('star', star * .9 + np.clip(1 - r * 2.6, 0, 1) ** .8)
n = noise(4); save('smoke', np.clip(edge * 1.9, 0, 1) ** 1.5 * np.clip(n * 1.5 - .22, 0, 1), .62 + .38 * n)
rim = r + (noise(9) - .5) * .28; save('hole', np.clip(1 - (rim - .2) * 5, 0, 1) + .55 * np.clip(1 - (rim - .25) * 1.9, 0, 1) * (rim > .2), np.where(rim < .3, .03, .32))
