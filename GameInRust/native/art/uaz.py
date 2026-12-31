"""Prepares the pictures of the jeep ("UAZ 001" by hawol, CC BY 4.0) at a size the game can afford, with the maker's badge painted out of the grille.
Run before machines.py -- jeep: python native/art/uaz.py"""
import os
from PIL import Image, ImageEnhance, ImageFilter
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'source', 'uaz', 'ready'); os.makedirs(OUT, exist_ok=True)
load = lambda n: Image.open(os.path.join(HERE, 'source', 'uaz', 'textures', f'material_{n}.png')).convert('RGB'); base = load('baseColor'); x0, y0, x1, y1 = 975, 495, 1150, 590
badge = base.crop((x0, y0, x1, y1)).convert('L').point(lambda v: 255 * (v > 135)).filter(ImageFilter.MedianFilter(3)).filter(ImageFilter.MaxFilter(13))
for name, size in (('baseColor', 2048), ('normal', 1024), ('metallicRoughness', 1024)):
    im = base if name == 'baseColor' else load(name); half = (x1 - x0) // 2
    # The bare mesh beside it on either side, moved along the slope of the grille.
    clean = Image.new('RGB', (x1 - x0, y1 - y0)); clean.paste(im.crop((x0 - 125, y0 + 26, x0 - 125 + half, y1 + 26)), (0, 0)); clean.paste(im.crop((x0 + half + 118, y0 - 24, x1 + 118, y1 - 24)), (half, 0))
    im.paste(clean, (x0, y0), badge)
    if name == 'baseColor': im = ImageEnhance.Brightness(ImageEnhance.Color(im).enhance(.72)).enhance(.78)  # the game's light is stronger than the maker's
    im.resize((size, size), Image.LANCZOS).save(os.path.join(OUT, name + '.png'))
