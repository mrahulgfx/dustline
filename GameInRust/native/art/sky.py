"""Turns the painted sky (source/clouds.jpg) into the six cube faces the engine samples, stacked top to bottom. Run: python native/art/sky.py"""
import os
import numpy as np
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'textures')
full = Image.open(os.path.join(HERE, 'source', 'clouds.jpg')).convert('RGB')
def cube(size, name, width):
    sky = np.asarray(full.resize((width, width // 2), Image.LANCZOS), np.float32)
    h, w, _ = sky.shape; t = (np.arange(size) + .5) / size * 2 - 1; s, v = np.meshgrid(t, t); one = np.ones_like(s); faces = []
    for x, y, z in ((one, -v, -s), (-one, -v, s), (s, one, v), (s, -one, -v), (s, -v, one), (-s, -v, -one)):
        z = -z  # cube maps are left-handed, the game world is right-handed
        n = np.sqrt(x * x + y * y + z * z)
        u = (np.arctan2(z, x) / (2 * np.pi) + .5) * w - .5; q = np.arccos(np.clip(y / n, -1, 1)) / np.pi * h - .5
        a, b = np.floor(u).astype(int), np.clip(np.floor(q).astype(int), 0, h - 2); fu, fq = (u - a)[..., None], np.clip(q - b, 0, 1)[..., None]
        p = lambda i, j: sky[b + j, (a + i) % w]
        faces.append((p(0, 0) * (1 - fu) + p(1, 0) * fu) * (1 - fq) + (p(0, 1) * (1 - fu) + p(1, 1) * fu) * fq)
    Image.fromarray(np.concatenate(faces).clip(0, 255).astype(np.uint8)).save(os.path.join(OUT, name), quality=93)
cube(1536, 'sky.jpg', 8192); cube(256, 'sky_light.jpg', 1024)
small = np.asarray(full.resize((1024, 512)), np.float32).sum(2); y, x = np.unravel_index(small.argmax(), small.shape)
a, e = (x / 1024 - .5) * 2 * np.pi, np.pi / 2 - y / 512 * np.pi; print('brightest direction', np.cos(e) * np.cos(a), np.sin(e), np.cos(e) * np.sin(a))
