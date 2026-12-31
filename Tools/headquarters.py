"""Builds the briefing room of the headquarters: Assets/Maps/Headquarters/headquarters.glb. Everything in it is the project's own.

First the pictures on its screens, from an overhead picture of the outpost taken in the game, then the room:
python Tools/headquarters.py <overhead.png> <screens.png>
blender -b --factory-startup --python Tools/headquarters.py -- <screens.png> <output.glb>

Places are the game's: X right, Y up, Z towards the door, with the middle of the floor at 0. The people of the briefing stand
where raid.json says; PEOPLE only darkens the floor under them, because the lamps of a room cast no shadows."""
import math, random, sys

# On the sheet of screens: left, top, width, height, in pixels.
SHEET = (2048, 1024)
PLACES = {'site': (0, 0, 1024, 576), 'map': (1024, 0, 1024, 576), 'pad': (0, 576, 512, 288), 'wave': (512, 576, 512, 288), 'orbit': (1024, 576, 512, 288), 'bars': (1536, 576, 512, 288)}
PEOPLE = [(0, -1.9), (-1.95, -.75), (1.95, -.6), (.25, .95)]

def pictures(overhead, output):
    import numpy as np
    from PIL import Image, ImageDraw, ImageEnhance
    random.seed(7); sheet = Image.new('RGB', SHEET, (3, 6, 8)); photo = Image.open(overhead).convert('RGB')
    a = np.asarray(photo, float) / 255; haze = np.array([.58, .66, .74]); a = np.clip((a - haze * .42) / .58, 0, 1) ** 1.1  # through less haze
    grey = a.mean(2, keepdims=True); a = np.clip((grey * .6 + a * .4) * np.array([.86, 1.0, 1.0]), 0, 1) ** 1.9 * .8
    photo = Image.fromarray((a * 255).astype('uint8')); photo = ImageEnhance.Contrast(photo).enhance(1.25)
    AMBER, PALE, TEAL = (255, 176, 40), (190, 214, 214), (70, 150, 150)
    # How the picture was taken: 78 m up at x 0, z 4, over 1920 x 1080 pixels.
    spot = lambda x, z, crop, size: tuple((p - c0) * s / (c1 - c0) for p, c0, c1, s in zip((960 + x * 18.46, 540 + (z - 4) * 18.46), crop[:2], crop[2:], size))
    def framed(name, crop, marks, grid):
        x, y, w, h = PLACES[name]; view = photo.crop(crop).resize((w, h), Image.LANCZOS); d = ImageDraw.Draw(view, 'RGBA')
        for i in range(1, grid): d.line((w * i / grid, 0, w * i / grid, h), (*PALE, 46)); d.line((0, h * i / grid, w, h * i / grid), (*PALE, 46))
        for (mx, mz), r in marks:
            px, py = spot(mx, mz, crop, (w, h)); d.ellipse((px - r, py - r, px + r, py + r), outline=(*AMBER, 255), width=3)
            for sx, sy in ((1, 0), (-1, 0), (0, 1), (0, -1)): d.line((px + sx * r, py + sy * r, px + sx * r * 1.45, py + sy * r * 1.45), (*AMBER, 255), 3)
        for cx, cy, sx, sy in ((14, 14, 1, 1), (w - 15, 14, -1, 1), (14, h - 15, 1, -1), (w - 15, h - 15, -1, -1)): d.line((cx + 34 * sx, cy, cx, cy, cx, cy + 34 * sy), (*PALE, 230), 3)
        for k in range(0, h, 3): d.line((0, k, w, k), (0, 0, 0, 26))
        sheet.paste(view, (x, y))
    framed('site', (120, 0, 1800, 945), [((9, 21), 20), ((-14, 5), 30), ((13, -5), 46)], 8)
    framed('pad', (1000, 230, 1400, 455), [], 4)
    # The land around as height lines, for the table.
    x0, y0, w, h = PLACES['map']; X, Y = np.meshgrid(np.linspace(0, 16, w * 2), np.linspace(0, 9, h * 2))
    land = sum(math.pow(.56, i) * np.sin(X * f * math.cos(t) + Y * f * math.sin(t) + p) for i, (f, t, p) in enumerate((.55 * 1.55 ** (i / 1.4), random.uniform(0, 6.3), random.uniform(0, 6.3)) for i in range(11)))
    level = land * 5.2; near = np.abs(level - np.round(level)); steep = np.hypot(*np.gradient(level)) + 1e-6; line = np.clip(1.5 - near / steep, 0, 1); bold = np.round(level) % 5 == 0
    base = np.array([.012, .04, .055]) + (land[..., None] * .5 + 1.2) * np.array([.012, .036, .042]); ink = (line * np.where(bold, .75, .3))[..., None]
    board = Image.fromarray((np.clip(base * (1 - ink) + ink * np.array([.36, .72, .70]), 0, 1) * 255).astype('uint8')); d = ImageDraw.Draw(board, 'RGBA'); W, H = w * 2, h * 2
    for i in range(1, 16): d.line((W * i / 16, 0, W * i / 16, H), (*PALE, 34), 2)
    for i in range(1, 9): d.line((0, H * i / 9, W, H * i / 9), (*PALE, 34), 2)
    road = [(W * (.02 + .96 * t), H * (.62 + .2 * math.sin(t * 5.2) - .28 * t)) for t in (i / 60 for i in range(61))]; d.line(road, (*PALE, 210), 7, 'curve'); side = [(W * (.52 + .12 * t), H * (.57 + .5 * t + .06 * math.sin(t * 7))) for t in (i / 30 for i in range(31))]; d.line(side, (*PALE, 160), 4, 'curve')
    px, py = road[31]; d.rectangle((px - 26, py - 26, px + 26, py + 26), outline=(*AMBER, 255), width=6); d.ellipse((px - 130, py - 130, px + 130, py + 130), outline=(*AMBER, 200), width=4)
    for i in range(1, 9): t = i / 9; d.ellipse((px + 420 * t - 6, py + 300 * t - 6, px + 420 * t + 6, py + 300 * t + 6), fill=(*AMBER, 255))
    sheet.paste(board.resize((w, h), Image.LANCZOS), (x0, y0))
    def dark(name):
        x, y, w, h = PLACES[name]; view = Image.new('RGB', (w * 2, h * 2), (4, 13, 16)); return view, ImageDraw.Draw(view, 'RGBA'), w * 2, h * 2
    def put(name, view): x, y, w, h = PLACES[name]; sheet.paste(view.resize((w, h), Image.LANCZOS), (x, y))
    view, d, W, H = dark('wave')
    for row in range(4):
        mid = H * (row + .5) / 4; points = [(i, mid + H * .1 * math.exp(-((i / W - .25 - .17 * row) * 5) ** 2) * math.sin(i * .16 + row) * random.uniform(.5, 1) + random.uniform(-4, 4)) for i in range(0, W, 3)]
        d.line((0, mid, W, mid), (*TEAL, 70), 2); d.line(points, (*(AMBER if row == 2 else (120, 225, 200)), 255), 4)
    put('wave', view); view, d, W, H = dark('orbit')
    for i in range(1, 12): d.line((W * i / 12, 0, W * i / 12, H), (*TEAL, 60), 2)
    for i in range(1, 6): d.line((0, H * i / 6, W, H * i / 6), (*TEAL, 60), 2)
    for k, color in enumerate(((120, 225, 200), AMBER, TEAL)): d.line([(i, H * (.5 + .36 * math.sin(i / W * 6.283 * 1.3 + k * 1.9))) for i in range(0, W, 6)], (*color, 255), 5, 'curve')
    x = W * .62; y = H * (.5 + .36 * math.sin(.62 * 6.283 * 1.3 + 1.9)); d.ellipse((x - 16, y - 16, x + 16, y + 16), fill=(*AMBER, 255)); d.ellipse((x - 60, y - 60, x + 60, y + 60), outline=(*AMBER, 160), width=4)
    put('orbit', view); view, d, W, H = dark('bars')
    for row in range(13):
        y = 30 + row * (H - 50) / 13; left = 40
        while left < W * random.uniform(.6, .95): wide = random.choice((26, 48, 70, 110)); d.rectangle((left, y, left + wide, y + 17), fill=(*(AMBER if row == 4 else (120, 200, 190)), 230 if row == 4 else random.choice((90, 140, 200)))); left += wide + 22
    put('bars', view); sheet.save(output); print('screens', sheet.size)

