"""Builds the places of missions 2 to 5 and the army truck again, with more on their houses, cabins and trucks than the scripts of the first game have.
Those scripts (GameInRust/native/art) stay as they are: they are read, given the functions below, and write into the folder named after `--`. Collision does not change.
blender --background --factory-startup --python Tools/places.py -- <folder> salt quarry pump north truck"""
import math, os, random, sys
from pathlib import Path
ART = Path(__file__).resolve().parents[1] / 'GameInRust' / 'native' / 'art'; OUT, *ONLY = sys.argv[sys.argv.index('--') + 1:]
OUT = os.path.abspath(OUT); os.makedirs(OUT, exist_ok=True)

CABIN = '''
import json as _json
_truck = truck; HOUSES = []; DOOR, TALL = 1.5, 2.2
def stop(x, z, a, u, v, w, d, low, high):
    """A collision box given in the house's own directions, which are turned by right angles."""
    c, s = round(math.cos(a)), round(math.sin(a)); gx, gz = x + u * c + v * s, z - u * s + v * c; w, d = (w, d) if c else (d, w); block([gx - w / 2, floor + low, gz - d / 2, gx + w / 2, floor + high, gz + d / 2])
def shell(x, z, a, m, L, D, h, u, kind, c, inside, thick=.14):
    """Four walls with a doorway at u in the front (+Z), a floor, a ceiling, light and things along the walls. People and bullets meet the same."""
    left, right = u - DOOR / 2 + L / 2, L / 2 - u - DOOR / 2
    for uu, ww in ((-L / 2 + left / 2, left), (L / 2 - right / 2, right)):
        box(uu, h / 2, D / 2 - thick / 2, ww, h, thick, kind, c, at=m); stop(x, z, a, uu, D / 2 - thick / 2, ww, thick, -1.5, h)
    box(u, (h + TALL) / 2, D / 2 - thick / 2, DOOR, h - TALL, thick, kind, c, at=m); stop(x, z, a, u, D / 2 - thick / 2, DOOR, thick, TALL, h)
    box(0, h / 2, -D / 2 + thick / 2, L, h, thick, kind, c, at=m); stop(x, z, a, 0, -D / 2 + thick / 2, L, thick, -1.5, h)
    for s in (-1, 1): box(s * (L / 2 - thick / 2), h / 2, 0, thick, h, D, kind, c, at=m); stop(x, z, a, s * (L / 2 - thick / 2), 0, thick, D, -1.5, h)
    stop(x, z, a, 0, 0, L, D, h - .1, h + .5)
    # Inside: boards, a lining, a tube of light and what soldiers leave behind
    box(0, .02, 0, L - .1, .06, D - .1, 'wood', 0x7a5a3c, at=m, bevel=0); box(0, h - .06, 0, L - .1, .06, D - .1, 'plaster', 0x9a978c, at=m, bevel=0)
    box(0, h / 2, -D / 2 + thick + .02, L - .3, h - .1, .03, 'plaster', inside, at=m, bevel=0)
    for s in (-1, 1): box(s * (L / 2 - thick - .02), h / 2, 0, .03, h - .1, D - .3, 'plaster', inside, at=m, bevel=0)
    for uu, ww in ((-L / 2 + left / 2, left - .1), (L / 2 - right / 2, right - .1)): box(uu, h / 2, D / 2 - thick - .02, ww, h - .1, .03, 'plaster', inside, at=m, bevel=0)
    for t in (-.5, 1.5): box(t * .0, h - .12, 0, min(1.6, L * .4), .05, .14, 'lamp', at=m); break
    back = -D / 2 + .5; free = -1 if u > 0 else 1
    # A shelf with boxes, a table with a radio and papers, and where there is room two bunks
    q = -free * (L / 2 - .42)
    for y in (.1, .7, 1.3, 1.9): box(q, y, -.1, .45, .04, min(1.8, D * .5), 'wood', 0x6b5238, at=m, bevel=0)
    for zz in (-1, 1): box(q, 1.0, -.1 + zz * min(.9, D * .25), .45, 2.0, .05, 'wood', 0x5a4634, at=m, bevel=0)
    r2 = random.Random(f'{x}|{z}')
    for y in (.12, .72, 1.32):
        for k in range(3): hh = r2.uniform(.18, .4); box(q, y + hh / 2, -.1 + (k - 1) * min(.55, D * .15), .32, hh, r2.uniform(.22, .4), 'paint', r2.choice((0x4b5a3c, 0x6b5238, 0x59646a, 0x8a4a2a, 0xa9a79c)), at=m)
    stop(x, z, a, q, -.1, .5, min(1.9, D * .5 + .1), -1.5, 2)
    if L > 6:
        for k in (0, 1):
            uu = free * (-L / 2 + 2.3 + k * 2.3)
            for y in (.45, 1.35): box(uu, y, back, 1.95, .08, .85, 'paint', 0x3a4a50, at=m); box(uu, y + .1, back, 1.88, .13, .78, 'canvas', 0x8d8a78, at=m); box(uu - .75, y + .2, back, .34, .1, .55, 'canvas', 0xc9c6b8, at=m)
            for e in (-1, 1):
                for f in (-1, 1): rod((uu + e * .96, 0, back + f * .4), (uu + e * .96, 1.75, back + f * .4), .025, 'paint', 0x2c3436, 8, at=m)
            stop(x, z, a, uu, back, 2.0, .9, -1.5, 1.8)
    HOUSES.append({'site': site, 'x': x, 'z': z, 'a': a, 'L': L, 'D': D, 'h': h, 'u': u, 'free': free})
def cabin(x, z, w, d, h, c, door=0, kind='metal'):
    """A site cabin of ribbed sheet that can be walked into. `door` 0 faces +Z, 1 faces -X, 2 faces -Z, 3 faces +X."""
    w, d = max(w, 3.4 if door % 2 else w), max(d, 3.4 if door % 2 == 0 and d < 2.5 else d); r = random.Random(f'{x}{z}'); a = (0, -math.pi / 2, math.pi, math.pi / 2)[door]; m = place(x, floor, z, a); L, D = (w, d) if door % 2 == 0 else (d, w); L = max(L, 3.2); dark, pale = 0x24282a, 0xa9a79c; u = -L * .225; h = max(h, 2.7)
    shell(x, z, a, m, L - .1, D - .1, h, u, kind, c, 0xb0ab9c)
    for s in (-1, 1):
        for t in (-1, 1): box(s * (L / 2 - .05), h / 2 + .1, t * (D / 2 - .05), .12, h - .1, .12, 'paint', 0x2c3436, at=m)
        for i in range(int(L / .3)):
            uu = -L / 2 + .3 + i * .3
            if s < 0 or abs(uu - u) > DOOR / 2 + .06: box(uu, h / 2 + .1, s * (D / 2 - .045), .06, h - .4, .04, kind, c, at=m, bevel=0)
    box(0, h + .03, 0, L + .16, .12, D + .16, 'paint', 0x2c3436, at=m); box(0, h + .1, 0, L - .2, .06, D - .2, 'metal', 0x5d6a6d, at=m)
    box(u, .03, D / 2 + .3, 1.7, .05, .6, 'concrete', 0x8a877c, at=m); box(L * .25, 1.5, D / 2 - .05, 1.05, .67, .3, 'glass', at=m); box(u, h - .1, D / 2 + .1, .3, .1, .16, 'lamp', at=m)
    # Door: frame, hinges, a canopy on brackets and a step of grating with a rail
    for s in (-1, 1): box(u + s * .78, 1.12, D / 2 + .01, .07, 2.2, .1, 'paint', dark, at=m)
    box(u, 2.24, D / 2 + .01, 1.63, .07, .1, 'paint', dark, at=m); box(u, 2.4, D / 2 + .36, 1.85, .05, .72, 'metal', 0x5d6a6d, at=m, tilt=.12)
    for s in (-1, 1): rod((u + s * .86, 2.1, D / 2 + .03), (u + s * .86, 2.36, D / 2 + .6), .018, 'paint', dark, 6, at=m)
    rod((u + .92, .05, D / 2 + .55), (u + .92, 1.1, D / 2 + .55), .022, 'paint', 0xc9a227, 8, at=m); rod((u + .92, 1.1, D / 2 + .55), (u + .92, 1.1, D / 2 + .04), .022, 'paint', 0xc9a227, 8, at=m)
    # Window: bars, sill and a drip edge
    v = L * .25
    for k in range(5): rod((v - .42 + k * .21, 1.14, D / 2 + .07), (v - .42 + k * .21, 1.86, D / 2 + .07), .012, 'paint', dark, 6, at=m)
    box(v, 1.07, D / 2 + .07, 1.28, .05, .16, 'paint', pale, at=m); box(v, 1.95, D / 2 + .06, 1.28, .04, .12, 'paint', pale, at=m)
    # Roof: gutter, downpipe, vent, cooler, aerial and a cable to a switch box
    box(0, h - .03, D / 2 + .14, L + .2, .09, .1, 'paint', dark, at=m); s = r.choice((-1, 1)); rod((s * (L / 2 + .02), h - .05, D / 2 + .13), (s * (L / 2 + .02), .1, D / 2 + .13), .035, 'paint', dark, 10, at=m)
    t = place(x, floor + h + .12, z, a); rod((L * .28, 0, -D * .2), (L * .28, .34, -D * .2), .09, 'metal', 0x7d868a, 14, at=t); rod((L * .28, .34, -D * .2), (L * .28, .42, -D * .2), .17, 'metal', 0x7d868a, 14, r2=.05, at=t)
    box(-L * .25, .27, -D * .15, .95, .5, .6, 'paint', pale, at=t); rod((-L * .25, .27, -D * .15 + .30), (-L * .25, .27, -D * .15 + .325), .2, 'paint', dark, 20, at=t)
    for k in range(6): box(-L * .25, .1 + k * .065, -D * .15 - .305, .8, .025, .02, 'paint', dark, at=t, bevel=0)
    rod((L * .42, 0, D * .3), (L * .42, 1.5, D * .3), .012, 'paint', dark, 5, at=t); q = -s
    box(q * (L / 2 + .07), 1.45, -D * .15, .14, .5, .36, 'paint', 0x66706a, at=m); rod((q * (L / 2 + .06), 1.7, -D * .15), (q * (L / 2 + .06), h, -D * .15), .02, 'paint', dark, 6, at=m)
    for k in range(4): box(0, .5 + k * (h - .7) / 3, -D / 2 - .02, L - .2, .05, .05, 'paint', dark, at=m, bevel=0)
def more_truck(m, tanker=False):
    """Everything that a real truck of this kind has and the first model lacks. Length 7.4 m, facing +Z."""
    b = lambda *a, kind='paint', c=OLIVE, **k: box(*a, kind=kind, c=c, at=m, **k); bar = lambda p, q, r, c=0x24282a, n=8, kind='paint', **k: rod(p, q, r, kind, c, n, at=m, **k); dark, deep, steel_ = 0x24282a, 0x3f4c33, 0x8b8f86
    # Front: headlights with rings and guards, indicators, a brush guard, winch, tow hooks, number plate
    for s in (-1, 1):
        bar((s * .82, 1.18, 3.5), (s * .82, 1.18, 3.56), .15, deep, 20); bar((s * .82, 1.18, 3.55), (s * .82, 1.18, 3.575), .125, steel_, 20); bar((s * .82, 1.18, 3.57), (s * .82, 1.18, 3.585), .105, 0xffffff, 20, 'lamp')
        for k in (-1, 0, 1): bar((s * .82 + k * .07, 1.05, 3.63), (s * .82 + k * .07, 1.31, 3.63), .008)
        bar((s * .82 - .12, 1.18, 3.63), (s * .82 + .12, 1.18, 3.63), .008); b(s * 1.08, 1.36, 3.12, .14, .09, .1, c=0xb5651d)
        for k in (-.38, .38): bar((s * .5 + k * .3, .62, 3.72), (s * .5 + k * .3, 1.62, 3.72), .024)
        bar((s * .72, .66, 3.7), (s * .72, .66, 3.86), .035, 0x6b2f22); bar((s * .72, .66, 3.86), (s * .72, .76, 3.86), .035, 0x6b2f22)
        # Cab doors: seams, hinges, handles, steps, mirrors with arms, wing edges and side lamps
        for zz in (.48, 1.68): b(s * 1.042, 1.62, zz, .012, 1.1, .018, c=dark, bevel=0)
        b(s * 1.042, 1.08, 1.08, .012, .018, 1.2, c=dark, bevel=0)
        for y in (1.25, 1.85): bar((s * 1.05, y - .06, 1.7), (s * 1.05, y + .06, 1.7), .022, deep)
        bar((s * 1.075, 1.5, .58), (s * 1.075, 1.5, .76), .014, steel_); b(s * 1.12, .62, 1.1, .3, .035, .62, c=dark); b(s * 1.12, .92, 1.1, .2, .03, .55, c=dark)
        for zz in (.86, 1.34): bar((s * 1.18, .6, zz), (s * 1.05, 1.02, zz), .014)
        b(s * 1.25, 1.17, 2.45, .05, .1, 1.5, c=deep); bar((s * 1.28, 2.1, 1.66), (s * 1.28, 2.44, 1.66), .012); b(s * 1.31, 2.27, 1.66, .03, .4, .24, c=dark)
        # Fuel tank with straps and cap, air bottles, tool box, chassis rivets, mud flaps, rear lamps
        bar((s * .98, .74, .3), (s * .98, .74, 1.2), .27, deep, 22)
        for zz in (.42, 1.06): bar((s * .98, .74, zz - .02), (s * .98, .74, zz + .02), .278, dark, 22)
        bar((s * 1.06, .98, .6), (s * 1.06, 1.05, .6), .05, steel_, 12); b(s * 1.0, .74, -.45, .36, .36, .7, c=deep); b(s * 1.185, .76, -.45, .015, .1, .1, c=steel_)
        for k in range(14): bar((s * .495, .82, 3.1 - k * .5), (s * .51, .82, 3.1 - k * .5), .022, dark, 6)
        b(s * 1.02, .62, -3.38, .42, .56, .025, c=0x17181a); b(s * .95, 1.02, -3.80, .2, .11, .05, c=0x7a1f18); b(s * .72, 1.02, -3.80, .12, .11, .05, c=0xb5651d)
        # Leaf springs and brake drums
        for zz in (2.45, -1.45, -2.7):
            for k in range(4): b(s * .72, .5 + k * .025, zz, .07, .018, 1.1 - k * .2, c=dark, bevel=0)
    bar((-.74, .62, 3.72), (.74, .62, 3.72), .024); bar((-.74, 1.62, 3.72), (.74, 1.62, 3.72), .024); bar((-.3, .72, 3.74), (.3, .72, 3.74), .1, steel_, 16); b(0, .5, 3.74, .52, .12, .012, c=0xd8d3c6, bevel=0)
    # Bonnet: louvres, latches, badge bar; windscreen wipers, sun visor, roof hatch, marker lamps, horn, snorkel and exhaust
    for s in (-1, 1):
        for k in range(8): b(s * .757, 1.38, 2.2 + k * .13, .012, .3, .035, c=dark, bevel=0)
        b(s * .76, 1.02, 2.7, .03, .09, .07, c=steel_); bar((s * .25, 1.84, 1.86), (s * .55, 2.14, 1.855), .007); b(s * .25, 1.82, 1.85, .05, .04, .05, c=dark)
    b(0, 2.36, 1.93, 1.8, .03, .3, c=deep, tilt=.25); bar((0, 2.46, .95), (0, 2.5, .95), .36, deep, 24); bar((0, 2.5, .95), (0, 2.53, .95), .3, OLIVE, 24)
    for k in range(5): bar((-.7 + k * .35, 2.49, 1.58), (-.7 + k * .35, 2.53, 1.58), .035, 0xb5651d, 10)
    bar((.62, 2.5, 1.35), (.62, 2.56, 1.62), .035, steel_, 12, r2=.07); bar((.82, 1.55, 2.0), (.82, 2.62, 1.92), .055, dark, 14); bar((.82, 2.62, 1.92), (.82, 2.74, 1.92), .1, dark, 14)
    bar((-1.08, .8, .2), (-1.08, 2.5, .2), .05, 0x4a3a30, 14); bar((-1.08, 1.2, .2), (-1.08, 2.2, .2), .085, 0x5b5550, 14)
    # Spare wheel and jerry cans behind the cab, axles and differential
    bar((.35, 1.55, .17), (.35, 1.55, -.03), .5, TYRE, 26); bar((.35, 1.55, .19), (.35, 1.55, .17), .27, OLIVE, 18)
    for s in (0, 1): b(-.5 - s * .3, 1.35, .1, .22, .5, .16, c=0x59633f); b(-.5 - s * .3, 1.63, .1, .1, .05, .05, c=dark)
    for zz in (2.45, -1.45, -2.7): bar((-.9, .52, zz), (.9, .52, zz), .07, dark, 12); bar((.05, .52, zz - .2), (.05, .52, zz + .2), .17, dark, 16)
    bar((.05, .6, 1.8), (.05, .55, -2.4), .05, dark, 10)
    if not tanker:
        # Load bed: boards, stake pockets, tailgate chains and hinges, lashing rope with its hooks, hoops under the canvas
        for s in (-1, 1):
            for y in (1.42, 1.60, 1.78): b(s * 1.205, y, -1.75, .012, .016, 3.96, c=dark, bevel=0)
            for k in range(9):
                zz = .08 - k * .46; bar((s * 1.215, 1.93, zz), (s * 1.215, 1.93, zz - .05), .02, steel_, 6)
                bar((s * 1.235, 1.93, zz - .02), (s * 1.235, 2.06, zz - .25), .008, 0xc9c2ab, 5); bar((s * 1.235, 2.06, zz - .25), (s * 1.235, 1.93, zz - .46), .008, 0xc9c2ab, 5)
            bar((s * 1.12, 1.9, -3.78), (s * 1.12, 1.35, -3.82), .012, steel_, 6); b(s * .8, 1.3, -3.79, .16, .1, .05, c=deep); b(s * .8, 1.9, -3.79, .1, .07, .05, c=steel_)
        for k in range(5):
            zz = .2 - k * .98
            for s in (-1, 1): bar((s * 1.222, 1.9, zz), (s * 1.222, 2.44, zz), .022, 0x6a6248); bar((s * 1.222, 2.44, zz), (s * .99, 3.06, zz), .022, 0x6a6248); bar((s * .99, 3.06, zz), (0, 3.15, zz), .022, 0x6a6248)
        b(0, .95, -3.9, .5, .05, .2, c=dark); bar((0, .82, -3.72), (0, .82, -3.95), .05, 0x6b2f22, 12)
def truck(x, z, turn, tanker=False): _truck(x, z, turn, tanker); more_truck(place(x, floor, z, turn), tanker)
'''
HOUSE = '''
def barracks(x, z, w, d, c, lit=True):
    """A log or plaster house with a steep roof and lit windows, which can be walked into; its ridge runs along the longer side."""
    long_x = w >= d; a = 0 if long_x else math.pi / 2; m = place(x, floor, z, a); L, D, h = max(w, d), min(w, d), 2.7; rise = D * .42; top = h + .4; dark, trim = 0x2c3436, 0x5a4634; slope = math.atan2(rise, D / 2); door = -L / 2 + 4.1
    shell(x, z, a, m, L, D, top, door, 'wood' if c == 0 else 'plaster', 0x7a5a3c if c == 0 else c, 0x8a6f50 if c == 0 else 0xb9b4a4, .2); stop(x, z, a, 0, 0, L, D, top, top + rise * .7)
    for s in (-1, 1):
        box(0, .12, s * (D / 2 + .06), L + .2, .3, .1, 'concrete', 0x77746b, at=m) if s < 0 else [box(uu, .12, D / 2 + .06, ww, .3, .1, 'concrete', 0x77746b, at=m) for uu, ww in ((-L / 2 + (door - .75 + L / 2) / 2, door - .75 + L / 2), ((door + .75 + L / 2) / 2, L / 2 - door - .75))]
        if c == 0:
            for i in range(11):
                y = .32 + i * .27
                if s < 0 or y > TALL + .1: rod((-L / 2 - .15, y, s * D / 2), (L / 2 + .15, y, s * D / 2), .135, 'wood', 0x8a6844, 8, at=m)
                else: rod((-L / 2 - .15, y, D / 2), (door - .78, y, D / 2), .135, 'wood', 0x8a6844, 8, at=m); rod((door + .78, y, D / 2), (L / 2 + .15, y, D / 2), .135, 'wood', 0x8a6844, 8, at=m)
                rod((s * L / 2, y - .12, -D / 2 - .15), (s * L / 2, y - .12, D / 2 + .15), .135, 'wood', 0x8a6844, 8, at=m)
        sl = math.hypot(D / 2 + .6, rise * (D / 2 + .6) / (D / 2)); box(0, top + rise / 2 - .05, s * (D / 4 + .15), L + 1.1, .16, sl, 'wood', 0x4e3b2b, at=m, tilt=s * slope); box(0, top + rise / 2 + .1, s * (D / 4 + .15), L + 1.16, .16, sl + .05, 'metal', 0x59646a, at=m, tilt=s * slope)
        b = bmesh.new(); e = [b.verts.new(m @ Vector(v)) for v in ((s * L / 2, top - .05, -D / 2), (s * L / 2, top - .05, D / 2), (s * L / 2, top + rise - .05, 0))]; b.faces.new(e); bmesh.ops.solidify(b, geom=b.faces[:], thickness=.1); put(b, 'wood', 0x6b5238)
        for i in range(int(L / 2.6)):
            u = -L / 2 + 1.5 + i * 2.6
            if s > 0 and i == 1: box(door, 2.66, D / 2 + .2, .3, .14, .16, 'lamp', at=m); continue
            box(u, 1.75, s * (D / 2 + .12), 1.2, 1.1, .08, 'paint', 0xc9c2ab, at=m); box(u, 1.75, s * (D / 2 - .02), 1.02, .92, .42, 'lamp' if lit and (i + (s > 0)) % 3 == 0 else 'glass', at=m); box(u, 1.75, s * (D / 2 + .2), .05, .92, .03, 'paint', 0xc9c2ab, at=m); box(u, 1.75, s * (D / 2 + .2), 1.02, .05, .03, 'paint', 0xc9c2ab, at=m)
    box(L * .28, top + rise + .1, D * .12, .6, 1.5, .6, 'concrete', 0x7b4a3a, at=m)
    for s in (-1, 1):
        out = D / 2 + .13
        # Gutter, downpipes, rafters' ends, standing seams of the tin roof and boards along the gable
        rod((-L / 2 - .5, top - .28, s * (D / 2 + .68)), (L / 2 + .5, top - .28, s * (D / 2 + .68)), .07, 'paint', dark, 12, at=m)
        for t in (-1, 1): rod((t * (L / 2 + .12), top - .3, s * (D / 2 + .62)), (t * (L / 2 + .12), top - .62, s * out), .04, 'paint', dark, 10, at=m); rod((t * (L / 2 + .12), top - .62, s * out), (t * (L / 2 + .12), .2, s * out), .04, 'paint', dark, 10, at=m)
        for i in range(int(L / .9) + 1): box(-L / 2 + i * .9, top - .16, s * (D / 2 + .42), .09, .14, .5, 'wood', trim, at=m, tilt=s * slope)
        reach = math.hypot(D / 2 + .6, rise * (D / 2 + .6) / (D / 2))
        for i in range(int((L + 1.1) / .5) + 1): box(-L / 2 - .55 + i * .5, top + rise / 2 + .195, s * (D / 4 + .15), .035, .05, reach, 'metal', 0x4d575c, at=m, tilt=s * slope, bevel=0)
        for e in (-1, 1):
            box(e * (L / 2 + .6), top + rise / 2 + .02, s * (D / 4 + .15), .05, .3, reach + .1, 'wood', trim, at=m, tilt=s * slope)
            if c != 0: box(e * L / 2, h / 2 + .4, s * D / 2, .2, h, .2, 'concrete', 0x8a877c, at=m)
        for i in range(int(L / 2.6)):
            u = -L / 2 + 1.5 + i * 2.6
            if s > 0 and i == 1:
                # A porch over the door: two posts, a small roof and a rail. The door itself turns in the game.
                box(u, 2.82, D / 2 + .95, 2.5, .09, 1.5, 'metal', 0x59646a, at=m, tilt=.16)
                for t in (-1, 1): box(u + t * 1.12, 1.45, D / 2 + 1.5, .11, 2.6, .11, 'wood', trim, at=m); box(u + t * 1.12, 1.0, D / 2 + .85, .06, .08, 1.3, 'wood', trim, at=m); box(u + t * .8, 1.1, out + .03, .1, 2.2, .12, 'wood', trim, at=m)
                box(u, 2.25, out + .03, 1.7, .1, .12, 'wood', trim, at=m); box(u, .03, D / 2 + .9, 2.3, .06, 1.4, 'wood', 0x6b5238, at=m); continue
            box(u, 1.16, s * (out + .1), 1.36, .06, .24, 'concrete', 0x8a877c, at=m); box(u, 2.36, s * (out + .05), 1.36, .1, .12, 'wood', trim, at=m)
            # Shutters, folded back
            for t in (-1, 1):
                box(u + t * .9, 1.75, s * (out + .0), .52, 1.1, .05, 'wood', 0x4f6050, at=m)
                for k in range(7): box(u + t * .9, 1.32 + k * .145, s * (out + .035), .44, .03, .03, 'paint', 0x3c4a3e, at=m, bevel=0)
    for y in (.0, .12): box(L * .28, top + rise + .86 + y, D * .12, .74 - y, .1, .74 - y, 'concrete', 0x8a877c, at=m)
    rod((L * .28, top + rise + .95, D * .12), (L * .28, top + rise + 1.3, D * .12), .13, 'metal', 0x3a3d40, 14, at=m)
    rod((-L * .3, top + rise, 0), (-L * .3, top + rise + 2.1, 0), .02, 'paint', dark, 6, at=m)
    for k in range(5): rod((-L * .3 - .5 + k * .05, top + rise + 1.3 + k * .18, 0), (-L * .3 + .5 - k * .05, top + rise + 1.3 + k * .18, 0), .008, 'paint', dark, 5, at=m)
    box(L / 2 + .09, 1.7, D * .2, .16, .55, .4, 'paint', 0x66706a, at=m); rod((L / 2 + .09, 1.95, D * .2), (L / 2 + .09, top, D * .2), .02, 'paint', dark, 6, at=m)
'''
def run(name, text, **more):
    # The archive is never written to: its scripts would save their scenes beside themselves.
    text = '\n'.join('pass' if line.startswith('bpy.ops.wm.save_as_mainfile') else line for line in text.split('\n')); assert 'save_as_mainfile' not in text, name
    exec(compile(text, str(ART / name), 'exec'), {'__file__': str(ART / name), '__name__': '__main__', **more})
