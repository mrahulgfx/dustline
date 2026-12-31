# The places of missions 8 to 12. Run by sites.py, whose pieces it uses; never on its own.
WARM, BRICK, OCHRE, BONE, SLATE = 0xb08e6c, 0x8a5a45, 0xa88a5c, 0xb9b2a0, 0x6d7478

def flats(x, z, w, d, h, c, base=0., sides='nsew', lit=.07, shut=True):
    """A block of flats: storeys of windows on the named sides, a cornice, balconies and what gathers on a roof. With a `base` it stands on something else and blocks nobody."""
    box(x, base + h / 2, z, w, h, d, 'ruin', c, bevel=0)
    if not base: box(x, .35, z, w + .16, .7, d + .16, 'concrete', 0x5d5a54, bevel=0); solid(x, z, w, d, h)
    box(x, base + h + .15, z, w + .5, .3, d + .5, 'concrete', 0x8a877c, bevel=0); box(x, base + h + .55, z, w + .1, .6, d + .1, 'ruin', c, bevel=0)
    storeys = max(1, int(h / 3.3)); tall = h / storeys
    for side in sides:
        along, out = (w, d / 2) if side in 'ns' else (d, w / 2); turn = {'s': 0, 'n': math.pi, 'e': math.pi / 2, 'w': -math.pi / 2}[side]; m = place(x, floor + base, z, turn); n = max(1, int(along / 2.7)); gap = along / n
        for f in range(storeys):
            y = f * tall + tall * .52
            for i in range(n):
                u = -along / 2 + (i + .5) * gap
                if f == 0 and not base:
                    # The ground floor: shuttered shops, and a door now and then
                    if shut and i % 3 == 1: box(u, 1.12, out + .03, 1.1, 2.24, .1, 'paint', random.choice((0x3a4a50, 0x5b3a2a, 0x47525a)), at=m, bevel=0); box(u, 2.4, out + .25, 1.6, .1, .6, 'concrete', 0x77746b, at=m, bevel=0)
                    elif shut: box(u, 1.35, out + .03, gap - .5, 2.3, .08, 'paint', random.choice((0x59646a, 0x6b5a48, 0x4a5a58)), at=m, bevel=0); [box(u, .4 + k * .24, out + .08, gap - .56, .03, .03, 'paint', 0x33393b, at=m, bevel=0) for k in range(9)]
                    continue
                on = random.random() < lit
                box(u, y, out + .02, 1.34, 1.62, .08, 'paint', 0xa8a497, at=m, bevel=0); box(u, y, out + .05, 1.12, 1.4, .06, 'lamp' if on else 'glass', at=m, bevel=0); box(u, y, out + .09, .05, 1.4, .03, 'paint', 0xa8a497, at=m, bevel=0); box(u, y - .84, out + .13, 1.5, .08, .26, 'concrete', 0x8a877c, at=m, bevel=0)
                if (i + f) % 4 == 2 and side in 'se':
                    box(u, y - .95, out + .55, 2.1, .12, 1.1, 'concrete', 0x77746b, at=m, bevel=0); box(u, y - .45, out + 1.08, 2.1, .9, .05, 'metal', IRON, at=m, bevel=0)
                    for s in (-1, 1): box(u + s * 1.03, y - .45, out + .56, .05, .9, 1.05, 'metal', IRON, at=m, bevel=0)
                elif random.random() < .12: box(u + .3, y - 1.15, out + .28, .8, .55, .4, 'paint', WHITE, at=m, bevel=0)
    for k in range(int(w * d / 60)): box(x + random.uniform(-w * .36, w * .36), base + h + .8, z + random.uniform(-d * .36, d * .36), random.uniform(.7, 2.2), random.uniform(.8, 1.8), random.uniform(.7, 2), 'metal', random.choice((SLATE, 0x8a8f8f, RUST)), bevel=0)
    rod((x + w * .3, base + h, z - d * .3), (x + w * .3, base + h + 3.4, z - d * .3), .03, 'metal', IRON, 6); [rod((x + w * .3 - .6, base + h + y, z - d * .3), (x + w * .3 + .6, base + h + y, z - d * .3), .015, 'metal', IRON, 4) for y in (2.4, 2.8, 3.2)]
def shell(x0, z0, x1, z1, h, c, doors={}, up=0., band=SEA, tall=0, windows=True):
    """An enterable building: inner walls and an outer face with openings, floor, ceiling, and storeys above that nobody reaches."""
    slab(x0, z0, x1, z1, h, beams=h > 5)
    for side, (ax, az, bx, bz, ox, oz) in {'n': (x0, z0, x1, z0, 0, -1), 's': (x0, z1, x1, z1, 0, 1), 'w': (x0, z0, x0, z1, -1, 0), 'e': (x1, z0, x1, z1, 1, 0)}.items():
        gaps = doors.get(side, ()); wall(ax, az, bx, bz, h, doors=gaps, tall=tall, band=band)
        lo, hi = (x0 - .5, x1 + .5) if oz else (z0 - .5, z1 + .5); marks = [lo] + [v for g in sorted(gaps) for v in (g - 1.12, g + 1.12)] + [hi]
        for a, b in zip(marks[::2], marks[1::2]):
            m, l = (a + b) / 2, b - a; px, pz = (m, az + oz * .35) if oz else (ax + ox * .35, m); w, d = (l, .3) if oz else (.3, l); box(px, h / 2 + .3, pz, w, h + .6, d, 'ruin' if site == 'city' else 'plaster', c, bevel=0); solid(px, pz, w, d, h + .5)
            w, d = (l, .36) if oz else (.36, l); box(px, .3, pz, w, .6, d, 'concrete', 0x5d5a54, bevel=0)
            for i in range(int(l / 3.4) if windows else 0):
                u = a + (i + .5) * l / int(l / 3.4); qx, qz = (u, az + oz * .52) if oz else (ax + ox * .52, u); w, d = (1.7, .06) if oz else (.06, 1.7); box(qx, 1.75, qz, w + .2 * (oz != 0), 1.3, d + .2 * (ox != 0), 'paint', 0xa8a497, bevel=0); w, d = (1.6, .1) if oz else (.1, 1.6); box(qx, 1.75, qz, w, 1.1, d, 'glass', bevel=0)
        for g in gaps:
            px, pz = (g, az + oz * .35) if oz else (ax + ox * .35, g); w, d = (2.24, .3) if oz else (.3, 2.24); box(px, (h + 2.9) / 2, pz, w, h + .6 - 2.3, d, 'ruin' if site == 'city' else 'plaster', c, bevel=0)
            px, pz = (g, az + oz * 1.1) if oz else (ax + ox * 1.1, g); w, d = (3, 1.4) if oz else (1.4, 3); box(px, 2.75, pz, w, .16, d, 'concrete', 0x77746b); box(px - ox * .3, 2.62, pz - oz * .3, .8 if oz else .3, .08, .3 if oz else .8, 'lamp', bevel=0)
    w, d, x, z = x1 - x0 + 1, z1 - z0 + 1, (x0 + x1) / 2, (z0 + z1) / 2
    if up: flats(x, z, w, d, up, c, base=h + .6)
    else: box(x, h + .72, z, w + .6, .28, d + .6, 'concrete', 0x77746b, bevel=0)
def antenna(x, z):
    """One of Horizon's transmitters: copper coils round a steel core."""
    lathe(x, z, [(2.1, 0), (2.1, .3), (1.7, .34), (1.7, .5)], 'metal', IRON); lathe(x, z, [(.7, .5), (.62, 2.5), (.9, 2.7), (.9, 3.3)], 'paint', STEEL)
    for k in range(5): lathe(x, z, [(1.0 - k * .05, .7 + k * .36), (1.15 - k * .05, .74 + k * .36), (1.15 - k * .05, .84 + k * .36), (1.0 - k * .05, .88 + k * .36)], 'metal', 0xb5702a)
    for k in range(6): a = k * math.tau / 6; rod((x + 1.6 * math.cos(a), .4, z + 1.6 * math.sin(a)), (x + .8 * math.cos(a), 3.3, z + .8 * math.sin(a)), .05, 'paint', 0x22272a, 8)
    solid(x, z, 3.6, 3.6, 3.3)