if 'bpy' not in sys.modules and len(sys.argv) == 3 and not sys.argv[0].endswith('blender'):
    pictures(*sys.argv[1:]); sys.exit()

import bpy, bmesh
from mathutils import Matrix, Vector
screens, output = sys.argv[sys.argv.index('--') + 1:]
HALF_X, HALF_Z, HIGH = 6.5, 5., 3.5
random.seed(3); bpy.ops.wm.read_factory_settings(use_empty=True)
game = lambda x, y, z: Vector((x, -z, y))
# Name: colour, roughness, metal, light. Concrete and floor take the game's own pictures by their names.
LOOKS = {'concrete': None, 'floor': None, 'hq_wall': ((.105, .125, .115), .62, 0, 0), 'hq_steel': ((.085, .095, .10), .42, .55, 0), 'hq_black': ((.018, .02, .022), .5, 0, 0), 'hq_grey': ((.30, .31, .30), .55, 0, 0),
    'hq_fabric': ((.035, .045, .055), .95, 0, 0), 'hq_yellow': ((.55, .33, .03), .6, 0, 0), 'hq_paper': ((.62, .59, .5), .9, 0, 0), 'hq_lamp': ((1, .94, .82), .3, 0, 1), 'hq_green': ((.02, .3, .12), .4, 0, 1), 'hq_amber': ((.6, .28, .02), .4, 0, 1), 'hq_screen': ((0, 0, 0), 1, 0, 1)}