def sites():
    t = (ART / 'sites.py').read_text(encoding='utf8')
    for a, b in (("LEVEL = os.path.join(HERE, '..', 'assets', 'level')", f'LEVEL = {OUT!r}'), ('# Everything belonging to the outpost', CABIN + '\n# Everything belonging to the outpost'), ('def logs(x, z, along_x=True, n=5):', HOUSE + '\ndef logs(x, z, along_x=True, n=5):')):
        assert t.count(a) == 1, a; t = t.replace(a, b)
    return t
places = [n for n in ONLY if n != 'truck']
if places: sys.argv = ['blender', '--', *places]; run('sites.py', sites() + f"\n_json.dump([h for h in HOUSES if h['site'] in ONLY], open(os.path.join({OUT!r}, 'houses.json'), 'w'))")
if 'truck' in ONLY:
    t = (ART / 'machines.py').read_text(encoding='utf8'); a = "read('sites.py').split('# Everything belonging')[0].split('\"\"\"', 2)[2]"; assert t.count(a) == 1
    # Only the truck, without pictures of it and without touching the archive's own files.
    t = t.replace(a, "SITES").replace("def done(name): bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', name + '.blend'), compress=True); export(name)", 'def done(name): export(name)')
    import re; a = "OUT = os.path.join(HERE, '..', 'assets', 'models')"; assert t.count(a) == 1; t = t.replace(a, f'OUT = {OUT!r}'); t = re.sub(r'(?m)^(\s*)shoot\(([^)]*\)[^)]*\)[^)]*)\); done', r'\1done', t)
    t = t.replace("todo = {'truck'", """def door():
    fresh(); b = lambda *a, c=0x4a5a52, **k: box(*a, kind='paint', c=c, **k)
    # Hinge at the origin, 1.46 m wide along +X, closed when it lies in the wall
    b(.73, 1.09, 0, 1.46, 2.14, .05)
    for y in (.5, 1.1, 1.72):
        for s in (-1, 1): b(.73, y, s * .03, 1.2, .46, .02, c=0x55675e)
    for s in (-1, 1): b(1.32, 1.05, s * .05, .05, .2, .03, c=0xb9b6aa); rod((1.32, 1.08, s * .09), (1.2, 1.08, s * .09), .014, 'metal', IRON, 8); b(.73, .14, s * .03, 1.38, .22, .01, c=0x8b8f86)
    for y in (.3, 1.1, 1.9): rod((0, y - .08, 0), (0, y + .08, 0), .03, 'metal', IRON, 10)
    gather(node('door')); done('door')
todo = {'door': door, 'truck'""", 1)
    sys.argv = ['blender', '--', 'truck', 'door']; run('machines.py', t, SITES=(ART / 'sites.py').read_text(encoding='utf8').split('# Everything belonging')[0].split('"""', 2)[2] + CABIN)
def colours_first(path):
    """Blender writes the painted colours as COLOR_1, behind a white COLOR_0 that the game would use."""
    import json, struct
    d = Path(path).read_bytes(); n = struct.unpack('<I', d[12:16])[0]; j = json.loads(d[20:20 + n]); changed = False
    for m in j['meshes']:
        for p in m['primitives']:
            if 'COLOR_1' in p['attributes']: p['attributes']['COLOR_0'] = p['attributes'].pop('COLOR_1'); changed = True
    if changed:
        t = json.dumps(j, separators=(',', ':')).encode(); t += b' ' * (-len(t) % 4); rest = d[20 + n:]
        Path(path).write_bytes(struct.pack('<III', 0x46546C67, 2, 20 + len(t) + len(rest)) + struct.pack('<II', len(t), 0x4E4F534A) + t + rest)
for model in Path(OUT).glob('*.glb'): colours_first(model)
