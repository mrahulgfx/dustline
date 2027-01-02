"""Makes the surfaces that had none: painted steel and canvas, each as colour, normal and ORM pictures that repeat without a seam. All computed here.
They multiply the colour of the mesh, so their own colour is close to white. python Tools/surfaces.py"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
OUT = Path(__file__).resolve().parents[1] / 'Assets' / 'Textures'; N = 2048; rng = np.random.default_rng(7)
def cloud(low, high, fall=1.6):
    """Noise between two sizes, given in waves per picture. It repeats, because it is made of whole waves."""
    f = np.fft.fftfreq(N, 1 / N); r = np.hypot(*np.meshgrid(f, f)); w = np.where((r >= low) & (r <= high), np.maximum(r, 1) ** -fall, 0)
    x = np.fft.ifft2(np.fft.fft2(rng.normal(0, 1, (N, N))) * w).real; return (x - x.mean()) / x.std()
def step(x, a, b): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def bumps(h, strength):
    x, y = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength, (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength; l = np.sqrt(x * x + y * y + 1)
    return np.stack([-x / l, y / l, 1 / l], -1) * .5 + .5
def lines(many, length, wide, slope):
    """Thin strokes, drawn with their neighbours so that they run on over the edge."""
    im = Image.new('L', (N, N)); d = ImageDraw.Draw(im)
    for _ in range(many):
        x, y, a, l = *rng.uniform(0, N, 2), rng.normal(0, slope) + (np.pi / 2 if rng.random() < .35 else 0), rng.exponential(length); v = int(rng.uniform(70, 255)); w = int(rng.integers(1, wide + 1))
        for i in (-N, 0, N):
            for j in (-N, 0, N): d.line([x + i, y + j, x + i + l * np.cos(a), y + j + l * np.sin(a)], fill=v, width=w)
    return np.asarray(im.filter(ImageFilter.GaussianBlur(.7)), float) / 255
def save(name, colour, normal, rough, metal, ao):
    srgb = np.clip(colour, 0, 1) ** (1 / 2.2)
    for part, x in (('', srgb), ('_normal', normal), ('_rough', np.stack([ao, rough, metal], -1))): Image.fromarray((np.clip(x, 0, 1) * 255 + .5).astype('u1')).save(OUT / f'{name}{part}.jpg', quality=92, subsampling=0)
    print(name, 'mean', colour.mean().round(3))
# Painted steel, 4 m across: orange peel, shallow dents, scratches, chips down to primer and rust, and dirt that has run down.
big, mid, fine = cloud(2, 24), cloud(20, 160, 1.2), cloud(250, 900, .4); scratch = lines(900, 90, 2, .5)
chip = step(mid * .55 + cloud(60, 500, 1) * .7 + big * .35, 1.75, 1.95); rim = step(mid * .55 + 0, 9, 10)
halo = np.asarray(Image.fromarray((chip * 255).astype('u1')).filter(ImageFilter.GaussianBlur(7)), float) / 255
run = cloud(6, 200, .9); run = np.fft.ifft(np.fft.fft(run, axis=0) * np.exp(-(np.fft.fftfreq(N, 1 / N)[:, None] / 7.) ** 2), axis=0).real; run = step(run / run.std(), .6, 2.4)
tone = 1 - .13 * step(big, -.5, 2.2) - .05 * fine.clip(-1, 1) * .5 - .30 * run - .22 * np.minimum(1, halo * 2.2)
paint = np.stack([tone * 1., tone * (1 - .05 * run), tone * (1 - .13 * run)], -1); paint += scratch[..., None] * .10
rust = np.stack([.20 + .05 * mid, .085 + .02 * mid, .04 + .01 * mid], -1).clip(.02, 1); paint = paint * (1 - chip[..., None]) + rust * chip[..., None]
save('paint', paint, bumps(big * .9 + fine * .10 - chip * 1.3 - scratch * .5, .8), .50 + .10 * step(big, -1, 2) + .30 * chip + .18 * run - .08 * scratch, .12 * scratch, 1 - .35 * halo * (1 - chip))
# Canvas, 2 m across: a coarse weave, soft folds, seams of dirt and bleached patches.
v, u = np.mgrid[0:N, 0:N] / N * 2 * np.pi; threads = 220
over = (np.floor(u / (2 * np.pi) * threads) + np.floor(v / (2 * np.pi) * threads)) % 2; weave = np.where(over > 0, np.abs(np.sin(u * threads / 2)), np.abs(np.sin(v * threads / 2)))
fold = cloud(2, 9, 1.2); dirt = step(cloud(3, 40, 1.3) + .4 * mid, .3, 2.2); tone = (.80 + .20 * weave) * (1 - .30 * dirt) * (1 + .07 * fold.clip(-2, 2))
save('canvas', np.stack([tone, tone * (1 - .03 * dirt), tone * (1 - .10 * dirt)], -1), bumps(weave * .55 + fold * 6, 1.), .88 + .1 * dirt, 0 * tone, .72 + .28 * weave)