REPEAT = {'concrete': 4, 'floor': 3}
sets = {k: bmesh.new() for k in LOOKS}
for bm in sets.values(): bm.loops.layers.uv.new('UVMap')

def put(kind, piece, middle=None, turn=0., tilt=0.):
    """Adds a piece built around its own middle in Blender's space."""
    if middle is not None: piece.transform(Matrix.Translation(game(*middle)) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'X'))
    bmesh.ops.recalc_face_normals(piece, faces=piece.faces); uv = piece.loops.layers.uv.get('UVMap') or piece.loops.layers.uv.new('UVMap'); s = REPEAT.get(kind, 1)
    if kind != 'hq_screen':
        for f in piece.faces:
            n = f.normal; f.smooth = True
            for l in f.loops: q = l.vert.co; l[uv].uv = ((q.y if abs(n.x) > .7 else q.x) / s, (q.y if abs(n.z) > .7 else q.z) / s)
    mesh = bpy.data.meshes.new('t'); piece.to_mesh(mesh); piece.free(); sets[kind].from_mesh(mesh); bpy.data.meshes.remove(mesh)

def box(kind, x, y, z, w, h, d, turn=0., tilt=0., soft=.012, cells=0.):
    """A box with its middle at x, y, z. Large ones are divided, so that shade in the corners can be stored in them."""
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Diagonal((w, d, h, 1)))
    if cells:
        for axis, size in enumerate((w, d, h)):
            edges = [e for e in b.edges if abs((e.verts[0].co - e.verts[1].co).normalized()[axis]) > .99]; n = int(size / cells)
            if n > 1: bmesh.ops.subdivide_edges(b, edges=edges, cuts=n - 1, use_grid_fill=True)
    elif soft and min(w, h, d) > .02: bmesh.ops.bevel(b, geom=b.edges[:], offset=min(soft, min(w, h, d) * .25), segments=2, profile=.6, affect='EDGES')
    put(kind, b, (x, y, z), turn, tilt)

def rod(kind, a, c, r, sides=12):
    a, c = game(*a), game(*c); b = bmesh.new(); bmesh.ops.create_cone(b, cap_ends=True, segments=sides, radius1=r, radius2=r, depth=(c - a).length)
    b.transform(Matrix.Translation((a + c) / 2) @ (c - a).to_track_quat('Z', 'Y').to_matrix().to_4x4()); put(kind, b)