def crates(x, z, n=3, turn=0.):
    """Stacked green army boxes."""
    for k in range(n): m = place(x, floor + (k // 2) * .62, z, turn + .1 * (k % 3 - 1)); u = (k % 2 - .5) * 1.15; box(u, .31, 0, 1.08, .6, .7, 'wood', 0x5b6344, at=m); [box(u + s * .36, .31, 0, .07, .63, .73, 'metal', 0x3b4236, at=m, bevel=0) for s in (-1, 1)]; box(u, .4, .36, .3, .08, .03, 'paint', GREY, at=m, bevel=0)
    w, d = (2.4, .9) if abs(math.cos(turn)) > .7 else (.9, 2.4); solid(x, z, w, d, .7 * ((n + 1) // 2))
def tower(x, z, h, turn=0.):
    """A guard tower: steel legs, a cabin with a wide window all round and a searchlight."""
    for a in (-1, 1):
        for b in (-1, 1): rod((x + a * 1.5, -.2, z + b * 1.5), (x + a * 1.15, h, z + b * 1.15), .1, 'metal', IRON, 8)
        for y0, y1 in ((.3, h * .5), (h * .5, h - .1)): rod((x + a * 1.45, y0, z - 1.4), (x + a * 1.2, y1, z + 1.2), .035, 'metal', IRON, 6); rod((x - 1.4, y0, z + a * 1.45), (x + 1.2, y1, z + a * 1.2), .035, 'metal', IRON, 6)
    box(x, h, z, 3.4, .16, 3.4, 'metal', IRON); box(x, h + 2.75, z, 3.9, .14, 3.9, 'metal', 0x4d5b61)
    for a in (-1, 1): box(x + a * 1.62, h + .5, z, .1, .95, 3.3, 'metal', TEAL, bevel=0); box(x, h + .5, z + a * 1.62, 3.3, .95, .1, 'metal', TEAL, bevel=0); [rod((x + a * 1.6, h, z + b * 1.6), (x + a * 1.6, h + 2.7, z + b * 1.6), .05, 'metal', IRON, 6) for b in (-1, 1)]
    m = place(x, floor + h, z, turn); rod((0, 1.35, 1.75), (0, 1.35, 2.15), .24, 'paint', DARK, 16, .3, at=m); box(0, 1.35, 2.16, .3, .3, .02, 'lamp', at=m, bevel=0); solid(x, z, 3.2, 3.2, h)
def high_wall(x0, z0, x1, z1, h=4.6, c=0x9a978c):
    """A prison or harbour wall in cast panels, with wire on top."""
    along = abs(x1 - x0) > abs(z1 - z0); l = abs(x1 - x0) + abs(z1 - z0); n = max(1, round(l / 4)); s = -1 if (x1 - x0) + (z1 - z0) < 0 else 1
    for i in range(n): t = s * (i + .5) * l / n; x, z = (x0 + t, z0) if along else (x0, z0 + t); w, d = (l / n - .06, .3) if along else (.3, l / n - .06); box(x, h / 2, z, w, h, d, 'concrete', c if i % 2 else 0x8a877c, bevel=0); t = s * i * l / n; x, z = (x0 + t, z0) if along else (x0, z0 + t); box(x, h / 2 + .1, z, .42, h + .2, .42, 'concrete', 0x77746b, bevel=0)
    for k in range(3): dx, dz = (0, .16 * (k - 1)) if along else (.16 * (k - 1), 0); rod((x0 + dx, h + .3 + .12 * (k % 2), z0 + dz), (x1 + dx, h + .3 + .12 * (k % 2), z1 + dz), .015, 'metal', IRON, 4)
    for i in range(round(l / .9)):
        t = s * i * .9; x, z = (x0 + t, z0) if along else (x0, z0 + t); q = [(x + (.0 if along else .26 * math.cos(a)) + (s * .9 * a / math.tau if along else 0), h + .36 + .26 * math.sin(a), z + (.26 * math.cos(a) if along else 0) + (0 if along else s * .9 * a / math.tau)) for a in [k * math.tau / 7 for k in range(8)]]
        for a, b in zip(q, q[1:]): rod(a, b, .009, 'metal', GREY, 3)
    w, d = (l, .4) if along else (.4, l); solid((x0 + x1) / 2, (z0 + z1) / 2, w, d, h)
def bars(x0, x1, z, gap, h=3.4):
    """The barred front of a cell along x, with a door at `gap`."""
    k = x0
    while k < x1:
        if abs(k - gap) > .95: rod((k, 0, z), (k, h, z), .022, 'metal', IRON, 6)
        k += .16
    for y in (1.1, 2.3): [rod((a, y, z), (b, y, z), .03, 'metal', IRON, 6) for a, b in ((x0, gap - .95), (gap + .95, x1))]
    solid((x0 + gap - .95) / 2, z, gap - .95 - x0, .2, h); solid((x1 + gap + .95) / 2, z, x1 - gap - .95, .2, h)
def bunk(x, z):
    box(x, .42, z, 1, .12, 2, 'canvas', 0x59646a, bevel=.04); box(x, .2, z, .9, .36, 1.9, 'metal', IRON); solid(x, z, 1, 2, .5)
def table(x, z, w=1.6, d=.8, c=0x6b5238):
    box(x, .74, z, w, .05, d, 'wood', c); [box(x + a * (w / 2 - .08), .36, z + b * (d / 2 - .08), .07, .72, .07, 'wood', c, bevel=0) for a in (-1, 1) for b in (-1, 1)]; solid(x, z, w, d, .8)
def screens(x, z, turn, n=4, y=1.9):
    """A row of big wall screens over a console."""
    m = place(x, floor, z, turn)
    for k in range(n): u = (k - (n - 1) / 2) * 1.7; box(u, y, 0, 1.6, 1.0, .1, 'paint', DARK, at=m); box(u, y, .06, 1.48, .88, .02, 'glass', at=m, bevel=0)

random.seed(8)
# ---- Darwan: streets between blocks of flats, the safehouse under a garage, the intelligence office, the parking deck and the resistance's yard
if 'city' in ONLY:
    site, floor = 'city', 2.
    for q in ((-16, 76, 14, 14, 17, WARM), (-38, 74, 22, 10, 14, BONE), (-57, 76, 9, 16, 11, BRICK), (-57, 101, 9, 27, 17, SLATE), (-14, 104, 12, 26, 14, OCHRE), (-34, 126, 36, 10, 17, WARM),
              (16, 76, 14, 14, 14, BONE), (38, 75, 22, 12, 17, BRICK), (56, 78, 10, 20, 11, WARM), (16, 103, 14, 30, 17, SLATE), (42, 104, 26, 26, 11, OCHRE),
              (15, 44, 13, 15, 14, BRICK), (39, 47, 25, 9, 11, BONE), (57, 42, 10, 18, 17, WARM), (57, 17, 10, 18, 14, OCHRE), (36, 13, 22, 10, 17, SLATE), (14.5, 16, 12, 17, 14, BONE),
              (-13.5, 16, 10, 17, 14, WARM), (-13.5, 44, 10, 16, 17, OCHRE), (-56, 17, 10, 19, 14, BRICK), (-56, 43, 10, 16, 11, SLATE),
              (57, -20, 9, 20, 14, BRICK), (57, -46, 9, 18, 17, BONE), (-30, -14, 28, 11, 14, OCHRE), (-56, -15, 10, 14, 11, WARM), (-56, -48, 10, 14, 14, SLATE),
              (-57, -96, 9, 44, 14, WARM), (-12, -82, 8, 18, 11, BRICK), (-12, -108, 8, 22, 17, SLATE), (15, -80, 13, 15, 14, WARM), (39, -77, 25, 10, 17, SLATE), (57, -90, 9, 30, 14, OCHRE), (15, -109, 13, 25, 17, BONE), (42, -119, 34, 8, 14, BRICK)): flats(*q)
    for i, z in enumerate((-112, -88, -40, -20, 22, 40, 84, 108)):
        for s in (-1, 1): flats(s * 85, z, 14, 19, (14, 17, 11, 20)[(i + (s > 0)) % 4], (BONE, WARM, SLATE, BRICK, OCHRE)[(i * 2 + (s > 0)) % 5], sides='w' if s > 0 else 'e')
    # The town goes on out of reach
    for k in range(46):
        a = k * math.tau / 46; r = random.uniform(165, 250); x, z, h = r * math.cos(a), r * math.sin(a), random.uniform(12, 34); w = random.uniform(14, 24); box(x, h / 2, z, w, h, w * .8, 'concrete', random.choice((SLATE, 0x5d5a54, 0x77746b)), bevel=0)
        for _ in range(3): y = random.uniform(5, h - 2); box(x - math.copysign(w / 2 + .05, x) if abs(x) > abs(z) else x + random.uniform(-5, 5), y, z if abs(x) > abs(z) else z - math.copysign(w * .4 + .05, z), .1 if abs(x) > abs(z) else 1.2, 1.3, 1.2 if abs(x) > abs(z) else .1, 'lamp', bevel=0)
    # Barricades where the streets leave the district
    for z in (-134, 134): barrier(0, z, 16, True); solid(0, z, 24, 2, 3)
    for x in (-70, 70):
        for z in (-134, 134): barrier(x, z, 16, True); solid(x, z, 24, 2, 3)
    for s in (-1, 1):
        for z in (60, 0, -64): barrier(s * 98, z, 16, False); solid(s * 98, z, 2, 24, 3)
    # The checkpoint at the crossing, cars left in the streets
    truck(5.6, 51, 0); barrier(-6, 68.5, 5, True); barrier(6.5, 67.5, 4, True); sandbags(-7, 52); sandbags(-12, 64, False); cabin(-6.4, 47, 2.4, 2.4, 2.6, 0x8d9698, door=3)
    for x, z, t, c in ((-3.8, 92, .1, 0x5b2f2a), (4, 27, 3.1, 0x3b4a50), (-4.1, -20, .05, 0x6b675c), (3.9, -44, 0, 0x4a4038), (30, 63.6, 1.6, 0x59646a), (-34, 56.8, 1.5, 0x3a4a3a), (44, -3.4, 1.6, 0x7a6a50), (-52, 3.6, 1.55, 0x5b2f2a), (66.5, 30, 0, 0x3b4a50), (-66.4, -30, .1, 0x8a8f8f), (26, -67.4, 1.5, 0x4a4038)): wreck(x, z, t, c)
    for x, z, t in ((-7, 84, 1.57), (7, 40, -1.57), (-7, 18, 1.57), (7, -12, -1.57), (-7, -36, 1.57), (7, -58, -1.57), (-7, -100, 1.57), (-24, 66.6, 3.14), (40, 66.6, 3.14), (-40, 53.4, 0), (24, -6.6, 0), (-44, -6.6, 0), (40, -57.4, 3.14), (63.5, -30, 1.57)): lamp_post(x, z, 6.8, t)
    poles([(-8.4, 128), (-8.6, 98), (-8.4, 70)], 7); poles([(8.4, -6), (8.4, -34), (8.4, -60)], 7)
    # Farah's courtyard: a fire in a drum, benches, washing on a line
    for x, z, a in ((24, 34, 0), (44, 38, 1)): sandbags(x, z, bool(a))
    rod((38, 0, 31), (38, .88, 31), .3, 'metal', RUST, 18); box(38, .9, 31, .4, .05, .4, 'lamp'); solid(38, 31, .7, .7, .9); table(41, 25, 1.8, .8); crates(46, 27, 3); pallet(33, 23); logs(48, 34, False, 3); water_tower(50, 24, 5, RUST)
    rod((26, 3.2, 22), (26, 3.2, 38), .012, 'paint', DARK, 4); [box(26, 2.7, 24 + k * 1.7, .03, .9, 1.1, 'canvas', (0xb9b2a0, 0x7e2f2a, 0x4b5a6a, OCHRE)[k % 4], bevel=0) for k in range(7)]
    # The garage: a ramp under the flats and the cellar beside it
    flats(-32, 28, 26, 30, 13.2, BONE, base=5.4)
    box(-32, 3.55, 28, 26, 3.7, 1, 'ruin', BONE, bevel=0) if False else None
    for x, z, w, d in ((-44.6, 28, 1, 30), (-19.6, 28, 1, 30), (-32, 13.4, 26, 1), (-28.6, 42.6, 19, 1), (-29, 38.4, 18, 8)): box(x, 2.4, z, w, 6, d, 'ruin', BONE, bevel=0); solid(x, z, w, d, 6, y=-2.2 + 2)
    box(-41.2, 4.5, 42.6, 6.4, 1.8, 1, 'ruin', BONE, bevel=0); [box(-43.4 + i * .73, 3.7, 43.12, .4, .3, .05, 'paint', YELLOW if i % 2 else DARK, bevel=0) for i in range(7)]; box(-41.2, 3.4, 43.2, 1.2, .14, .3, 'lamp'); LAMPS.setdefault(site, []).append((-41.2, floor + 3.2, 43.8))
    n = 8
    for i in range(n):
        z0, z1 = 42 - i * 20 / n, 42 - (i + 1) * 20 / n; f = lambda z: 2 - 4.2 * (lambda t: t * t * (3 - 2 * t))(max(0, min(1, (41 - z) / 18))); ya, yb = f(z0), f(z1); floor = (ya + yb) / 2; box(-41.2, -.02, (z0 + z1) / 2, 5.6, .12, math.hypot(z0 - z1, ya - yb) + .04, 'floor', 0x6d716d, tilt=-math.atan2(ya - yb, z0 - z1), bevel=0)
    floor = 2.; box(-41.2, 3.5, 28, 5.8, .2, 28, 'concrete', CONC, bevel=0); [box(-43.9, .5, 28, .16, 6.2, 28, 'plaster', PALE, bevel=0), box(-38.5, .5, 38.2, .16, 6.2, 8.2, 'plaster', PALE, bevel=0)]
    floor = -2.2; box(-41.2, -.02, 18, 5.6, .12, 8.4, 'floor', 0x6d716d, bevel=0); slab(-38.4, 14, -20, 34, 3.1); box(-41.2, 2.6, 14.0, 5.8, 6.4, .2, 'plaster', PALE, bevel=0)
    wall(-38.4, 14, -38.4, 34, 3.1, doors=(19,), tall=6); wall(-38.4, 34, -20, 34, 3.1, tall=6); wall(-38.4, 14.1, -20, 14.1, 3.1, tall=6); wall(-20, 14, -20, 34, 3.1, tall=6)
    glow(-41.2, 19, 3.6, False); glow(-33, 19, 3.1); glow(-26, 28, 3.1)
    bunk(-21.2, 16); bunk(-21.2, 18.8); bunk(-23.6, 16); shelf(-30, 14.6); shelf(-33, 14.6); table(-28, 24, 2.4, 1.1); [box(-28 + k * .5, .79, 24 + .2 * (k % 2), .3, .02, .4, 'paint', WHITE, turn=k, bevel=0) for k in range(-2, 3)]; desk(-24.4, 32.4, math.pi, 3); crates(-36, 32, 4); rack(-37.4, 28.6, math.pi / 2); box(-28, 1.7, 33.72, 3, 1.5, .04, 'paint', 0xc4b48c); [box(-29.2 + k * .5, 1.3 + .22 * (k * 3 % 4), 33.68, .28, .2, .02, 'paint', (WHITE, RED, 0x7d8a90)[k % 3], bevel=0) for k in range(6)]
    # The intelligence office: a hall, a big room of desks and the records behind it
    floor = 2.; shell(14, -46, 50, -16, 3.4, SLATE, {'w': (-31,), 'n': (40,)}, up=13.2)
    wall(24, -46, 24, -16, doors=(-22, -40)); wall(24, -31, 50, -31, doors=(44,))
    desk(18, -27, math.pi / 2, 1); [box(16, .45, z, .5, .1, 1.6, 'wood', 0x6b5238) for z in (-20, -36)]; shelf(15, -42, math.pi / 2); shelf(23.2, -31, -math.pi / 2)
    for x, z, t in ((29, -26, 0), (34.5, -26, 0), (40, -26, 0), (29, -20.4, math.pi), (34.5, -20.4, math.pi), (40, -20, 0), (46.5, -24, -math.pi / 2)): desk(x, z, t, 2)
    screens(37, -16.6, math.pi, 4); [shelf(x, z) for z in (-36.4, -41.4) for x in (27, 29.4, 31.8, 36.4, 38.8)]; [cabinet(x, -45.3, 1.1, .6, 1.9, 0x59646a) for x in (27, 29, 31, 33)]; solid(30, -45.3, 7.4, .7, 1.9); desk(46.4, -43.4, 0, 2)
    for x, z in ((19, -22), (19, -31), (19, -41), (30, -23), (42, -23), (30, -39), (44, -38)): glow(x, z, lit=(x, z) != (19, -41))
    for _ in range(60): box(random.uniform(25, 49), .05, random.uniform(-45, -17), .21, .008, .3, 'paint', 0xd8d3c6, turn=random.uniform(0, 3), bevel=0)
    # The parking deck
    floor = 2.; box(-27, 3.95, -38, 26, .5, 24, 'concrete', 0x77746b, bevel=0)
    for x, z, w, d in ((-27, -50.2, 26.4, .4), (-27, -25.8, 26.4, .4), (-13.8, -38, .4, 24.4), (-40.2, -42.2, .4, 16), (-40.2, -26.9, .4, 2.2)): box(x, 2.65, z, w, 5.3, d, 'concrete', 0x8a877c, bevel=0); solid(x, z, w, d, 5.3); box(x, 1.7, z, w * .96 + .05, 1.6, d * .96 + .05, 'glass', bevel=0)
    m = math.atan2(4.2, 14); box(-47, 2.0, -31, math.hypot(14, 4.2), .3, 6, 'concrete', 0x77746b, bevel=0, at=place(0, floor, 0) @ Matrix.Translation((-47, 2.0, -31)) @ Matrix.Rotation(m, 4, 'Z') @ Matrix.Translation((47, -2.0, 31)))
    for z in (-34.3, -27.7): box(-47, 1.9, z, 14.2, 6.6 - .8, .4, 'concrete', 0x8a877c, bevel=0); solid(-47, z, 14.4, .4, 5.2)
    floor = 6.2; wreck(-20, -46, 0, 0x5b2f2a); wreck(-24.4, -46, 3.1, 0x59646a); wreck(-34, -46, .05, 0x3a4a3a); wreck(-18, -30, 1.57, 0x6b675c); cabin(-34, -29, 3, 3, 2.6, 0x8d9698, door=2); lamp_post(-27, -37, 5, 0); [box(-38 + k * 3, .012, -46, .1, .02, 5, 'paint', WHITE, bevel=0) for k in range(9)]
    # The transport yard and the resistance's truck
    floor = 2.; high_wall(-50, -76, -38, -76); high_wall(-30, -76, -17, -76); high_wall(-50, -114, -17, -114); high_wall(-17, -76, -17, -86); high_wall(-17, -94, -17, -114)
    truck(-46, -100, 0); truck(-46, -86, 0); hangar(-27, -106, 10, 12, 5.6, 0x6e7b80, along_x=True); cabin(-22, -82, 4, 3, 2.7, 0x8d9698, door=0); crates(-40, -110, 4); lamp_post(-33, -79, 6.8, 0); lamp_post(-20, -98, 6.8, -1.57); barrier(-34, -70.5, 4, True)
    truck(42, -104, math.pi / 2); sandbags(27, -96, False); sandbags(34, -110); crates(50, -112, 4); lamp_post(30, -112, 6, .6); table(50, -96); pallet(47, -98)

# ---- The Meridian detention facility: a walled yard, a mouth in the hill, and the cells inside
if 'jail' in ONLY:
    site, floor = 'jail', 6.
    portal(-44.2, 5.2, 3.7, 1, 11); way_down(); floor = 6.
    for s in (-1, 1): box(s * 3.4, 2.95, -43.9, .36, .06, .3, 'lamp'); LAMPS.setdefault(site, []).append((s * 3.4, floor + 2.9, -43.4))
    high_wall(-46, 58, -4, 58, 5); high_wall(4, 58, 46, 58, 5); high_wall(-46, -34, -46, 58, 5); high_wall(46, -34, 46, 58, 5); high_wall(-46, -34, -9, -34, 5); high_wall(9, -34, 46, -34, 5)
    for x, z, t in ((-42, 54, 2.4), (42, 54, -2.4), (-42, -29, .8), (42, -29, -.8)): tower(x, z, 6.4, t)
    for s in (-1, 1): box(s * 4.6, 3, 58, 1.2, 6, 1.4, 'concrete', CONC); solid(s * 4.6, 58, 1.2, 1.4, 6)
    box(0, 6, 58, 10.4, .8, 1.4, 'concrete', CONC); [box(-3.6 + i * .8, 5.75, 58.72, .42, .3, .05, 'paint', YELLOW if i % 2 else DARK, bevel=0) for i in range(10)]; box(0, 5.5, 58.5, 1.4, .1, .4, 'lamp')
    box(-3.2, 1.9, 56.6, .12, 3.6, 3.4, 'metal', TEAL, turn=.5); box(3.4, 1.9, 56.6, .12, 3.6, 3.4, 'metal', TEAL, turn=-.4)
    barracks(-29, 40, 15, 7, 0x9a978c); barracks(28, 40, 15, 7, 0x9a978c, False); shell(-38, -4, -20, 14, 3.4, 0x8a8f8f, {'e': (5,), 's': (-29,)}); desk(-33, 9, 0, 2); desk(-26, 0, math.pi, 2); [shelf(x, -3.3) for x in (-36, -33.6, -31.2)]; glow(-33, 5); glow(-25, 5); bunk(-37, 12)
    hangar(30, 8, 12, 20, 6, 0x6e7b80); truck(30, 8, 0); truck(16, 24, 2.8); container(38, -14, 0, TEAL); container(35, -14, 0, RUST); container(38, -14, 0, SLATE, 1); tank(-40, -18, 1.8, 4); tank(-36, -18, 1.8, 4); cabinet(-31, -20, 1.6, .9, 1.9); solid(-31, -20, 1.8, 1.1, 2); mast(18, -28, 20); water_tower(-14, -26, 7, RUST)
    # The exercise cages
    for x in (-8, 8): fence(x, 34, 8); fence(x, 44, 8); fence(x - 4, 39, 10, False); fence(x + 4, 39, 10, False); solid(x, 34, 8, .2, 2.2); solid(x, 44, 8, .2, 2.2); solid(x - 4, 39, .2, 10, 2.2); solid(x + 4, 39, .2, 10, 2.2); box(x, .45, 39, .5, .1, 3, 'wood', 0x6b5238)
    for x, z, t in ((-16, 50, 2.6), (16, 50, -2.6), (-16, 20, 1.57), (16, 8, -1.57), (-8, -18, .5), (9, -30, -1.2), (-24, -28, .3), (0, 68, 0)): lamp_post(x, z, 7, t)
    sandbags(-7, 28); sandbags(6, 12); sandbags(-10, 0, False); sandbags(-5, -24); sandbags(7, -20); barrier(-9, 66, 6, True); barrier(9, 72, 6, True); crates(20, -8, 4); crates(-14, 12, 3, 1.57); poles([(26, 130), (20, 104), (12, 80)])
    # Inside: registry, control room, cells, interrogation wing and the emergency passage
    floor = 2.; slab(-31, -117, 31, -72); solid(0, -118, 64, 2, 14); solid(31.4, -94.5, 2, 48, 14); solid(-31.4, -82, 2, 20, 14); solid(-31.4, -108.4, 2, 20, 14)
    box(0, 1.7, -116.9, 62, 3.4, .3, 'plaster', PALE, bevel=0); box(30.55, 1.7, -94.5, .3, 3.4, 45, 'plaster', PALE, bevel=0); JAILB = 0x6b4a3a
    wall(-31, -72, -2.6, -72, tall=14, band=JAILB); wall(2.6, -72, 31, -72, tall=14, band=JAILB); wall(-30.6, -72, -30.6, -117, doors=(-95,), band=JAILB)
    wall(-6, -72, -6, -117, doors=(-82, -111), band=JAILB); wall(6, -72, 6, -117, doors=(-80, -104), band=JAILB); wall(-31, -91, -6, -91, band=JAILB); wall(6, -91, 31, -91, band=JAILB)
    for s in (-1, 1): box(s * 3.9, 1.7, -91, 4.2, 3.4, .6, 'concrete', CONC, bevel=0); solid(s * 3.9, -91, 4.2, .6, 14); box(s * 1.86, 1.7, -91, .18, 3.4, .8, 'metal', YELLOW, bevel=0)
    # The registry: counters, shelves of files
    desk(-16, -76, math.pi, 2); desk(-20, -76, math.pi, 2); box(-12, .55, -81, .8, 1.1, 8, 'wood', 0x6b5238); solid(-12, -81, .8, 8, 1.1); [shelf(x, z) for z in (-84, -88) for x in (-28, -25.6, -23.2, -20.8, -18.4)]; [cabinet(-30, z, 1.1, .6, 1.9, 0x59646a, math.pi / 2) for z in (-75, -77, -79)]; solid(-30, -77, .7, 5.2, 1.9)
    # The control room: consoles, the switch for the lockdown, monitors
    for x in (14, 18.5, 23): desk(x, -76, math.pi, 3)
    screens(18.5, -72.5, 0, 6, 2.2); [rack(29.6, z, -math.pi / 2) for z in (-75, -76, -77, -78)]; cabinet(21, -90.2, 1.6, .7, 2, 0x66706a); solid(21, -90.2, 1.8, .9, 2); cabinet(25, -90.2, 1.6, .7, 2, 0x66706a); solid(25, -90.2, 1.8, .9, 2); desk(12, -86, math.pi / 2, 2)
    # Cells on the east side
    for x0, gap in ((6.4, 9), (14.6, 18), (22.8, 26)):
        bars(x0, x0 + 8, -109, gap); bunk(x0 + 6.8, -114.6); wall(x0 + 8.2, -109, x0 + 8.2, -117, t=.24, band=JAILB) if x0 < 20 else None
    for x0, gap in ((14.6, 18), (22.8, 26)): bars(x0, x0 + 8, -99, gap); bunk(x0 + 6.8, -93.4)
    wall(14.4, -91, 14.4, -99, t=.24, band=JAILB); wall(22.6, -91, 22.6, -99, t=.24, band=JAILB)
    # The interrogation wing: an anteroom, three rooms with one chair each, and the locker where prisoners' things are kept
    wall(-31, -101, -6, -101, doors=(-10, -28), band=JAILB); wall(-18, -101, -18, -117, doors=(-105,), band=JAILB); wall(-18, -91, -18, -101, doors=(-96,), band=JAILB); table(-26, -111, 1.8, .9, 0x59646a)
    for x, z in ((-12, -113), (-27, -114.4)): box(x, .46, z, .5, .07, .5, 'metal', IRON); box(x, .85, z - .24, .5, .7, .05, 'metal', IRON); [rod((x + a * .22, 0, z + b * .22), (x + a * .22, .46, z + b * .22), .02, 'metal', IRON, 6) for a in (-1, 1) for b in (-1, 1)]; rod((x, 3.4, z + .8), (x, 2.3, z + .8), .02, 'paint', DARK, 5); lathe(x, z + .8, [(.34, 2.1), (.08, 2.3)], 'paint', DARK, 16); lathe(x, z + .8, [(.2, 2.14), (.02, 2.13)], 'lamp', 0, 12)
    table(-10, -98, 2.2, .8, 0x59646a); [cabinet(x, -92, 1.1, .6, 2, 0x4d5b61) for x in (-15, -13, -11)]; solid(-13, -92, 5.2, .7, 2); shelf(-22, -92, 0); crates(-26, -99.6, 3)
    # The passage out to the west
    wall(-80, -98.2, -31, -98.2, tall=14, band=JAILB); wall(-80, -91.8, -31, -91.8, tall=14, band=JAILB); box(-55.5, -.02, -95, 49, .12, 6.4, 'floor', 0x6d716d, bevel=0); box(-55.5, 3.6, -95, 49, .4, 6.4, 'concrete', CONC, bevel=0)
    for i in range(12): x = -34 - i * 4; [box(x, 1.7, -95 + s * 3.0, .5, 3.4, .3, 'concrete', CONC, bevel=0) for s in (-1, 1)]; box(x, 3.25, -95, .5, .3, 6.2, 'concrete', CONC, bevel=0)
    for z, r, c in ((-92.4, .12, RUST), (-92.75, .07, TEAL), (-97.6, .1, STEEL)): rod((-31, 3.0, z), (-80, 3.0, z), r, 'metal', c, 10)
    for i, x in enumerate((-36, -44, -52, -60, -68, -76)): glow(x, -95, 3.4, True, lit=i != 3)
    for s in (-1, 1): box(-62, 1.7, -95 + s * 2.75, .9, 3.4, .9, 'metal', DOOR); box(-62, 1.7, -95 + s * 2.32, .6, 3.4, .06, 'paint', YELLOW, bevel=0); solid(-62, -95 + s * 2.8, 1, 1, 12)
    for s in (-1, 1): box(-82, 3.2, -95 + s * 5.4, 8, 6.4, 4.2, 'concrete', CONC, bevel=.08); solid(-82, -95 + s * 5.4, 8, 4.2, 14)
    box(-82, 4.9, -95, 8, 2.9, 7, 'concrete', CONC, bevel=0); box(-86.2, 3.6, -95, .3, .14, 1.2, 'lamp'); LAMPS[site].append((-87, floor + 3.4, -95))
    lamp_post(-104, -80, 6.5, 3); crates(-98, -103, 4); sandbags(-96, -86, False); container(-114, -100, 0, TEAL); barrier(-108, -66, 8, True)
    for x, z in ((4.8, -75), (-4.8, -88)): cabinet(x, z, .9, .5, 1.8, 0x66706a, math.pi / 2 if x < 0 else -math.pi / 2); solid(x, z, .6, 1, 1.8)
    for x, z in ((0, -76), (0, -86), (0, -98), (0, -111), (-22, -80), (-12, -86), (14, -80), (24, -84), (18, -104), (10, -112), (27, -104), (-12, -106), (-24, -106), (-12, -95), (-24, -95)): glow(x, z)

# ---- Red Harbour: container yard, assembly hall, archive, control building, two ships and the pier
if 'port' in ONLY:
    site, floor = 'port', 2.
    high_wall(-76, 96, -25, 96); high_wall(-15, 96, 71, 96)
    for s in (-1, 1): box(-20 + s * 5.2, 2.4, 96, .8, 4.8, .8, 'concrete', CONC)
    cabin(-28, 92, 3, 3, 2.7, 0x8d9698, door=3); barrier(-15, 106, 5, True); sandbags(-24, 86); lamp_post(-13, 99, 7, 3.1); lamp_post(-28, 88, 7, 1.6)
    cols = (RED, BLUE, TEAL, RUST, YELLOW, SLATE, 0x7d8a5a)
    for i, (x, z) in enumerate([(x, z) for x in (-60, -45, 2, 17, 32) for z in (56, 66, 76, 86)] + [(-60, 46), (48, 78), (48, 88), (62, 86)]):
        if (x, z) in ((2, 56), (-45, 86), (17, 76), (32, 56)): continue
        container(x, z, True, cols[i % 7]); container(x + 6.6, z, True, cols[(i * 3 + 1) % 7]) if x not in (48, 62) and i % 3 != 1 else None
        for l in range(1, 1 + i * 7 % 3): container(x, z, True, cols[(i + l * 2) % 7], l)
    ship(84, 32, 56, 13, 0x5b2320); ship(83.4, -34, 48, 12, 0x2c3f4e); crane(65.4, 34, 17); crane(65.4, -30, 17)
    for i in range(28): z = 118 - i * 8; rod((71.2, -.2, z), (71.2, .55, z), .2, 'paint', DARK, 12, .26); solid(71.2, z, .4, .4, .55); box(72.05, -1.2, z + 3, .25, 2.2, .7, 'paint', DARK, bevel=.08)
    for z in (62, 6): [box(x, .02, (62 + -60) / 2, .12, .05, 124, 'metal', RUST, bevel=0) for x in (62, 68.8)] if z == 62 else None
    # The assembly hall
    shell(-56, -6, -12, 34, 8, 0x7d8a90, {'e': (14, 28), 'n': (-20,)}, band=0x4d5b61, windows=False); wall(-44, -6, -44, 8, 8, doors=(4,), band=SEA); wall(-56, 8, -44, 8, 8, doors=(-47,), band=SEA)
    for i in range(10): z = -4 + i * 4; box(-34, 7.1, z, 43, .3, .25, 'metal', IRON, bevel=0); [rod((-55 + k * 4.2, 7.1, z), (-52.9 + k * 4.2, 7.9, z), .04, 'metal', IRON, 5) for k in range(10)]
    for x in (-40, -31, -22): antenna(x, 12)
    for z in (9.6, 14.4): box(-31, .08, z, 26, .14, .16, 'metal', YELLOW, bevel=0)
    box(-31, 6.3, 12, .5, .5, 12, 'metal', YELLOW); rod((-31, 6, 12), (-31, 4.2, 12), .03, 'paint', DARK, 5); [box(-31 + s * 22, 6.6, 12, .3, .5, 38, 'metal', YELLOW, bevel=0) for s in (-.92, .82)]
    for x, z, t in ((-40, 20, 0), (-31, 20, 0), (-22, 20, 0), (-36, 5, math.pi), (-27, 5, math.pi)): desk(x, z, t, 1, False)
    [shelf(x, 33) for x in (-54, -51.6, -49.2, -46.8)]; crates(-50, 24, 4); crates(-54, 16, 4, 1.57); crates(-16, 2, 4); crates(-42, 28, 3); crates(-18, 32, 2); [pallet(x, 27, .1) for x in (-34, -30)]; rack(-13, 20, -math.pi / 2); rack(-13, 21, -math.pi / 2)
    desk(-50, -4.6, 0, 3); shelf(-55, 2, math.pi / 2); shelf(-55, 5, math.pi / 2); cabinet(-46, -5.2, 1.1, .6, 1.9); solid(-46, -5.2, 1.2, .8, 1.9); table(-49, 4.4)
    for x in (-48, -36, -24): [glow(x, z, 7, lit=True) for z in (4, 18, 29)]
    # The archive and the control building
    shell(-52, -48, -28, -28, 3.4, 0x9a978c, {'e': (-34,), 's': (-46,)}, up=3.6); wall(-40, -48, -40, -28, doors=(-32,)); [rack(-50 + i * .76, -44.8, 0) for i in range(9)]; [shelf(x, -38) for x in (-50, -47.6, -45.2)]; desk(-43.4, -46.6, 0, 2); desk(-34, -46, 0, 2); desk(-31, -31, math.pi, 2); [shelf(-39.4, z, math.pi / 2) for z in (-46, -43, -40)]
    for x, z in ((-46, -42), (-46, -33), (-34, -42), (-34, -33)): glow(x, z)
    shell(10, -72, 40, -48, 3.4, BONE, {'s': (16,), 'w': (-54,)}, up=7.2, band=0x5b2f2a); wall(10, -60, 40, -60, doors=(25,), band=0x5b2f2a); wall(24, -60, 24, -48, doors=(-54,), band=0x5b2f2a)
    desk(14, -58.4, 0, 2); desk(29, -50, math.pi, 2); [shelf(x, -48.8) for x in (34, 36.4)]; box(35, .45, -58.6, 3, .5, .9, 'canvas', 0x5b2f2a); solid(35, -58.6, 3, .9, .9); table(36, -54, 1.8, 1.8)
    m = place(25, floor, -68.6); box(0, .76, 0, 3.4, .09, 1.3, 'wood', 0x4e3b2b, at=m); [box(s * 1.3, .37, 0, .6, .74, 1.1, 'wood', 0x4e3b2b, at=m) for s in (-1, 1)]; box(-.9, .95, .1, .5, .34, .04, 'paint', DARK, at=m); solid(25, -68.6, 3.4, 1.3, .85); screens(25, -71.6, 0, 5, 2.1); [box(x, .02, -66, 8, .03, 6, 'canvas', 0x5b2320, bevel=0) for x in (25,)]
    for x in (13, 37): rod((x, 0, -71), (x, 2.7, -71), .025, 'metal', YELLOW, 6); box(x + .35, 2, -71, .7, 1.1, .04, 'canvas', 0x7e1f1a)
    [shelf(10.6, z, math.pi / 2) for z in (-62.4, -64.8)]; crates(33, -62, 2); box(38.4, .5, -65, 1.4, 1, 3, 'wood', 0x4e3b2b); solid(38.4, -65, 1.4, 3, 1); box(12.4, .5, -68, 1.2, 1, 2, 'wood', 0x4e3b2b); solid(12.4, -68, 1.2, 2, 1)
    for x, z in ((16, -54), (32, -54), (18, -66), (32, -66)): glow(x, z)
    mast(36, -44, 22)
    # Along the quay and out on the pier
    truck(4, 32, 0); container(44, 40, False, SLATE); container(44, 32, False, RUST); container(40, -14, True, BLUE); container(40, -18, True, YELLOW); container(40, -14, True, RED, 1); container(24, 4, False, TEAL); container(24, -4, False, RED); tank(-66, -20, 3, 6); tank(-66, -30, 3, 6); hangar(0, -100, 14, 24, 7, 0x6e7b80, along_x=True); barracks(-50, -74, 16, 7, 0x9a978c)
    for x, z, a in ((-6, 44, 1), (12, 20, 0), (34, 14, 1), (52, 22, 0), (30, -30, 1), (4, -44, 1), (50, -60, 0), (78, -80, 0), (98, -86, 0), (22, -40, 1)): sandbags(x, z, bool(a))
    for q in ((12, 10, 4, 0), (-6, -10, 4, 1.57), (56, 58, 4, 1.57), (50, -8, 3, 0), (56, -70, 4, 0), (90, -87.4, 3, 0), (-20, -34, 4, 0)): crates(*q)
    for x, z in ((14, -20), (15.4, -20.6), (52, 12)): pallet(x, z, .1)
    for x, z, t in ((-6, 62, 1.57), (-6, 78, 1.57), (54, 66, 1.57), (56, 44, 1.57), (56, 12, 1.57), (56, -12, 1.57), (56, -50, 1.57), (-8, 26, 1.57), (-8, 4, 1.57), (6, -30, 0), (-24, -40, 1.57), (24, -44, 0), (0, -76, 0), (74, -78.6, 3.14), (100, -78.6, 3.14)): lamp_post(x, z, 7, t)
    for i in range(8):
        for s in (-1, 1): rod((76 + i * 7, -.1, -83 + s * 4.8), (76 + i * 7, .5, -83 + s * 4.8), .14, 'paint', YELLOW, 10); box(76 + i * 7, .55, -83 + s * 4.8, .16, .1, .16, 'lamp')

# ---- Directorate Seven's headquarters: one long building with its rooms, the yard before it, the landing place behind
if 'hq' in ONLY:
    site, floor = 'hq', 4.; HALL = 0x4b5a4c
    shell(-44, -64, 44, -16, 3.6, 0xa8a497, {'w': (-39,), 'e': (-39,), 's': (0,)}, up=7.2, band=HALL)
    wall(-44, -36, 44, -36, 3.6, doors=(-31, -4, 26), band=HALL); wall(-44, -42, 44, -42, 3.6, doors=(-30, -2, 28), band=HALL)
    for x in (-18, 10): wall(x, -36, x, -16, 3.6, band=HALL)
    for x in (-16, 12): wall(x, -64, x, -42, 3.6, band=HALL)
    for x in range(-40, 44, 8): glow(x, -39, 3.6)
    for x in (-36, -14, 8, 34): box(x, .45, -36.7, 1.8, .1, .5, 'wood', 0x6b5238); solid(x, -36.7, 1.8, .5, .5)
    # Stores, the intelligence division, the archive
    [shelf(x, z) for z in (-20, -25, -30) for x in (-41, -38.6, -36.2)]; crates(-24, -18, 4); crates(-28, -18, 3); table(-26, -27); table(-26, -23); glow(-36, -26, 3.6); glow(-25, -26, 3.6)
    for x, z, t in ((-13, -31, 0), (-13, -26, 0), (-13, -21, 0), (4, -31, 0), (4, -26, 0), (-7.5, -21, 0), (7, -20, 0)): desk(x, z, t, 2)
    screens(-4, -16.6, math.pi, 7, 2.2); box(-4, .6, -26, 2.6, 1.1, 2.6, 'paint', DARK); box(-4, 1.17, -26, 2.4, .04, 2.4, 'glass', bevel=0); solid(-4, -26, 2.6, 2.6, 1.1); glow(-11, -27, 3.6); glow(3, -27, 3.6); glow(-4, -21, 3.6)
    [rack(13 + i * .76, z, 0 if z > -28 else math.pi) for i in range(8) for z in (-20, -24)]; [shelf(x, z) for z in (-18, -23, -28, -32) for x in (33, 35.4, 39.4, 41.8)]; desk(29, -18, math.pi, 2); glow(17, -28, 3.6); glow(28, -24, 3.6); glow(37.5, -25, 3.6)
    # Evidence, communications, Hale's office
    [cabinet(x, -63.2, 1.1, .7, 2, 0x59646a) for x in (-42, -40, -38, -36)]; solid(-39, -63.2, 7.4, .8, 2); [shelf(x, z) for z in (-52, -57) for x in (-26, -23.6, -21.2)]; desk(-36, -55, 0, 2); table(-42, -50, .9, 2); crates(-20, -46, 3); glow(-37, -53, 3.6); glow(-23, -49, 3.6)
    for x in (-13, -9, 5, 9): desk(x, -61.6, 0, 3)
    [rack(-15.2, z, math.pi / 2) for z in (-46, -47, -48, -49)]; [rack(11.2, z, -math.pi / 2) for z in (-46, -47, -48, -49)]; screens(-2, -63.6, 0, 5, 2.3); table(-2, -51, 3, 1.4); glow(-9, -53, 3.6); glow(5, -53, 3.6)
    m = place(28, floor, -58.6); box(0, .76, 0, 3.2, .09, 1.3, 'wood', 0x4e3b2b, at=m); [box(s * 1.2, .37, 0, .6, .74, 1.1, 'wood', 0x4e3b2b, at=m) for s in (-1, 1)]; box(.9, .95, .1, .5, .34, .04, 'paint', DARK, at=m); box(-.6, .82, .1, .3, .02, .4, 'paint', WHITE, at=m); solid(28, -58.6, 3.2, 1.3, .85)
    box(28, .02, -54, 9, .03, 9, 'canvas', 0x2f4a3a, bevel=0); [box(x, 1.1, -63.4, 2.6, 2.2, .5, 'wood', 0x5b4634) for x in (20, 36)]; [box(x - 1 + k * .16, 1.2 + .7 * (k // 6 - .5), -63.1, .1, .42, .2, 'paint', random.choice((RED, TEAL, OCHRE, WHITE, DARK)), bevel=0) for x in (20, 36) for k in range(12)]; solid(20, -63.4, 2.6, .6, 2.2); solid(36, -63.4, 2.6, .6, 2.2)
    for x in (24, 32): rod((x, 0, -63), (x, 2.8, -63), .025, 'metal', YELLOW, 6); box(x + .35, 2.1, -63, .7, 1.1, .04, 'canvas', 0x3f5f66 if x < 28 else 0x4b5a3c)
    for x in (16, 40): box(x, .45, -50, 1, .5, 3, 'canvas', 0x4e3b2b); solid(x, -50, 1, 3, .9)
    glow(20, -53, 3.6); glow(36, -53, 3.6); box(28, 1.95, -63.72, 1.6, 1.1, .05, 'wood', 0x6b5238); box(28, 1.95, -63.68, 1.4, .9, .03, 'paint', 0x7d8a90)
    # The yard: fence, gate, flags, barracks and the motor pool
    for x0, x1, z in ((-74, -7, 70), (7, 74, 70), (-74, 74, -122)): fence((x0 + x1) / 2, z, x1 - x0, h=2.6); solid((x0 + x1) / 2, z, x1 - x0, .2, 2.7)
    fence(74, -26, 192, False, 2.6); solid(74, -26, .2, 192, 2.7); fence(-74, 16, 108, False, 2.6); solid(-74, 16, .2, 108, 2.7); fence(-74, -84, 76, False, 2.6); solid(-74, -84, .2, 76, 2.7)
    cabin(10, 66, 3.2, 3, 2.7, 0x8d9698, door=1); barrier(-5, 78, 5, True); barrier(6, 84, 5, True); [sandbags(x, z) for x, z in ((-12, 62), (12, 44), (-14, 20), (-64, -42), (46, -76), (24, -88))]
    for x in (-6, 0, 6): rod((x, 0, -8), (x, 9, -8), .06, 'paint', WHITE, 10, .035); box(x + .9, 8, -8, 1.7, 1.1, .03, 'canvas', (0x2f5673, 0x4b5a3c, 0xb9b2a0)[(x + 6) // 6]); solid(x, -8, .3, .3, 6)
    barracks(-44, 40, 20, 8, 0x9a978c); barracks(-44, 22, 20, 8, 0x9a978c); hangar(44, 34, 16, 26, 7, 0x59646a, along_x=True); truck(40, 34, math.pi / 2); truck(62, 10, 0); truck(66, 10, 0); crates(30, 24, 4); crates(56, 44, 4); container(64, 54, 0, OLIVE); container(60, 54, 0, OLIVE)
    mast(-60, -70, 26); dish(-52, 7.4, -76, 2.2, 2.6, -.5); rod((-52, 0, -76), (-52, 6.8, -76), .22, 'metal', IRON, 14); solid(-52, -76, .6, .6, 7); cabin(-46, -80, 4, 3, 2.7, 0x8d9698, door=0); tank(60, -56, 2, 4); container(56, -100, 1, OLIVE); crates(20, -110, 4); barracks(-24, -100, 16, 7, 0x9a978c, False)
    for x, z, t in ((-10, 52, 1.57), (10, 30, -1.57), (-20, 4, 0), (20, 4, 0), (-60, 0, 1.57), (-58, -38, 1.57), (54, -30, -1.57), (52, -70, -1.57), (22, -78, 0), (-20, -74, 0), (18, -116, 3), (54, -116, 3), (0, 88, 0)): lamp_post(x, z, 6.5, t)
    for k in range(10): a = k * math.tau / 10; box(36 + 10 * math.cos(a), .1, -100 + 10 * math.sin(a), .3, .16, .3, 'paint', YELLOW); box(36 + 10 * math.cos(a), .2, -100 + 10 * math.sin(a), .16, .05, .16, 'lamp')

def headstone(x, z):
    """An upright stone with a rounded head, deep in the ground, snow on it and round its foot."""
    rng = random.Random(f'{x:.1f},{z:.1f}'); m = place(x, floor, z, rng.uniform(-.05, .05)); h = rng.uniform(.8, .9)
    def slice_(outline, front, back, kind, c):
        b = bmesh.new(); rows = [[b.verts.new(m @ Vector((u, v, w))) for u, v in outline] for w in (front, back)]; n = len(outline)
        for k in range(n): b.faces.new((rows[0][k], rows[0][(k + 1) % n], rows[1][(k + 1) % n], rows[1][k]))
        b.faces.new(rows[0]); b.faces.new(rows[1]); put(b, kind, c, smooth=False)
    arc = [(.3 * math.cos(a), h - .13 + .13 * math.sin(a)) for a in [k * math.pi / 14 for k in range(15)]]
    slice_([(-.3, -.5), (.3, -.5)] + arc, .07, -.07, 'concrete', 0xb9b6aa); slice_([(u * 1.03, v + .035) for u, v in arc[1:-1]] + [(u, v - .01) for u, v in arc[-2:0:-1]], .085, -.085, 'plaster', 0xf4f7fb)
    for y, w in ((.52, .34), (.44, .26), (.36, .3)): box(0, y, .071, w, .022, .006, 'paint', 0x5d5a54, bevel=0, at=m)
    lathe(x + rng.uniform(-.06, .06), z, [(.62, -.12), (.5, -.01), (.36, .05), (.2, .085), (.02, .09)], 'plaster', 0xf4f7fb, 18)
# ---- The Horizon command complex: the fortress mouth, the chamber, and the terrace over the drop; far off, the cemetery
if 'peak' in ONLY:
    site, floor = 'peak', 20.
    portal(-25.2, 6.8, 4.4, 1, 9); GATEC = 0x8a5a1a
    for s in (-1, 1):
        box(s * 4.6, 3.4, -24.9, .5, .3, .4, 'paint', DARK); LAMPS.setdefault(site, []).append((s * 4.6, floor + 3.2, -24.2)); box(s * 4.6, 3.24, -24.8, .36, .06, .3, 'lamp')
        box(s * 13, 3, -20, 8, 6, 6, 'concrete', CONC, bevel=.12); solid(s * 13, -20, 8, 6, 6); box(s * 13, 3.9, -16.9, 5, .7, .3, 'glass'); box(s * 13, 6.2, -20, 8.8, .5, 6.8, 'concrete', 0x7d7d77, bevel=.1)
        tower(s * 22, 18, 6, 0)
    cabinet(6.2, -19.6, 1, .6, 1.7, 0x66706a); solid(6.2, -19.6, 1.1, .7, 1.7)
    barracks(-18, 4, 7, 13, 0x7d7d77); container(16, -4, 0, SLATE); container(19, -4, 0, OLIVE); truck(12, 14, 2.6); sandbags(-5, 6); sandbags(6, 14); sandbags(-8, 24, False); floor = 19.68; sandbags(10, 30); floor = 20.; sandbags(-3, -12); crates(8, 2, 4); crates(-8, -14, 3); mast(26, -8, 22); dish(24, 8, 4, 2.6, .5, -.4); rod((24, 0, 4), (24, 7.2, 4), .25, 'metal', IRON, 14); solid(24, 4, .7, .7, 7)
    for x, z, t in ((-8, 14, 1.2), (12, -12, -1.2), (6, 26, -2)): lamp_post(x, z, 6.5, t)
    # Down the slope everything has its own height
    floor = 18.66; lamp_post(-6, 36, 6.5, 1.2); floor = 13.; sandbags(8, 66, False); lamp_post(20, 66, 6.5, -1); floor = 12.02; sandbags(18, 78); floor = 11.75; logs(6, 78); floor = 8.36; logs(-26, 100, False); floor = 7.75; barrier(-10, 104, 4, True)
    # The central corridor
    floor = 20.; box(0, -.02, -43, 10.8, .12, 38, 'floor', 0x6d716d, bevel=0); box(0, 4.6, -46, 10.8, .4, 34, 'concrete', CONC, bevel=0)
    for s in (-1, 1):
        wall(s * 5.2, -61, s * 5.2, -24, 4.4, tall=14, band=GATEC)
        for i in range(8): box(s * 4.8, 2.2, -29 - i * 4.4, .5, 4.4, .5, 'concrete', CONC, bevel=0); box(s * 4.52, 1.27, -29 - i * 4.4, .06, .3, .5, 'paint', YELLOW, bevel=0)
        rod((s * 4.4, 4, -26), (s * 4.4, 4, -61), .12, 'metal', (RUST, TEAL)[s > 0], 12); rod((s * 4.0, 4.1, -26), (s * 4.0, 4.1, -61), .06, 'metal', STEEL, 10)
    for i in range(8): box(0, 4.25, -29 - i * 4.4, 10, .3, .5, 'concrete', CONC, bevel=0)
    for z in (-31, -40, -49, -58): glow(0, z, 4.4)
    crates(-3.4, -36, 3, 1.57); crates(3.4, -44, 3, 1.57); crates(-3.4, -53, 2, 1.57)
    for s in (-1, 1): box(s * 2.9, 2.2, -61, 4.2, 4.4, .8, 'concrete', CONC, bevel=0) if False else None
    # The command chamber: a sunken-looking ring of consoles round Horizon's core, screens on every wall
    slab(-22, -100, 22, -61, 6.4); solid(0, -101, 46, 2, 16)
    wall(-22, -61, -5.2, -61, 6.4, tall=16, band=GATEC); wall(5.2, -61, 22, -61, 6.4, tall=16, band=GATEC); box(0, 5.5, -61, 10.6, 2.2, .4, 'plaster', PALE, bevel=0); wall(-22, -99.8, 22, -99.8, 6.4, tall=16, band=GATEC)
    wall(-22, -100, -22, -61, 6.4, doors=(-82,), tall=16, band=GATEC); wall(22, -100, 22, -61, 6.4, doors=(-83,), tall=16, band=GATEC)
    lathe(0, -82, [(3.4, 0), (3.4, .35), (2.9, .4), (2.9, .6)], 'metal', IRON); lathe(0, -82, [(1.1, .6), (.9, 4.4), (1.5, 4.8), (1.5, 6.3)], 'paint', STEEL); solid(0, -82, 5.4, 5.4, 6)
    for k in range(9): lathe(0, -82, [(1.5 - k * .05, .9 + k * .4), (1.75 - k * .05, .95 + k * .4), (1.75 - k * .05, 1.08 + k * .4), (1.5 - k * .05, 1.13 + k * .4)], 'metal', 0xb5702a)
    for k in range(8): a = k * math.tau / 8; rod((2.7 * math.cos(a), .5, -82 + 2.7 * math.sin(a)), (1.3 * math.cos(a), 6.3, -82 + 1.3 * math.sin(a)), .07, 'paint', 0x22272a, 8); b = a + math.tau / 8; rod((3.2 * math.cos(a), 1.05, -82 + 3.2 * math.sin(a)), (3.2 * math.cos(b), 1.05, -82 + 3.2 * math.sin(b)), .03, 'paint', YELLOW, 6); rod((3.2 * math.cos(a), .3, -82 + 3.2 * math.sin(a)), (3.2 * math.cos(a), 1.05, -82 + 3.2 * math.sin(a)), .03, 'paint', YELLOW, 6)
    for x, z, t in ((-8, -74, 0), (8, -74, 0), (-11, -80, math.pi / 2), (11, -78, -math.pi / 2), (-8, -92, math.pi), (8, -92, math.pi), (-15, -68, 0), (15, -68, 0)): desk(x, z, t, 3)
    box(0, .5, -94.6, 5.4, 1, .9, 'paint', DARK, bevel=.05); box(0, 1.08, -94.5, 5, .06, .7, 'glass', bevel=0); solid(0, -94.6, 5.4, .9, 1.1); [box(-2.2 + k * .4, 1.13, -94.4, .18, .03, .12, 'paint', (RED, YELLOW, 0x54ff7a, WHITE)[k % 4], bevel=0) for k in range(12)]
    [rack(-21, z, math.pi / 2) for z in (-64, -65, -66, -67, -72, -73, -92, -93, -94, -95)]; [rack(21, z, -math.pi / 2) for z in (-64, -65, -66, -67, -72, -73, -92, -93, -94, -95)]; crates(-15, -88, 3); crates(15, -88, 3, 1.57); crates(-4, -66, 2); crates(4, -70, 2)
    for x, z in ((-14, -68), (14, -68), (0, -70), (-14, -82), (14, -86), (-10, -95), (10, -95), (0, -90)): glow(x, z, 6.4)
    # The archive
    slab(-46, -92, -22, -72, 3.6); wall(-46, -72, -22, -72, 3.6, tall=14, band=GATEC); wall(-46, -91.8, -22, -91.8, 3.6, tall=14, band=GATEC); wall(-45.8, -92, -45.8, -72, 3.6, tall=14, band=GATEC); [shelf(x, z) for z in (-75, -79, -86, -90) for x in (-42, -39.6, -34.6, -32.2)]; [rack(-45, z, math.pi / 2) for z in (-80, -81, -82, -83, -84)]; box(-40.6, .5, -82.4, 1.6, 1, 1, 'paint', STEEL); solid(-40.6, -82.4, 1.6, 1, 1); glow(-28, -82, 3.6); glow(-38, -77, 3.6); glow(-38, -87, 3.6)
    # Out to the terrace
    wall(22, -80, 76, -80, 3.6, tall=14, band=GATEC); wall(22, -86, 76, -86, 3.6, tall=14, band=GATEC); box(49, -.02, -83, 54.4, .12, 6, 'floor', 0x6d716d, bevel=0); box(49, 3.8, -83, 54.4, .4, 6, 'concrete', CONC, bevel=0)
    for i in range(12): x = 26 + i * 4.4; box(x, 3.45, -83, .5, .3, 6, 'concrete', CONC, bevel=0); [box(x, 1.8, -83 + s * 2.75, .5, 3.6, .3, 'concrete', CONC, bevel=0) for s in (-1, 1)]
    for x in (30, 42, 54, 66): glow(x, -83, 3.6)
    for s in (-1, 1): box(76, 3, -83 + s * 5, 5, 6, 4, 'concrete', CONC, bevel=.08); solid(76, -83 + s * 5, 5, 4, 14)
    box(76, 4.9, -83, 5, 2.4, 6.4, 'concrete', CONC, bevel=0); LAMPS[site].append((79.4, floor + 3.4, -83)); box(78.8, 3.6, -83, .4, .14, 1.2, 'lamp')
    lathe(98, -82, [(11, -.6), (11, .1), (10.6, .14), (.02, .14)], 'concrete', 0x77746b, 40); [box(98 + s * 1.6, .16, -82, .5, .02, 5, 'paint', WHITE, bevel=0) for s in (-1, 1)]; box(98, .16, -82, 3, .02, .5, 'paint', WHITE, bevel=0)
    for k in range(12): a = k * math.tau / 12; box(98 + 10.7 * math.cos(a), .2, -82 + 10.7 * math.sin(a), .16, .06, .16, 'lamp')
    for k in range(26):
        a = -1.9 + k * 3.8 / 25; b = -1.9 + (k + 1) * 3.8 / 25; p = lambda a, y: (96 + 21 * math.cos(a), y, -82 + 19 * math.sin(a)); rod(p(a, -.3), p(a, 1.1), .04, 'metal', IRON, 8); [rod(p(a, y), p(b, y), .022, 'metal', IRON, 5) for y in (.55, 1.08)] if k < 25 else None
    cabin(86, -70, 4, 3, 2.7, 0x8d9698, door=0); crates(86, -94, 4); mast(84, -98, 16); sandbags(88, -78, False)
    # The cemetery of the last scene
    floor = 14.
    for r in range(5):
        for k in range(-4, 5):
            x, z = -104 + k * 2.6, 92.4 - r * 3.4
            if r == 0 and k == 0: continue
            headstone(x, z)
    # David's own stone is `grave.glb` (art/farewell.py), placed by story.rs
    for x in (-116, -92): rod((x, -.2, 80), (x, 9, 80), .06, 'paint', WHITE, 10, .035)
    box(-115.1, 8, 80, 1.7, 1.1, .03, 'canvas', 0x4b5a3c); box(-91.1, 8, 80, 1.7, 1.1, .03, 'canvas', 0x2f5673); lamp_post(-94, 100, 4.5, -1.2)
