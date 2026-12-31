"""Prepares the four CC0 materials from polyhaven.com in source/polyhaven for floors and walls. Their colour is evened out to a neutral grey, so that the paint in sites.py decides it.
Run: python native/art/materials.py"""
import os
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); IN, OUT = os.path.join(HERE, 'source', 'polyhaven'), os.path.join(HERE, '..', 'assets', 'textures')
# Name in the game, its source, and how much of its light and dark to keep.
for name, source, keep in (('floor', 'concrete_floor_worn_001', 1.5), ('worn', 'concrete_floor_painted', .6), ('plaster', 'painted_plaster_wall', 1.5), ('ruin', 'cracked_concrete_wall', .85)):
    picture = np.asarray(Image.open(os.path.join(IN, source + '_Diffuse.jpg')).convert('RGB')) / 255.
    light = np.where(picture > .04045, ((picture + .055) / 1.055) ** 2.4, picture / 12.92); light = .5 * (light / light.mean((0, 1))).clip(.02, 9) ** keep; light = light.clip(0, 1)
    out = np.where(light > .0031308, 1.055 * light ** (1 / 2.4) - .055, light * 12.92)
    Image.fromarray((out * 255).astype('uint8')).save(os.path.join(OUT, name + '.jpg'), quality=92, subsampling=0)
    Image.open(os.path.join(IN, source + '_nor_gl.jpg')).convert('RGB').save(os.path.join(OUT, name + '_normal.jpg'), quality=92, subsampling=0)
    if name in ('floor', 'worn'): Image.open(os.path.join(IN, source + '_arm.jpg')).convert('RGB').save(os.path.join(OUT, name + '_rough.jpg'), quality=90)
    print(name, light.mean((0, 1)).round(2))