def screen(name, x, y, z, w, h, turn=0., tilt=0., flat=False):
    """A lit picture facing +Z, or lying on its back."""
    b = bmesh.new(); uv = b.loops.layers.uv.new('UVMap'); left, top, wide, high = PLACES[name]
    corners = [(-w / 2, -h / 2, 0, 1), (w / 2, -h / 2, 1, 1), (w / 2, h / 2, 1, 0), (-w / 2, h / 2, 0, 0)]
    face = b.faces.new([b.verts.new((p, q, 0) if flat else (p, 0, q)) for p, q, _, _ in corners])
    for l, (_, _, u, v) in zip(face.loops, corners): l[uv].uv = ((left + 2 + u * (wide - 4)) / SHEET[0], 1 - (top + 2 + v * (high - 4)) / SHEET[1])
    b.transform(Matrix.Translation(game(x, y, z)) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'X')); mesh = bpy.data.meshes.new('t'); b.to_mesh(mesh); b.free(); sets['hq_screen'].from_mesh(mesh)

def monitor(name, x, y, z, turn, w=.56):
    """On a desk, with its foot at y."""
    h = w * 9 / 16; c, s = math.cos(turn), math.sin(turn); at = lambda px, py, pz: (x + px * c + pz * s, y + py, z - px * s + pz * c)
    box('hq_black', *at(0, .01, -.03), .24, .02, .17, turn); box('hq_black', *at(0, .12, -.05), .05, .22, .03, turn); box('hq_black', *at(0, .2 + h / 2, 0), w + .03, h + .03, .035, turn); screen(name, *at(0, .2 + h / 2, .0185), w, h, turn)

def keyboard(x, y, z, turn):
    box('hq_black', x, y + .012, z, .44, .024, .15, turn, soft=.005); c, s = math.cos(turn), math.sin(turn)
    for row in range(4):
        for k in range(13): px, pz = -.195 + k * .0325, -.05 + row * .034; box('hq_grey', x + px * c + pz * s, y + .028, z - px * s + pz * c, .026, .009, .026, turn, soft=0)

def chair(x, z, turn):
    c, s = math.cos(turn), math.sin(turn); at = lambda px, py, pz: (x + px * c + pz * s, py, z - px * s + pz * c)
    box('hq_fabric', *at(0, .47, 0), .48, .08, .46, turn, soft=.03); box('hq_fabric', *at(0, .84, -.24), .45, .52, .07, turn, -.12, soft=.03); box('hq_black', *at(0, .6, -.27), .07, .3, .03, turn); rod('hq_steel', (x, .1, z), (x, .44, z), .028)
    for i in range(5): t = i * math.tau / 5; end = (x + .28 * math.cos(t), .06, z + .28 * math.sin(t)); rod('hq_black', (x, .1, z), end, .017, 8); rod('hq_black', (end[0], .028, end[2] - .012), (end[0], .028, end[2] + .012), .028, 10)
    for side in (-1, 1): box('hq_black', *at(side * .27, .66, -.02), .05, .03, .28, turn); box('hq_black', *at(side * .27, .56, -.1), .03, .2, .04, turn)

def rack(x, z, turn):
    c, s = math.cos(turn), math.sin(turn); at = lambda px, py, pz: (x + px * c + pz * s, py, z - px * s + pz * c)
    box('hq_steel', *at(0, 1.05, -.06), .66, 2.1, .7, turn)
    for px in (-.31, .31): box('hq_black', *at(px, 1.05, .31), .03, 2.06, .05, turn)
    y = .12
    while y < 1.95:
        h = random.choice((.09, .09, .135, .18)); box(random.choice(('hq_black', 'hq_black', 'hq_grey', 'hq_steel')), *at(0, y + h / 2, .295), .57, h - .012, .03, turn, soft=.004)
        for side in (-.25, .25): box('hq_steel', *at(side, y + h / 2, .32), .016, h * .55, .022, turn, soft=.003)
        for k in range(random.randint(2, 7)): box(random.choice(('hq_green', 'hq_green', 'hq_amber')), *at(-.2 + k * .022, y + h * .62, .312), .008, .008, .006, turn, soft=0)
        for k in range(7): box('hq_black', *at(.02 + k * .028, y + h * .5, .311), .016, h * .5, .004, turn, soft=0)
        y += h

# The shell
box('floor', 0, -.1, 0, HALF_X * 2 + .4, .2, HALF_Z * 2 + .4, cells=.12); box('concrete', 0, HIGH + .1, 0, HALF_X * 2 + .4, .2, HALF_Z * 2 + .4, cells=.3)
for side in (-1, 1):
    box('concrete', side * (HALF_X + .1), HIGH / 2, 0, .2, HIGH, HALF_Z * 2, cells=.22); box('concrete', 0, HIGH / 2, side * (HALF_Z + .1), HALF_X * 2 + .4, HIGH, .2, cells=.22)
    # Painted panels up to the hip with a rail over them
    n = 8
    for i in range(n): z = -HALF_Z + (i + .5) * HALF_Z * 2 / n; box('hq_wall', side * (HALF_X - .02), .6, z, .05, 1.16, HALF_Z * 2 / n - .025)
    box('hq_steel', side * (HALF_X - .035), 1.22, 0, .08, .06, HALF_Z * 2)
    for z in (-3.3, 0, 3.3): box('concrete', side * (HALF_X - .16), HIGH / 2, z, .34, HIGH, .42, soft=.03)
for i in range(10):
    x = -HALF_X + (i + .5) * HALF_X * 2 / 10; box('hq_wall', x, .6, -HALF_Z + .02, HALF_X * .2 - .025, 1.16, .05)
    if abs(x - .9) > 1.3: box('hq_wall', x, .6, HALF_Z - .02, HALF_X * .2 - .025, 1.16, .05)
for z in (-3.3, 0, 3.3): box('concrete', 0, HIGH - .16, z, HALF_X * 2, .34, .36, soft=.03)
# Door: two steel leaves in a frame with a yellow sill
for side in (-1, 1):
    box('hq_steel', .9 + side * .52, 1.12, HALF_Z - .05, 1.0, 2.2, .07); box('hq_steel', .9 + side * 1.1, 1.18, HALF_Z - .06, .14, 2.36, .16); box('hq_black', .9 + side * .52, 1.55, HALF_Z - .09, .3, .42, .02)
    for y in (.35, .85): box('hq_wall', .9 + side * .52, y, HALF_Z - .092, .74, .34, .02)
    rod('hq_grey', (.9 + side * .12, .95, HALF_Z - .13), (.9 + side * .12, 1.25, HALF_Z - .13), .014)
box('hq_steel', .9, 2.33, HALF_Z - .06, 2.34, .16, .16); box('hq_yellow', .9, .006, HALF_Z - .22, 2.1, .012, .1, soft=0); box('hq_amber', .9, 2.5, HALF_Z - .06, .3, .09, .07)
# Overhead: a duct with collars, a cable tray, pipes
box('hq_grey', -3.6, 2.98, 0, .55, .36, HALF_Z * 2 - .1)
for i in range(8): box('hq_steel', -3.6, 2.98, -4.6 + i * 1.31, .6, .41, .04)
for i in range(4): box('hq_black', -3.6, 2.795, -3.9 + i * 2.6, .36, .02, .5)
for side in (-.14, .14): box('hq_steel', 3.7 + side, 3.02, 0, .02, .08, HALF_Z * 2 - .1)
for i in range(33): box('hq_steel', 3.7, 2.99, -4.8 + i * .3, .28, .015, .03, soft=0)
for k, r in enumerate((.018, .024, .014, .02, .016)): rod('hq_black', (3.6 + k * .05, 3.02, -4.95), (3.6 + k * .05, 3.02, 4.95), r, 8)
for x, r in ((5.6, .05), (5.75, .035), (-5.6, .06)): rod('hq_steel', (x, 3.1, -4.95), (x, 3.1, 4.95), r)
# Lamps: long ones under the ceiling, and a wide hood low over the table
LAMPS = [(-4.6, -2.4), (4.6, -2.4), (-4.6, 2.5), (4.6, 2.5), (.7, 3.1)]
for x, z in LAMPS:
    box('hq_steel', x, 2.86, z, 1.5, .07, .2); box('hq_lamp', x, 2.815, z, 1.4, .03, .13)
    for side in (-.6, .6): rod('hq_black', (x + side, 2.88, z), (x + side, HIGH, z), .008, 6)
box('hq_steel', 0, 2.52, -.6, 2.1, .08, .42); box('hq_lamp', 0, 2.472, -.6, 1.98, .025, .3)
for side in (-.9, .9): rod('hq_black', (side, 2.55, -.6), (side, HIGH, -.6), .009, 6)
# The wall of screens and the console under it
box('hq_steel', 0, 2.0, -HALF_Z + .07, 7.5, 2.3, .06); box('hq_black', 0, 2.03, -HALF_Z + .13, 3.72, 2.14, .08); screen('site', 0, 2.03, -HALF_Z + .1715, 3.56, 2.0)
for side, names in ((-1, ('wave', 'bars')), (1, ('orbit', 'pad'))):
    for name, y in zip(names, (2.56, 1.5)): box('hq_black', side * 2.8, y, -HALF_Z + .13, 1.66, .97, .08); screen(name, side * 2.8, y, -HALF_Z + .1715, 1.56, .8775)
box('hq_steel', 0, .7, -4.42, 7.4, .05, .72); box('hq_wall', 0, .36, -4.52, 7.2, .66, .4)
for x in (-3.68, -1.25, 1.25, 3.68): box('hq_steel', x, .36, -4.42, .05, .7, .7)
box('hq_steel', 0, .82, -4.62, 7.3, .2, .26, tilt=.35)
for i in range(46): box(random.choice(('hq_black', 'hq_grey', 'hq_black')), -3.45 + i * .153, .842, -4.49, .05, .035, .02, tilt=.35, soft=0); 
for i in range(30): box(random.choice(('hq_green', 'hq_amber', 'hq_green')), -3.4 + i * .235, .9, -4.512, .014, .014, .01, tilt=.35, soft=0)
for x in (-2.5, 0, 2.5): keyboard(x, .725, -4.2, 0)
for x, t in ((-2.45, math.pi + .3), (2.6, math.pi - .4)): chair(x, -3.45, t)
# The table with the lit map
box('hq_steel', 0, .87, -.6, 2.72, .08, 1.62, soft=.02); box('hq_wall', 0, .45, -.6, 2.2, .78, 1.1); box('hq_black', 0, .05, -.6, 2.3, .1, 1.2)
for x in (-1.2, 1.2):
    for z in (-1.26, .06): box('hq_steel', x, .45, z, .1, .84, .1)
screen('map', 0, .9115, -.6, 2.42, 1.36, flat=True)
for z in (-1.33, .13): box('hq_steel', 0, .92, z, 2.72, .03, .1)
for x in (-1.285, 1.285): box('hq_steel', x, .92, -.6, .14, .03, 1.4)
box('hq_paper', -.8, .925, -.02, .3, .012, .21, .3, soft=0); box('hq_paper', -.72, .932, -.08, .3, .012, .21, -.12, soft=0); box('hq_black', .85, .935, -1.15, .2, .03, .28, .4); rod('hq_yellow', (.5, .925, -.02), (.62, .925, -.09), .004, 6)
rod('hq_grey', (-1.05, .91, -1.2), (-1.05, 1.0, -1.2), .038); 
# Left: machines. Right: two desks with screens, a radio, lockers
for i, z in enumerate((-2.55, -1.85, -1.15, 1.0, 1.7, 2.4)): rack(-5.86, z, math.pi / 2)
for z, names in ((-1.75, ('orbit', 'bars')), (1.35, ('wave', 'map'))):
    box('hq_steel', 5.75, .73, z, .8, .045, 1.9); box('hq_wall', 5.75, .36, z - .72, .7, .68, .4); box('hq_steel', 5.75, .36, z + .9, .74, .7, .04); box('hq_black', 6.1, .4, z + .1, .02, .5, 1.3)
    for k, name in enumerate(names): monitor(name, 5.95, .753, z - .32 + k * .64, -math.pi / 2 + (.18 if k == 0 else -.18), .58)
    keyboard(5.55, .753, z - .1, -math.pi / 2); box('hq_black', 5.58, .765, z + .28, .1, .028, .06); box('hq_paper', 5.62, .757, z + .66, .21, .006, .3, .2, soft=0); chair(4.85, z + .05, math.pi / 2 + .25 * (1 if z > 0 else -1))
box('hq_wall', 5.9, .94, -2.88, .42, .38, .3, -math.pi / 2); 
for k in range(3): rod('hq_grey', (5.72, 1.02, -2.78 - k * .09), (5.7, 1.02, -2.78 - k * .09), .025)
for i in range(4): z = 3.0 + i * .46; box('hq_grey', 6.2, .95, z, .46, 1.88, .44); box('hq_black', 5.965, 1.05, z + .14, .015, .14, .025); [box('hq_black', 5.966, 1.6 + k * .045, z, .008, .015, .24, soft=0) for k in range(4)]
box('hq_yellow', -5.9, .62, 3.75, .5, 1.24, .55); box('hq_black', -5.64, .8, 3.75, .02, .5, .42)
# A cable from the table to the machines, held down by plates
rod('hq_black', (-1.1, .02, -.7), (-5.5, .02, -.2), .02, 8); rod('hq_black', (-1.1, .02, -.62), (-5.5, .02, -.12), .014, 8)
for t in (.3, .65): box('hq_yellow', -1.1 - 4.4 * t, .025, -.66 + .5 * t, .1, .05, .26, soft=.01)

picture = bpy.data.images.load(screens); objects = []
for name, bm in sets.items():
    look = LOOKS[name]; m = bpy.data.materials.new(name); m.use_nodes = True; shader = m.node_tree.nodes['Principled BSDF']
    if look:
        color, rough, metal, light = look; shader.inputs['Base Color'].default_value = (*color, 1); shader.inputs['Roughness'].default_value = rough; shader.inputs['Metallic'].default_value = metal
        if light: shader.inputs['Emission Color'].default_value = (*color, 1); shader.inputs['Emission Strength'].default_value = 1
        if name == 'hq_screen': node = m.node_tree.nodes.new('ShaderNodeTexImage'); node.image = picture; m.node_tree.links.new(node.outputs['Color'], shader.inputs['Emission Color'])
    mesh = bpy.data.meshes.new(name); bm.to_mesh(mesh); bm.free(); mesh.materials.append(m); o = bpy.data.objects.new(name, mesh); bpy.context.scene.collection.objects.link(o); objects.append(o)
    color = mesh.color_attributes.new('Color', 'FLOAT_COLOR', 'CORNER'); mesh.color_attributes.active_color = color; mesh.color_attributes.render_color_index = 0
    if name not in ('hq_screen', 'hq_lamp', 'hq_green', 'hq_amber'): o.modifiers.new('flat faces, soft edges', 'WEIGHTED_NORMAL').keep_sharp = True
# Shade in corners and under things, stored in the corners of the triangles
scene = bpy.context.scene; scene.render.engine = 'CYCLES'; scene.cycles.device = 'CPU'; scene.cycles.samples = 48; scene.world = bpy.data.worlds.new('w'); scene.world.light_settings.distance = 1.1
people = []
for x, z in PEOPLE: bpy.ops.mesh.primitive_cylinder_add(radius=.17, depth=1.2, location=game(x, .62, z)); people.append(bpy.context.object)
for o in objects:
    lit = o.name in ('hq_screen', 'hq_lamp', 'hq_green', 'hq_amber')
    if lit: o.data.color_attributes['Color'].data.foreach_set('color', [1.] * (len(o.data.loops) * 4)); continue
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o; bpy.ops.object.bake(type='AO', target='VERTEX_COLORS')
    for c in o.data.color_attributes['Color'].data: v = .22 + .78 * c.color[0]; c.color = (v, v, v, 1)
for p in people: bpy.data.objects.remove(p)
bpy.ops.export_scene.gltf(filepath=output, export_format='GLB', export_yup=True, export_apply=True, export_vertex_color='ACTIVE', export_all_vertex_colors=False, export_tangents=False, export_image_format='AUTO', export_cameras=False, export_lights=False, export_animations=False)
for o in objects: o.data.calc_loop_triangles(); print('ROOM', o.name, len(o.data.loop_triangles))
