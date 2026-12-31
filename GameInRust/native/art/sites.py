"""Builds what stands in each mission's own country and the collision list of each. Reads source/outpost.json and source/sites.json.
Writes one model and one text file for every place: camp (round the outpost), salt, quarry, pump, north, ice and vale. Heights in the text files are above the ground there.
Run: blender --background --factory-startup --python native/art/sites.py, then textures.py.
With names after `--` only those places are written."""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Matrix, Vector, noise
HERE = os.path.dirname(os.path.abspath(__file__)); LEVEL = os.path.join(HERE, '..', 'assets', 'level')
base, old = (json.load(open(os.path.join(HERE, 'source', n + '.json'))) for n in ('outpost', 'sites'))
bpy.ops.wm.read_factory_settings(use_empty=True); random.seed(12)
UP = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # game space (Y up) to Blender (Z up)
SCALE = {'metal': 3, 'wood': 2, 'concrete': 4, 'glass': 4, 'lamp': 4, 'paint': 4, 'canvas': 2, 'rock': 2.6, 'floor': 3, 'worn': 4, 'plaster': 3, 'ruin': 3.6}
GAIN = {'metal': 3, 'wood': 2, 'concrete': 1.45, 'rock': 1.6, 'floor': 1.35, 'worn': 2, 'plaster': 2, 'ruin': 2}
IRON, RUST, TEAL, SAND, OLIVE, TYRE, CLOTH, STONE = 0x35414a, 0x844e39, 0x47616a, 0xb79c72, 0x4b5a3c, 0x17181a, 0x7d7352, 0xb39a7c
sets, site, floor = {}, 'outpost', 0.
PLACES, solids = ('camp', 'salt', 'quarry', 'pump', 'north', 'ice', 'vale', 'city', 'jail', 'port', 'hq', 'peak'), {}
LAMPS, GLOWS, FLIPPED = {}, {}, []
ONLY = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else PLACES
def block(b): solids.setdefault('camp' if site == 'outpost' else site, []).append(b)

def linear(c): return [((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 255 / 12.92 for v in (c >> 16, c >> 8 & 255, c & 255)]
def put(piece, kind, c, smooth=True, sheet=False):
    """Adds a finished piece (Blender space) to the current site's mesh for that material."""
    if not sheet: bmesh.ops.recalc_face_normals(piece, faces=piece.faces)
    else: piece.normal_update()
    # Blender's guess at the outside is sometimes wrong, and a piece inside out looks hollow in the game.
    if all(e.is_manifold for e in piece.edges) and piece.calc_volume(signed=True) < 0: bmesh.ops.reverse_faces(piece, faces=piece.faces); FLIPPED.append(site)
    uv, tint = piece.loops.layers.uv.new('UVMap'), piece.loops.layers.float_color.new('Color')
    # A function instead of a colour paints every corner by itself.
    tone = c if callable(c) else None; rgb = [1, 1, 1] if tone or kind in ('glass', 'lamp') else [min(1, v * GAIN.get(kind, 1)) for v in linear(c)]; s = SCALE[kind]
    for f in piece.faces:
        n = f.normal; f.smooth = smooth
        for l in f.loops:
            q = l.vert.co; l[uv].uv = ((q.y if abs(n.x) > .7 else q.x) / s, (q.y if abs(n.z) > .7 else q.z) / s)
            ao = .6 + .4 * min(1, max(0, q.z - floor) / 1.2); l[tint] = [v * ao for v in (tone(q) if tone else rgb)] + [1]
    t = bpy.data.meshes.new('t'); piece.to_mesh(t); piece.free(); sets.setdefault((site, kind), bmesh.new()).from_mesh(t); bpy.data.meshes.remove(t)
def place(x, y, z, turn=0, tilt=0): return UP @ Matrix.Translation((x, y, z)) @ Matrix.Rotation(turn, 4, 'Y') @ Matrix.Rotation(tilt, 4, 'X')
def box(x, y, z, w, h, d, kind='metal', c=IRON, turn=0, tilt=0, at=None, bevel=.02):
    """A box centred on x, z whose middle is y above the site's floor."""
    m = (at or place(0, floor, 0)) @ Matrix.Translation((x, y, z)) @ Matrix.Rotation(turn, 4, 'Y') @ Matrix.Rotation(tilt, 4, 'X') @ Matrix.Diagonal((w, h, d, 1))
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(m)
    if min(w, h, d) > .06 and bevel: bmesh.ops.bevel(b, geom=b.edges[:], offset=min(bevel, min(w, h, d) * .22), segments=2, profile=.6, affect='EDGES')
    put(b, kind, c)
def rod(a, b, r, kind='metal', c=IRON, sides=8, r2=None, at=None):
    """A round bar between two points given above the site's floor."""
    m = at or place(0, floor, 0); a, b = m @ Vector(a), m @ Vector(b); d = b - a
    p = bmesh.new(); bmesh.ops.create_cone(p, cap_ends=True, segments=sides, radius1=r, radius2=r if r2 is None else r2, depth=d.length)
    p.transform(Matrix.Translation((a + b) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()); put(p, kind, c)
def solid(x, z, w, d, h, y=None): y = floor if y is None else y; block([x - w / 2, y - 1.5, z - d / 2, x + w / 2, y + h, z + d / 2])
def lathe(x, z, profile, kind, c, sides=36):
    b = bmesh.new(); rows = [[b.verts.new(UP @ Vector((x + r * math.cos(k * math.tau / sides), floor + y, z + r * math.sin(k * math.tau / sides)))) for k in range(sides)] for r, y in profile]
    for p, q in zip(rows, rows[1:]):
        for k in range(sides): b.faces.new((p[k], p[(k + 1) % sides], q[(k + 1) % sides], q[k]))
    put(b, kind, c)

def wheel(m, x, z, r=.52, w=.34):
    s = 1 if x > 0 else -1
    rod((x - s * w / 2, r, z), (x + s * w / 2, r, z), r, 'paint', TYRE, 22, at=m); rod((x + s * w * .3, r, z), (x + s * (w / 2 + .012), r, z), r * .56, 'paint', OLIVE, 16, at=m)
    rod((x + s * w * .4, r, z), (x + s * (w / 2 + .09), r, z), .1, 'paint', 0x2b3026, 8, at=m)
def truck(x, z, turn, tanker=False):
    """A three-axle army truck, 7.4 m long, facing +Z before it is turned."""
    m = place(x, floor, z, turn); b = lambda *a, kind='paint', c=OLIVE, **k: box(*a, kind=kind, c=c, at=m, **k); dark = 0x24282a
    for s in (-1, 1):
        b(s * .42, .82, -.2, .14, .22, 7, c=dark)
        for zz in (2.45, -1.45, -2.7): wheel(m, s * 1.02, zz)
        b(s * 1.02, 1.2, 2.45, .46, .08, 1.34); b(s * 1.02, 1.17, -2.08, .46, .06, 2.6, c=dark)
        b(s * .98, .72, .75, .4, .5, .95, c=0x3f4c33); b(s * .82, 1.18, 3.47, .26, .26, .12, c=dark); b(s * .82, 1.18, 3.54, .19, .19, .02, kind='lamp')
        b(s * 1.3, 2.25, 1.62, .1, .34, .24, c=dark); rod((s * 1.05, 2.1, 1.6), (s * 1.3, 2.25, 1.62), .015, 'paint', dark, 6, at=m)
        b(s * 1.045, 2.05, 1.1, .03, .55, .8, kind='glass'); b(s * 1.055, 1.45, 1.1, .02, .05, .16, c=dark)
    b(0, 1.32, 2.72, 1.5, .78, 1.5, bevel=.1); b(0, 1.25, 3.5, 1.2, .6, .06, c=dark)
    for i in range(7): b(-.48 + i * .16, 1.25, 3.54, .05, .56, .04)
    b(0, .72, 3.62, 2.3, .26, .18, c=0x3f4c33); b(0, 1.6, 1.05, 2.06, 1.25, 1.5, bevel=.07); b(0, 2.32, 1.02, 1.96, .3, 1.42, bevel=.1)
    b(0, 2.05, 1.815, 1.7, .52, .03, kind='glass'); b(0, 2.05, 1.83, .06, .56, .03)
    if tanker:
        rod((0, 1.98, .1), (0, 1.98, -3.65), .98, 'paint', 0x8b8f86, 28, at=m)
        for zz in (.05, -.9, -1.8, -2.7, -3.62): rod((0, 1.98, zz + .03), (0, 1.98, zz - .03), 1.0, 'paint', 0x666a63, 28, at=m)
        b(0, 3, -1.8, .5, .1, 2.8, c=dark); rod((0, 2.9, -1.2), (0, 3.14, -1.2), .3, 'paint', dark, 14, at=m); rod((.5, 1.1, -3.7), (.5, 1.1, -3.95), .1, 'metal', RUST, 10, at=m)
    else:
        b(0, 1.22, -1.75, 2.36, .12, 4, kind='wood', c=0x926338)
        for s in (-1, 1):
            b(s * 1.17, 1.6, -1.75, .06, .64, 4)
            for i in range(5): b(s * 1.215, 1.6, -3.55 + i * .9, .05, .7, .08, c=0x3f4c33)
        b(0, 1.6, -3.74, 2.3, .64, .06)
        # The canvas cover sags a little between its hoops.
        rows = []; mesh = bmesh.new()
        for i in range(17):
            zz = .22 - i * 3.94 / 16; sag = .05 * abs(math.sin(i / 16 * math.pi * 4))
            rows.append([mesh.verts.new(m @ Vector((1.2 * px, 1.86 + (1.28 - sag) * py, zz))) for px, py in [(1, 0), (1, .45), (.97, .74), (.8, .93), (.45, .99), (0, 1), (-.45, .99), (-.8, .93), (-.97, .74), (-1, .45), (-1, 0)]])
        for r, q in zip(rows, rows[1:]):
            for k in range(10): mesh.faces.new((r[k], r[k + 1], q[k + 1], q[k]))
        mesh.faces.new(rows[0]); mesh.faces.new(rows[-1]); put(mesh, 'canvas', CLOTH)
    w, d = (2.6, 7.5) if abs(math.cos(turn)) > .7 else (7.5, 2.6); solid(x, z, w, d, 3.1)
def fence(x, z, length, along_x=True, h=2.1):
    n = max(1, round(length / 2.4)); p = lambda t, y: (x + t, y, z) if along_x else (x, y, z + t)
    for i in range(n + 1):
        t = -length / 2 + length * i / n; rod(p(t, -.3), p(t, h), .035);
        if i < n:
            u = t + length / n
            for k in range(11): rod(p(t + (u - t) * k / 11, .08), p(t + (u - t) * min(1, k / 11 + h / (u - t) * .5), h - .05), .006, sides=3); rod(p(t + (u - t) * (k + 1) / 11, .08), p(t + (u - t) * max(0, (k + 1) / 11 - h / (u - t) * .5), h - .05), .006, sides=3)
    for y in (.08, h): rod(p(-length / 2, y), p(length / 2, y), .022, sides=6)
    for y in (h + .12, h + .24): rod(p(-length / 2, y), p(length / 2, y), .008, sides=4)
    solid(x, z, length if along_x else .12, .12 if along_x else length, h)
def cabin(x, z, w, d, h, c, door=0, kind='metal'):
    """A portable site cabin. `door` 0 faces +Z, 1 faces -X, 2 faces -Z, 3 faces +X."""
    box(x, h / 2 + .12, z, w - .1, h - .24, d - .1, kind, c); box(x, .1, z, w - .3, .2, d - .3, 'concrete', 0x77746b)
    for s in (-1, 1):
        for t in (-1, 1): box(x + s * (w / 2 - .05), h / 2 + .1, z + t * (d / 2 - .05), .12, h - .1, .12, 'paint', 0x2c3436)
    box(x, h + .03, z, w + .16, .12, d + .16, 'paint', 0x2c3436); box(x, h + .1, z, w - .2, .06, d - .2, 'metal', 0x5d6a6d)
    for i in range(int(w / .3)):
        for s in (-1, 1): box(x - w / 2 + .3 + i * .3, h / 2 + .1, z + s * (d / 2 - .045), .06, h - .4, .04, kind, c, bevel=0)
    a = (0, -math.pi / 2, math.pi, math.pi / 2)[door]; m = place(x, floor, z, a); far = (d if door % 2 == 0 else w) / 2; half = (w if door % 2 == 0 else d) / 2
    box(-half * .45, 1.08, far - .02, .95, 2.0, .08, 'paint', 0x3a4a50, at=m); box(-half * .45 + .34, 1.05, far + .04, .05, .16, .05, 'paint', 0xb9b6aa, at=m); box(-half * .45, .12, far + .3, 1.2, .16, .6, 'concrete', 0x8a877c, at=m)
    box(half * .42, 1.5, far - .02, 1.15, .8, .07, 'paint', 0x2c3436, at=m); box(half * .42, 1.5, far + .02, 1.02, .67, .03, 'glass', at=m)
    box(-half * .45, h - .06, far + .1, .3, .1, .16, 'lamp', at=m)
    solid(x, z, w, d, h)
def tent(x, z, w, d, h):
    m = place(x, floor, z); b = bmesh.new(); rows = []
    for i in range(13):
        zz = -d / 2 + d * i / 12; sag = .07 * abs(math.sin(i / 12 * math.pi * 3))
        rows.append([b.verts.new(m @ Vector((px * w / 2, py * h - (sag if .5 < py else 0), zz))) for px, py in ((1.02, 0), (.98, .5), (.5, .8), (0, 1.02), (-.5, .8), (-.98, .5), (-1.02, 0))])
    for r, q in zip(rows, rows[1:]):
        for k in range(6): b.faces.new((r[k], r[k + 1], q[k + 1], q[k]))
    b.faces.new(rows[0]); put(b, 'canvas', CLOTH); box(0, .95, d / 2 - .12, w * .92, 1.9, .03, 'canvas', 0x5b533b, at=m)
    for s in (-1, 1):
        for t in (-1, 0, 1): rod((s * w * .5, h * .5, t * d * .45), (s * w * .68, 0, t * d * .5), .008, 'paint', 0xc9c2ab, 4, at=m)
    solid(x, z, w, d, h)
def stone(x, z, w, d, h, y=0, wild=.07):
    """One rough-cut quarry block."""
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); bmesh.ops.bevel(b, geom=b.edges[:], offset=.05, segments=1, affect='EDGES')
    bmesh.ops.subdivide_edges(b, edges=[e for e in b.edges if e.calc_length() > .5], cuts=2, use_grid_fill=True)
    b.transform(Matrix.Diagonal((w, d, h, 1)))
    for v in b.verts: v.co += Vector([random.uniform(-wild, wild) for _ in range(3)])
    b.transform(Matrix.Translation((x, -z, floor + y + h / 2)) @ Matrix.Rotation(random.uniform(-.04, .04), 4, 'Z')); g = random.uniform(.8, 1.15)
    put(b, 'rock', sum(int(min(255, (STONE >> k & 255) * g)) << k for k in (0, 8, 16)), smooth=False)
def bench(x, z, w, d, h, out):
    """A cut terrace: a wall of blocks with a second, higher step set back on its outer side."""
    along = w > d; length = max(w, d); t = -length / 2
    while t < length / 2 - .3:
        n = min(random.uniform(1.1, 2.1), length / 2 - t)
        for r in range(round(h)): stone(x + (t + n / 2 if along else 0), z + (0 if along else t + n / 2), n if along else .9, .9 if along else n, h / round(h), r * h / round(h))
        k = random.uniform(1.1, 1.8); stone(x + (t + n / 2 if along else out * .95), z + (out * .95 if along else t + n / 2), n if along else 1.1, 1.1 if along else n, h + k)
        t += n
    solid(x + (0 if along else out * .5), z + (out * .5 if along else 0), w if along else d and 2, 2 if along else d, h + 1)
def lamp_post(x, z, h, turn=0):
    m = place(x, floor, z, turn); rod((0, -.2, 0), (0, h, 0), .11, 'metal', IRON, 12, .07, at=m); box(0, .15, 0, .5, .3, .5, 'concrete', 0x8a877c, at=m)
    rod((0, h - .1, 0), (0, h + .25, 1.1), .05, 'metal', IRON, at=m); box(0, h + .22, 1.35, .34, .14, .7, 'paint', 0x2c3436, at=m); box(0, h + .14, 1.35, .26, .03, .58, 'lamp', at=m)
    solid(x, z, .3, .3, h); LAMPS.setdefault(site, []).append((x + 1.35 * math.sin(turn), floor + h, z + 1.35 * math.cos(turn)))
def flange(x, y, z, r, axis): d = .05; a, b = ((x - d, y, z), (x + d, y, z)) if axis == 'x' else ((x, y - d, z), (x, y + d, z)); rod(a, b, r, 'metal', RUST, 14)
def valve(x, y, z):
    rod((x, y, z), (x, y + .5, z), .05, 'metal', IRON)
    for k in range(12): a, b = k * math.tau / 12, (k + 1) * math.tau / 12; rod((x + .26 * math.cos(a), y + .5, z + .26 * math.sin(a)), (x + .26 * math.cos(b), y + .5, z + .26 * math.sin(b)), .022, 'paint', 0xa33224, 6)
    for k in range(3): a = k * math.pi / 3; rod((x - .26 * math.cos(a), y + .5, z - .26 * math.sin(a)), (x + .26 * math.cos(a), y + .5, z + .26 * math.sin(a)), .014, 'paint', 0xa33224, 5)
def cabinet(x, z, w, d, h, c=0x66706a, turn=0):
    """A steel switch cabinet on a plinth: two doors facing +Z, louvres, handles, gauges and a small roof."""
    m = place(x, floor, z, turn); box(0, .06, 0, w + .2, .24, d + .2, 'concrete', 0x8a877c, at=m); box(0, .16 + (h - .16) / 2, 0, w - .06, h - .16, d - .1, 'paint', c, at=m); box(0, h + .03, .03, w + .1, .06, d + .1, 'paint', c, at=m)
    for s in (-1, 1):
        u = s * w / 4; box(u, .18 + (h - .22) / 2, d / 2 - .035, w / 2 - .05, h - .28, .04, 'paint', c, at=m); box(s * .09, h * .55, d / 2 + .005, .035, .22, .05, 'paint', 0x22272a, at=m)
        for k in range(5): box(u, .34 + k * .055, d / 2 - .008, w / 2 - .3, .022, .03, 'paint', 0x22272a, at=m, bevel=0)
        for y in (.4, h - .25): rod((s * (w / 2 - .04), y - .06, d / 2 - .02), (s * (w / 2 - .04), y + .06, d / 2 - .02), .022, 'paint', 0x22272a, 8, at=m)
        for k in range(6): box(s * (w / 2 - .02), h - .5 + k * .055, 0, .03, .022, d * .5, 'paint', 0x22272a, at=m, bevel=0)
        rod((u, h - .33, d / 2 - .02), (u, h - .33, d / 2 + .02), .075, 'paint', 0x22272a, 18, at=m); rod((u, h - .33, d / 2 + .018), (u, h - .33, d / 2 + .024), .06, 'paint', 0xd8d3c6, 18, at=m)
    b = bmesh.new(); b.faces.new([b.verts.new(m @ Vector((-w / 4 + .13 * math.sin(a), h * .62 + .13 * math.cos(a), d / 2 - .008))) for a in (0, 2.094, 4.189)]); bmesh.ops.solidify(b, geom=b.faces[:], thickness=.006); put(b, 'paint', 0xd0a021)
    for k in range(3): u = -.2 + k * .2; rod((u, h, -d / 2 + .12), (u, h + .1, -d / 2 - .02), .03, 'metal', IRON, 8, at=m); rod((u, h + .1, -d / 2 - .02), (u, 0, -d / 2 - .02), .03, 'metal', IRON, 8, at=m)
def tank(x, z, r, h):
    lathe(x, z, [(r + .25, -.2), (r + .25, .12), (r, .12), (r, h), (r * .7, h + r * .13), (r * .3, h + r * .19), (.02, h + r * .2)], 'metal', TEAL)
    for y in [h * k / 4 for k in range(1, 4)] + [h - .06]: lathe(x, z, [(r, y - .06), (r + .06, y - .05), (r + .06, y + .05), (r, y + .06)], 'metal', IRON)
    a = random.uniform(0, 6); lx, lz = math.cos(a), math.sin(a)
    for s in (-.22, .22): rod((x + lx * (r + .18) - lz * s, 0, z + lz * (r + .18) + lx * s), (x + lx * (r + .18) - lz * s, h + 1, z + lz * (r + .18) + lx * s), .025)
    for i in range(int(h / .32)): y = .3 + i * .32; rod((x + lx * (r + .18) + lz * .22, y, z + lz * (r + .18) - lx * .22), (x + lx * (r + .18) - lz * .22, y, z + lz * (r + .18) + lx * .22), .014, sides=5)
    n = int(r * 5)
    for k in range(n):
        a, b = k * math.tau / n, (k + 1) * math.tau / n; p = lambda a, y: (x + (r - .12) * math.cos(a), y, z + (r - .12) * math.sin(a))
        rod(p(a, h), p(a, h + 1), .022, sides=6)
        for y in (h + .5, h + 1): rod(p(a, y), p(b, y), .018, sides=5)
    solid(x, z, r * 2, r * 2, h)

# Everything belonging to the outpost and the two Northgate towers, straight from the old layout.
circles = {'salt': (72, -62, 32), 'quarry': (-84, 12, 26), 'pump': (84, 34, 32), 'north': (-4, -110, 36)}
inside = lambda x, z: next((n for n, (a, b, r) in circles.items() if math.hypot(x - a, z - b) < r), None)
METAL, WOOD = {IRON, 0x19212b, TEAL, RUST}, {0x926338, 0xcba477}
for part in old['parts']:
    e = part['m']; x, z = e[12], e[14]; where = inside(x, z); tower = min(math.hypot(x - a, z + 103) for a in (-10, 11)) < 2.9; zip_line = part['t'] != 'BoxGeometry' and where == 'north' and part['p']['radiusBottom'] < .1
    if where and not tower and not zip_line: continue
    site, floor = ('north', 3.5) if where else ('outpost', 2.) if max(abs(x), abs(z)) < 56 else ('camp', e[13] - 1); c = part['c']; kind = 'metal' if c in METAL else 'wood' if c in WOOD else 'canvas' if c == SAND and z > 56 else 'concrete'
    world = UP @ Matrix([[e[r + 4 * k] for k in range(4)] for r in range(4)]); b = bmesh.new()
    if part['t'] == 'BoxGeometry':
        size = [abs(v) for v in world.to_scale()]
        bmesh.ops.create_cube(b, size=1); b.transform(world)
        if min(size) > .05: bmesh.ops.bevel(b, geom=b.edges[:], offset=min(.12 if kind == 'canvas' else .022, min(size) * (.35 if kind == 'canvas' else .22)), segments=2, profile=.6, affect='EDGES')
    else: p = part['p']; bmesh.ops.create_cone(b, cap_ends=True, segments=10, radius1=p['radiusBottom'], radius2=p['radiusTop'], depth=p['height']); b.transform(world @ UP.inverted())
    put(b, kind, c)
site = 'north'
for a in (-10, 11): solid(a, -103, 3, 3, .01, 3.5)

# Salt Flats Relay
site, floor = 'salt', 2.
legs = [(72, -59), (78, -59), (75, -54)]; mid = (75, -57.33)
at = lambda i, y: tuple(p + (q - p) * min(1, y / 27) for p, q in zip(legs[i % 3], mid))
for i in range(3):
    x, z = legs[i]; box(x, .1, z, .9, .5, .9, 'concrete', 0x8a877c); (x2, z2) = at(i, 19); rod((x, 0, z), (x2, 19, z2), .11, 'paint', 0xb5432f, 10); solid(x, z, .5, .5, 17)
    for k in range(9):
        y, u = k * 2.1, k * 2.1 + 2.1; (a, b), (c, d) = at(i, y), at(i + 1, u); (e, f), (g, h) = at(i + 1, y), at(i, u); tone = 0xd8d3c6 if k % 2 else 0xb5432f
        rod((a, y, b), (c, u, d), .035, 'paint', tone, 6); rod((e, y, f), (g, u, h), .035, 'paint', tone, 6); rod((g, u, h), (c, u, d), .045, 'paint', tone, 6)
    gx, gz = mid[0] + (x - mid[0]) * 4.2, mid[1] + (z - mid[1]) * 4.2; rod((*at(i, 17)[:1], 17, at(i, 17)[1]), (gx, 0, gz), .012, sides=4); box(gx, .1, gz, .5, .4, .5, 'concrete', 0x8a877c)
rod((mid[0], 18.6, mid[1]), (mid[0], 24, mid[1]), .06, 'paint', 0xd8d3c6, r2=.02)
for y in (19.6, 20.6, 21.6): rod((mid[0] - .8, y, mid[1]), (mid[0] + .8, y, mid[1]), .02, 'paint', 0xd8d3c6, 6)
def dish(x, y, z, r, yaw, tilt):
    m = place(x, floor + y, z, yaw, tilt); b = bmesh.new(); rows = [[b.verts.new(m @ Vector((r * t * math.cos(k * math.tau / 32), r * t * math.sin(k * math.tau / 32), -r * .32 * (1 - t * t)))) for k in range(32)] for t in (.04, .3, .55, .8, 1)]
    for p, q in zip(rows, rows[1:]):
        for k in range(32): b.faces.new((p[k], p[(k + 1) % 32], q[(k + 1) % 32], q[k]))
    bmesh.ops.solidify(b, geom=b.faces[:], thickness=.04); put(b, 'paint', 0xcfd0c8)
    for k in range(3): a = k * math.tau / 3; rod((r * .8 * math.cos(a), r * .8 * math.sin(a), -r * .1), (0, 0, r * .62), .018, 'paint', 0x6d7270, 6, at=m)
    rod((0, 0, r * .55), (0, 0, r * .75), .09, 'paint', 0x3a4043, 12, at=m); rod((0, 0, -r * .3), (0, 0, -r * .62), .1, 'metal', IRON, at=m)
dish(75, 13, -60.3, 1.7, math.pi, -.12); dish(73, 9.3, -56.2, .75, -1.1, 0); dish(77.1, 9.8, -56.4, .75, 1.2, 0); dish(76.6, 16, -57, .55, 1.6, 0)
cabin(80, -61, 5, 4, 2.5, 0x77746b, door=2)
box(75, .75, -56, 1.4, 1.5, .9, 'metal', TEAL); box(75, 1.53, -56, 1.5, .06, 1, 'paint', 0x2c3436); box(74.68, .78, -55.53, .6, 1.2, .04, 'paint', 0x3a4a50); box(75.34, .78, -55.53, .6, 1.2, .04, 'paint', 0x3a4a50); solid(75, -56, 1.4, .9, 1.5)
for dx in (-.4, 0, .4): rod((75 + dx, 1.5, -56.2), (75 + dx * 3, 6, -58.6), .03, 'paint', TYRE, 6)
tent(65, -70, 5, 3.8, 2.6); tent(71.5, -72.5, 4.2, 3.4, 2.4); truck(88.5, -58, .15)
for x, z, w, along in ((68, -64, 12, 1), (68, -54, 12, 1), (62, -59, 10, 0), (74, -64, 3, 1)): fence(x, z, w, bool(along))
rod((82.6, 2.5, -61), (82.6, 5.5, -61), .03); block([69.9, .5, -67.6, 72.1, 3.1, -66.4])

# The Quarry
site, floor = 'quarry', .6
for x, z, w, d, h, out in ((-84, 0, 25, .8, 2, -1), (-93, 21, 6, .8, 2, 1), (-76, 21, 8, .8, 2, 1), (-96, 10, .8, 21, 3, -1), (-72, 10, .8, 21, 3, 1)): bench(x, z, w, d, h, out)
for x, z, w, d, h in ((-84, 11.4, 1.7, 1.2, 1.2), (-80.4, 15.6, 1.3, 1.9, 1.15), (-85.6, 24, 2, 1.3, 1.25), (-99.5, 14, 1.6, 2.2, 1.7), (-67, 7, 1.5, 1.8, 1.3), (-104, 32, 2.4, 1.6, 1.5)): stone(x, z, w, d, h); solid(x, z, w, d, h)
for x, z in ((-84.5, 12.6), (-79.6, 14.2), (-90, 15.8), (-92.6, 15.6), (-88.9, 13.2)):
    for _ in range(6): s = random.uniform(.12, .4); stone(x + random.uniform(-.7, .7), z + random.uniform(-.7, .7), s, s * random.uniform(.7, 1.2), s * .8, -.05, .05)
# Belt conveyor climbing from the crusher to the loading end
slope = lambda z: 2.2 + (z - 4) * .12
for s in (-.5, .5):
    for y in (0, .55): rod((-91 + s, slope(4) + y, 4), (-91 + s, slope(20) + y, 20), .045, 'metal', RUST, 6)
    for i in range(13): z = 4 + i * 16 / 13; u = z + 16 / 13; rod((-91 + s, slope(z), z), (-91 + s, slope(u) + .55, u), .028, 'metal', RUST, 6); rod((-91 + s, slope(z), z), (-91 + s, slope(z) + .55, z), .028, 'metal', RUST, 6)
for i in range(27): z = 4.2 + i * .6; rod((-91.46, slope(z) + .58, z), (-90.54, slope(z) + .58, z), .05, 'metal', IRON, 8)
box(-91, slope(12) + .66, 12, .86, .03, 16.1, 'paint', 0x1c1d1e, tilt=-math.atan(.12), bevel=0)
for i in range(22): z = random.uniform(5, 19); s = random.uniform(.1, .26); stone(-91 + random.uniform(-.25, .25), z, s, s, s, slope(z) + .67, .03)
for z in (6, 12, 18):
    for s in (-.62, .62): rod((-91 + s * 1.3, 0, z), (-91 + s * .8, slope(z), z), .07, 'metal', RUST, 8)
    rod((-91.75, .7, z), (-90.35, slope(z) - .2, z), .03, 'metal', RUST, 6); solid(-91, z, 1.5, .3, 3.6)
b = place(-91, floor, 14); box(0, .75, 0, 2.2, 1.5, 2.2, 'metal', RUST, at=b); lathe(-91, 14, [(1.1, 1.5), (1.5, 2.1), (1.42, 2.1), (1.0, 1.5)], 'metal', RUST, 4); solid(-91, 14, 2.2, 2.2, 2)
rod((-89.85, .8, 14), (-89.6, .8, 14), .55, 'metal', IRON, 20); box(-91, .9, 18, .9, 1.8, .9, 'metal', 0xb98a2c); box(-91, 1.1, 18.47, .6, .9, .04, 'paint', 0x2c3436); solid(-91, 18, .9, .9, 1.8); rod((-91, 1.8, 18), (-91, 3.4, 18), .04)
# The holding pen: bars on three sides, a sheet roof and a gate left open toward the works
for x in (-78, -74):
    for z in (8, 12): rod((x, -.2, z), (x, 2.6, z), .07);
for z in (8, 12):
    for i in range(27): rod((-78 + i * .154, 0, z), (-78 + i * .154, 2.5, z), .014, sides=6)
    for y in (.1, 1.25, 2.5): rod((-78, y, z), (-74, y, z), .03, sides=6)
    solid(-76, z, 4, .14, 2.5)
for i in range(27): rod((-74, 0, 8 + i * .154), (-74, 2.5, 8 + i * .154), .014, sides=6)
for y in (.1, 1.25, 2.5): rod((-74, y, 8), (-74, y, 12), .03, sides=6)
solid(-74, 10, .14, 4, 2.5)
for i in range(18): box(-76, 2.66 + (.025 if i % 2 else 0), 7.8 + i * .26, 4.6, .03, .27, 'metal', 0x6e5a4b, tilt=0, bevel=0)
for i in range(9): rod((-78 - i * .13, .1, 11.9 + i * .05), (-78 - i * .13, 2.3, 11.9 + i * .05), .014, sides=6)
for y in (.1, 1.2, 2.3): rod((-78, y, 11.9), (-79.1, y, 12.3), .025, sides=6)
box(-74.7, .22, 10, .8, .1, 1.9, 'wood', 0x926338); box(-74.7, .32, 10, .74, .12, 1.8, 'canvas', CLOTH)
# A loading gantry over the works entrance
for x in (-89, -85): rod((x, -.2, 20), (x, 5, 20), .13, 'metal', 0xb98a2c, 10); solid(x, 20, .3, .3, 4)
for y in (4.5, 5): rod((-89.6, y, 20), (-84.4, y, 20), .07, 'metal', 0xb98a2c, 8)
for i in range(8): rod((-89 + i * .5, 4.5, 20), (-88.5 + i * .5, 5 if i % 2 else 4.5, 20), .03, 'metal', 0xb98a2c, 6)
rod((-87, 4.5, 20), (-87, 3.2, 20), .015); box(-87, 3.1, 20, .3, .24, .2, 'metal', IRON)

# Pump Station Nine
site, floor = 'pump', 2.
for t in ((74, 28, 4.2, 7), (88, 25, 3, 5), (74, 39, 2.8, 4)): tank(*t)
for dz, r, y in ((0, .3, 2.75), (.75, .2, 2.7), (-.6, .15, 2.68)):
    rod((61, y, 34 + dz), (107, y, 34 + dz), r, 'metal', (RUST, TEAL, 0xb98a2c)[0 if dz == 0 else 1 if dz > 0 else 2], 16)
    for x in range(63, 107, 6): flange(x, y, 34 + dz, r + .09, 'x')
for x in (64, 70, 81, 90, 101, 106):
    for z in (33, 35.2): rod((x, -.2, z), (x, 2.55, z), .08); solid(x, z, .25, .25, 2.4)
    box(x, 2.35, 34.1, .16, .14, 2.6)
for x, z1, r in ((84, 34, .3), (86, 34.75, .2)):
    rod((x, 2.7, z1), (x, .3, z1), r, 'metal', RUST, 16); flange(x, 1.4, z1, r + .09, 'y'); box(x, .16, z1, 1, .4, 1, 'concrete', 0x8a877c); valve(x, 1.3, z1 + r + .1); solid(x, z1, .8, .8, 2.4)
rod((88, 2.7, 34), (88, 2.7, 28), .2, 'metal', TEAL, 14); rod((74, 2.7, 34), (74, 2.7, 32), .2, 'metal', RUST, 14); rod((74, 2.7, 34), (74, 2.7, 36.5), .2, 'metal', RUST, 14); valve(88, 2.8, 31)
for x in (77.3, 78.7): rod((x, 0, 21.4), (x, 1.05, 21.4), .16, 'metal', RUST, 12)
cabinet(78, 22, 1.6, 1.2, 1.6); solid(78, 22, 1.6, 1.2, 1.7)
cabin(92, 36.6, 4.4, 3.2, 2.5, 0x77746b, door=2); truck(96.2, 30.4, math.pi, tanker=True); truck(79.5, 44.6, math.pi / 2)
fence(82, 14, 36)
lamp_post(73, 21, 6.5, .7); lamp_post(94, 42, 6.5, -2.4)
for i in range(3): rod((99.2 + i * .66, 0, 38), (99.2 + i * .66, .9, 38), .3, 'paint', (0x7b2d22, 0x35506a, 0x35506a)[i], 18)
solid(99.86, 38, 2, .62, .9)

# Northgate
site, floor = 'north', 3.5
def barrier(x, z, length, along):
    n = round(length / 2)
    for i in range(n):
        t = -length / 2 + (i + .5) * length / n; m = place(x + (t if along else 0), floor, z + (0 if along else t), 0 if along else math.pi / 2); b = bmesh.new(); rows = []
        for e in (-1, 1): rows.append([b.verts.new(m @ Vector((e * (length / n / 2 - .03), y, w))) for w, y in ((.5, 0), (.5, .22), (.27, .55), (.2, 1.6), (-.2, 1.6), (-.27, .55), (-.5, .22), (-.5, 0))])
        for k in range(8): b.faces.new((rows[0][k], rows[0][(k + 1) % 8], rows[1][(k + 1) % 8], rows[1][k]))
        b.faces.new(rows[0]); b.faces.new(rows[1]); put(b, 'concrete', 0xb8b3a6 if i % 2 else 0x8a877c, smooth=False)
    solid(x, z, length if along else 1.2, 1.2 if along else length, 1.6)
barrier(-10, -100, 10, True); barrier(11, -100, 8, True); barrier(-12, -112, 13, False); barrier(13, -112, 13, False)
box(-4.8, .55, -99, .5, 1.1, .5, 'paint', 0xd8d3c6); box(-4.8, 1.15, -99, .56, .1, .56, 'paint', 0xa33224); solid(-4.8, -99, 1.2, 1.2, 1.6); box(-5.35, 1, -99, .6, .5, .4, 'metal', IRON)
box(5.6, .5, -99, .2, 1, .2, 'metal', IRON); cabin(-7.6, -96.4, 2.2, 2.2, 2.6, 0x8d9698, door=3)
for x in (-6.2, 7.4): rod((x, -.2, -100.2), (x, 6.2, -100.2), .16, 'metal', IRON, 12); solid(x, -100.2, .4, .4, 6)
for y, d in ((5.4, 0), (6.1, 0), (5.4, .6), (6.1, .6)): rod((-6.2, y, -100.2 - d), (7.4, y, -100.2 - d), .06, 'metal', IRON, 8)
for i in range(14): x = -6.2 + i * 13.6 / 14; u = x + 13.6 / 14; rod((x, 5.4 if i % 2 else 6.1, -100.2), (u, 6.1 if i % 2 else 5.4, -100.2), .03, 'metal', IRON, 6)
for i in range(9): box(-5.4 + i * 1.5, 5.75, -99.98, .75, .5, .05, 'paint', 0xa33224 if i % 2 else 0xd8d3c6)
for x in (-3, 3.8): box(x, 5.2, -99.9, .5, .16, .4, 'lamp')
truck(2.5, -106.6, 0); truck(2.5, -115.2, 0); truck(2.5, -125.6, 0); truck(2.7, -134.4, 0)
fence(-18.5, -100, 7); fence(18.5, -100, 7)
for x, z in ((-8.6, -106), (8.9, -112)):
    for r in range(4):
        for k in range(4 - r % 2): box(x + (k - 1.5 + (r % 2) * .5) * .62, .14 + r * .25, z, .64, .27, .42, 'canvas', SAND, bevel=.1)
    solid(x, z, 2.6, .5, 1.05)

# ---- What makes each country its own: the works, camps and landmarks on the way in
WHITE, RED, BLUE, YELLOW, GREY, DARK = 0xe2dfd6, 0xa33a28, 0x2f5673, 0xc08f2c, 0x8a8f8f, 0x24282a
# Digits and capitals for painted numbers, five rows of three dots.
FONT = {
    '0': '75557', '1': '26227', '2': '71747', '3': '71717', '4': '55711', '5': '74717', '6': '74757', '7': '71122', '8': '75757', '9': '75717', 'D': '65556', 'L': '44447', 'S': '74717', 'U': '55557'}
def stencil(at, words, size, c):
    """Painted signs on a flat side: `at` puts x to the right, y up and z out of the wall."""
    b = bmesh.new()
    for i, letter in enumerate(words):
        for r, row in enumerate(FONT.get(letter, '00000')):
            r0 = None
            for k in range(4):
                on = k < 3 and int(row) >> (2 - k) & 1
                if on and r0 is None: r0 = k
                if not on and r0 is not None:
                    x0, x1, y = (i * 4 + r0) * size, (i * 4 + k) * size, (2 - r) * size; r0 = None
                    b.faces.new([b.verts.new(at @ Vector(q)) for q in ((x0, y - size / 2, 0), (x1, y - size / 2, 0), (x1, y + size / 2, 0), (x0, y + size / 2, 0))])
    put(b, 'paint', c, False, sheet=True)
def steel(m, length, h, waves, deep, tone, rng):
    """A pressed steel side standing on x with its ribs facing z: sloping ribs, and here and there a dent."""
    b = bmesh.new(); step = length / waves; line = []
    for i in range(waves): line += [(-length / 2 + (i + u) * step, v) for u, v in ((.06, 0), (.36, 0), (.56, -deep), (.86, -deep))]
    line = [(-length / 2, 0)] + line + [(length / 2, -deep)]; dents = [(rng.uniform(-.42, .42) * length, rng.uniform(.25, .75) * h, rng.uniform(.2, .5), rng.uniform(.02, .055)) for _ in range(rng.choice((1, 2, 3)))]
    def at(u, y, v): return m @ Vector((u, y, v - sum(d * max(0, 1 - ((u - p) ** 2 + (y - q) ** 2) / r ** 2) for p, q, r, d in dents)))
    levels = (0, .3, .62, 1); front = [[b.verts.new(at(u, y * h, v)) for u, v in line] for y in levels]
    back = [[b.verts.new(m @ Vector((u, y * h, -deep - .05))) for u in (-length / 2, length / 2)] for y in (0, 1)]
    for p, q in zip(front, front[1:]):
        for k in range(len(line) - 1): b.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
    b.faces.new([*front[0][::-1], *back[0]]); b.faces.new([*front[-1], *back[1][::-1]]); b.faces.new((back[0][1], back[0][0], back[1][0], back[1][1]))
    b.faces.new([*[r[0] for r in front], back[1][0], back[0][0]]); b.faces.new([*[r[-1] for r in front][::-1], back[0][1], back[1][1]])
    put(b, 'metal', tone, smooth=False)
def container(x, z, along_x, c, level=0):
    """A 6 m shipping container; `level` stacks it on others. Each has its own number, wear and dents, always the same ones in the same place."""
    w, d, h = 2.44, 6.06, 2.6; m = place(x, floor + level * h, z, math.pi / 2 if along_x else 0); rng = random.Random(f'{x},{z},{level}'); seed = rng.uniform(0, 90)
    rgb = [min(1, v * GAIN['metal'] * rng.uniform(.82, 1.12)) for v in linear(c)]; rust = [v * GAIN['metal'] for v in linear(0x6b3a20)]; low, old = floor + level * h, rng.uniform(.15, .5)
    def tone(q):
        # Rust creeps up from the bottom and down from the top rail, in patches.
        y = q.z - low; n = noise.noise(Vector((q.x * .9 + seed, q.y * .9, q.z * 1.3))) * .5 + .5; k = max(0, min(1, (n - .62 + old * .5) * 2.4)) * (.35 + .65 * max(0, 1 - y / .8, (y - h + .5) / .5))
        return [a + (b - a) * k for a, b in zip(rgb, rust)]
    dark = [v * .8 for v in rgb]; frame = lambda q: [v * .82 for v in tone(q)]
    box(0, h / 2, 0, w - .3, h - .12, d - .3, 'metal', lambda q: dark, at=m)
    side = lambda turn, out: m @ Matrix.Rotation(turn, 4, 'Y') @ Matrix.Translation((0, .1, out))
    for s in (1, -1): steel(side(s * math.pi / 2, w / 2 - .03), d - .22, h - .22, 20, .075, tone, rng)
    steel(side(math.pi, d / 2 - .03), w - .22, h - .22, 8, .06, tone, rng)
    for a in (-1, 1):
        for b in (-1, 1): box(a * (w / 2 - .07), h / 2, b * (d / 2 - .07), .15, h, .15, 'metal', frame, at=m)
        for y in (.08, h - .06): box(a * (w / 2 - .05), y, 0, .11, .17 if y < 1 else .1, d, 'metal', frame, at=m); box(0, y, a * (d / 2 - .05), w, .17 if y < 1 else .1, .11, 'metal', frame, at=m)
        # Pockets for a forklift, low in the long sides
        for v in (-1, 1): box(a * (w / 2 + .002), .085, v * 1.02, .012, .11, .36, 'paint', 0x0c0d0e, at=m, bevel=0)
    for i in range(9): box(0, h - .015, (i - 4) * .64, w - .24, .035, .34, 'metal', tone, at=m, bevel=0)
    # Two doors at one end with their locking bars, handles and hinges, and steel blocks on all eight corners
    for a in (-1, 1):
        box(a * .57, h / 2, d / 2 - .035, 1.1, h - .3, .06, 'metal', tone, at=m)
        for y in (.5, 1.02, 1.54, 2.06): box(a * .57, y, d / 2 + .004, 1.02, .24, .03, 'metal', tone, at=m, bevel=.012)
        for y in (.35, .95, 1.6, 2.25): box(a * 1.12, y, d / 2 + .02, .1, .14, .05, 'paint', IRON, at=m)
        for u in (.3, .82):
            rod((a * u, .12, d / 2 + .06), (a * u, h - .12, d / 2 + .06), .022, 'paint', GREY, 8, at=m)
            for y in (.2, .8, 1.8, h - .2): box(a * u, y, d / 2 + .05, .1, .06, .05, 'paint', IRON, at=m)
            box(a * (u - .13), 1.05, d / 2 + .08, .3, .035, .025, 'paint', GREY, at=m)
        for b in (-1, 1):
            for y in (.07, h - .07): box(a * (w / 2 - .07), y, b * (d / 2 - .07), .2, .16, .2, 'paint', 0x4a4d4c, at=m)
    # Its number on the right door and high on both long sides, faded by the weather
    code = 'DLSU' + ''.join(rng.choice('0123456789') for _ in range(6)); faded = 0xb4b2a8 if sum(linear(c)) < 1.2 else 0x3a3d3f
    stencil(m @ Matrix.Translation((.16, h - .32, d / 2 + .022)), code, .021, faded)
    for s in (1, -1): stencil(m @ Matrix.Rotation(s * math.pi / 2, 4, 'Y') @ Matrix.Translation((d / 2 - 2.05, h - .42, w / 2 - .024)), code, .042, faded)
    box(.72, h - .62, d / 2 + .024, .34, .2, .012, 'paint', 0xb9b6aa, at=m, bevel=0)
    a, b = (d, w) if along_x else (w, d)
    if not level: solid(x, z, a, b, h)
def hangar(x, z, w, d, h, c, along_x=False):
    """An arched shed, open at both ends, that people can walk through."""
    m = place(x, floor, z, math.pi / 2 if along_x else 0); n = 18; b = bmesh.new(); rings = max(2, round(d / .5))
    arc = lambda k, r=1.: (-w / 2 * r * math.cos(math.pi * k / n), 1.6 * (k not in (0, n)) + (h - 1.6) * r * math.sin(math.pi * k / n))
    rows = [[b.verts.new(m @ Vector((*arc(k, 1 if i % 2 else .988), -d / 2 + d * i / rings))) for k in range(n + 1)] for i in range(rings + 1)]
    for p, q in zip(rows, rows[1:]):
        for k in range(n): b.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
    bmesh.ops.solidify(b, geom=b.faces[:], thickness=.05); put(b, 'metal', c, smooth=False)
    for i in range(round(d / 4) + 1):
        zz = -d / 2 + .1 + i * (d - .2) / round(d / 4)
        for k in range(n): rod((*arc(k, .965), zz), (*arc(k + 1, .965), zz), .07, 'metal', IRON, 6, at=m)
    for i in range(round(d / 6)): box(0, h - .45, -d / 2 + 3 + i * 6, .3, .1, 1.3, 'lamp', at=m); rod((0, h - .4, -d / 2 + 3 + i * 6), (0, h - .1, -d / 2 + 3 + i * 6), .015, at=m)
    for s in (-1, 1): box(s * (w / 2 - .1), .3, 0, .35, .6, d, 'concrete', 0x8a877c, at=m)
    box(0, .02, 0, w - .5, .06, d, 'worn', 0x77746b, at=m, bevel=0)
    for s in (-1, 1):
        if along_x: solid(x, z + s * (w / 2 - .15), d, .5, h * .75)
        else: solid(x + s * (w / 2 - .15), z, .5, d, h * .75)
def heap(x, z, r, h, c):
    """A conical spoil heap with slumps down its sides."""
    rows = 9; b = bmesh.new(); k = 40; seed = random.uniform(0, 9)
    ring = lambda i: [b.verts.new(UP @ Vector((x + (q := r * (1 - i / rows) * (1 + .09 * math.sin(a * 5 + seed) + .05 * math.sin(a * 11 + i))) * math.cos(a), floor - .15 + h * (i / rows) ** .93 + .06 * math.sin(a * 13 + i * 2), z + q * math.sin(a)))) for a in [t * math.tau / k for t in range(k)]]
    all_rows = [ring(i) for i in range(rows)]; top = b.verts.new(UP @ Vector((x, floor + h * .97, z)))
    for p, q in zip(all_rows, all_rows[1:]):
        for t in range(k): b.faces.new((p[t], p[(t + 1) % k], q[(t + 1) % k], q[t]))
    for t in range(k): b.faces.new((all_rows[-1][t], all_rows[-1][(t + 1) % k], top))
    put(b, 'canvas', c); solid(x, z, r * 1.25, r * 1.25, h * .5); solid(x, z, r * 1.75, r * .7, h * .25); solid(x, z, r * .7, r * 1.75, h * .25)
def belt(a, b, w=.9):
    """An inclined conveyor on trestles between two points (x, y, z) above the floor."""
    a, b = Vector(a), Vector(b); d = b - a; side = Vector((-d.z, 0, d.x)).normalized() * w / 2; n = round(d.length / 1.3)
    for s in (-1, 1):
        for y in (0, .5): rod(a + side * s + Vector((0, y, 0)), b + side * s + Vector((0, y, 0)), .04, 'metal', YELLOW, 6)
        for i in range(n): p, q = a + d * i / n + side * s, a + d * (i + 1) / n + side * s; rod(p, q + Vector((0, .5, 0)), .025, 'metal', YELLOW, 5)
    for i in range(n + 1): p = a + d * i / n + Vector((0, .52, 0)); rod(p - side, p + side, .05, 'metal', DARK, 8)
    m = bmesh.new(); m.faces.new([m.verts.new(UP @ (v + Vector((0, floor + .6, 0)))) for v in (a - side * .9, a + side * .9, b + side * .9, b - side * .9)]); put(m, 'paint', 0x3a3a38)
    for t in (.3, .62, .92):
        p = a + d * t
        for s in (-1, 1): q = p + side * s * 1.5; rod((q.x, -.2, q.z), p + side * s, .07, 'metal', YELLOW, 8)
        solid(p.x, p.z, 1, 1, p.y)
def water_tower(x, z, h, c):
    for a in range(4):
        u = math.pi / 4 + a * math.pi / 2; v = u + math.pi / 2; foot, top = (x + 2.1 * math.cos(u), -.2, z + 2.1 * math.sin(u)), (x + 1.4 * math.cos(u), h, z + 1.4 * math.sin(u)); rod(foot, top, .11, 'metal', IRON, 10); solid(foot[0], foot[2], .4, .4, h)
        for k in range(3):
            y, y2 = h * k / 3, h * (k + 1) / 3; r, r2 = 2.1 - .7 * k / 3, 2.1 - .7 * (k + 1) / 3
            rod((x + r * math.cos(u), y, z + r * math.sin(u)), (x + r2 * math.cos(v), y2, z + r2 * math.sin(v)), .03, 'metal', IRON, 6); rod((x + r * math.cos(v), y, z + r * math.sin(v)), (x + r2 * math.cos(u), y2, z + r2 * math.sin(u)), .03, 'metal', IRON, 6)
    lathe(x, z, [(.05, h - .5), (1.3, h - .1), (1.9, h + .1), (1.9, h + 2.4), (1.95, h + 2.45), (1.2, h + 3), (.03, h + 3.25)], 'metal', c); rod((x, 0, z), (x, h, z), .12, 'metal', RUST, 10)
def poles(points, h=7.5):
    """Power poles with sagging wires."""
    for x, z in points: rod((x, -.9, z), (x, h, z), .13, 'wood', 0x6b5238, 10, .09); box(x, h - .5, z, 2, .12, .12, 'wood', 0x6b5238); solid(x, z, .3, .3, h)
    for (x, z), (u, v) in zip(points, points[1:]):
        for o in (-.85, 0, .85):
            line = [(x + o + (u - x) * t, h - .42 - 1.1 * 4 * t * (1 - t), z + (v - z) * t) for t in [i / 8 for i in range(9)]]
            for p, q in zip(line, line[1:]): rod(p, q, .014, 'paint', DARK, 4)
def sandbags(x, z, along_x=True, n=5):
    for r in range(4):
        for k in range(n - r % 2): t = (k - (n - 1) / 2 + (r % 2) * .5) * .62; box(x + (t if along_x else 0), .14 + r * .25, z + (0 if along_x else t), .64 if along_x else .42, .27, .42 if along_x else .64, 'canvas', SAND, bevel=.1)
    w = n * .62 + .1; solid(x, z, w if along_x else .5, .5 if along_x else w, 1.05)
def digger(x, z, turn, c):
    """A tracked excavator with its boom out in front (+Z before it is turned)."""
    m = place(x, floor, z, turn); b = lambda *a, kind='paint', c=c, **k: box(*a, kind=kind, c=c, at=m, **k)
    for s in (-1, 1):
        b(s * 1.25, .55, 0, .62, .8, 4.1, c=DARK, bevel=.12)
        for k in range(20): b(s * 1.25, .97, -1.95 + k * .205, .7, .07, .14, c=0x33373a, bevel=0); b(s * 1.25, .1, -1.8 + k * .19, .7, .07, .13, c=0x33373a, bevel=0)
        for k in range(5): rod((s * 1.54, .5, -1.5 + k * .75), (s * 1.6, .5, -1.5 + k * .75), .26, 'paint', 0x4a4e50, 14, at=m)
    b(0, .75, 0, 1.9, .5, 2.4, c=DARK); rod((0, 1, 0), (0, 1.25, 0), .8, 'paint', DARK, 24, at=m)
    b(0, 1.75, -.7, 2.6, 1.1, 3, bevel=.08); b(0, 1.7, -2.35, 2.5, 1, .5, c=DARK, bevel=.14); b(-.85, 2.45, 1, 1, 1.5, 1.35, bevel=.05)
    b(-.85, 2.6, 1.69, .86, 1, .03, kind='glass'); b(-1.37, 2.6, 1, .03, 1, 1.1, kind='glass'); b(-.34, 2.6, 1, .03, 1, 1.1, kind='glass'); rod((.8, 2.3, -1.4), (.8, 3, -1.4), .08, 'metal', RUST, 10, at=m)
    pts = [(1.0, 1.9), (2.6, 4.2), (4.6, 4.5), (6.6, 2.2), (6.9, .9)]; wide = [.42, .4, .34, .3]
    for (z0, y0), (z1, y1), w in zip(pts, pts[1:], wide): d = math.hypot(z1 - z0, y1 - y0); b(.25, (y0 + y1) / 2, (z0 + z1) / 2, w, w * 1.25, d + .2, tilt=-math.atan2(y1 - y0, z1 - z0), bevel=.05)
    for p, q in (((1.5, 1.7), (2.9, 3.7)), ((3, 4.75), (5, 4.6)), ((5.4, 3.9), (6.7, 1.7))): rod((.25, p[1], p[0]), (.25, q[1], q[0]), .09, 'paint', GREY, 10, at=m)
    b(.25, .65, 6.8, 1.2, .9, .12, c=DARK, tilt=.5); b(.25, .28, 7.1, 1.2, .12, .8, c=DARK, tilt=.2)
    for s in (-1, 1): b(.25 + s * .6, .6, 7, .06, .8, .8, c=DARK)
    for k in range(5): b(-.22 + k * .235, .2, 7.55, .09, .07, .3, c=GREY)
    w, d = (3.3, 4.4) if abs(math.cos(turn)) > .7 else (4.4, 3.3); solid(x, z, w, d, 2.6); q = m @ Vector((.25, 0, 6.6)); solid(q.x, -q.y, 1.4, 1.4, 1.2)
def crane(x, z, reach):
    """A harbour crane on four legs whose arm reaches out over the water (+X)."""
    c = 0xb5542a
    for a in (-1, 1):
        for b in (-1, 1): box(x + a * 3.4, 5, z + b * 3.4, .6, 10, .6, 'paint', c); box(x + a * 3.4, .35, z + b * 3.4, .8, .7, 1.6, 'paint', DARK); solid(x + a * 3.4, z + b * 3.4, .9, 1.7, 9)
        box(x + a * 3.4, 6, z, .4, .5, 6.8, 'paint', c); box(x, 9.8, z + a * 3.4, 7.2, .7, .5, 'paint', c); rod((x - 3.4, 2, z + a * 3.4), (x + 3.4, 9.4, z + a * 3.4), .1, 'paint', c, 8)
    box(x, 10.3, z, 5, .4, 5, 'paint', DARK); rod((x, 10.4, z), (x, 11.4, z), 1.3, 'paint', DARK, 28); box(x - 1.2, 12.9, z, 5, 3, 3.4, 'metal', c, bevel=.06); box(x - 4.2, 12.4, z, 1.6, 2, 3.2, 'concrete', 0x77746b); box(x + 1.6, 12.6, z + 1.2, 1.5, 1.9, 1.3, 'paint', WHITE); box(x + 2.37, 12.8, z + 1.2, .03, 1.3, 1.1, 'glass')
    tip = Vector((x + reach, 26, z)); foot = Vector((x + 1.2, 13.4, z)); n = 14; at2 = lambda t, dy, dz: foot + (tip - foot) * t + Vector((-dy * .5, dy, dz)) * (1 - .55 * t)
    for i in range(n):
        t, u = i / n, (i + 1) / n
        for dy, dz in ((-.7, -.7), (-.7, .7), (.7, -.7), (.7, .7)): rod(at2(t, dy, dz), at2(u, dy, dz), .075, 'paint', c, 6)
        for (a1, b1), (a2, b2) in (((-.7, -.7), (.7, -.7)), ((-.7, .7), (.7, .7)), ((-.7, -.7), (-.7, .7)), ((.7, -.7), (.7, .7))): rod(at2(t, a1, b1), at2(u, a2, b2), .035, 'paint', c, 5)
    for s in (-.5, .5): rod((x - 2.5, 18, z + s), tip, .035, 'paint', DARK, 5); rod((x - 2.5, 14.4, z + s), (x - 2.5, 18, z + s * .4), .1, 'paint', c, 8)
    rod(tip, (tip.x, 8, z), .03, 'paint', DARK, 5); box(tip.x, 7.6, z, .5, .8, .4, 'paint', YELLOW); solid(x, z, .01, .01, .01)
def ship(x, z, length, beam, c):
    """A coaster lying at the quay, bow towards +Z, floating at the sea's level."""
    keel, deck = -3.2 - floor, 3.6 - floor; n = 28; b = bmesh.new(); rows = []
    for i in range(n + 1):
        t = i / n; zz = z - length / 2 + length * t; w = beam / 2 * (1 - max(0, (t - .72) / .28) ** 2.2) * (1 - .25 * max(0, (.1 - t) / .1)); up = 1.5 * max(0, (t - .75) / .25) ** 2
        rows.append([b.verts.new(UP @ Vector((x + s * w * k, floor + y + (up if y > 0 else 0), zz + (1.6 * max(0, (t - .9) / .1) * (y - keel) / (deck - keel))))) for s, k, y in ((-1, 1, deck + .9), (-1, 1, deck), (-1, .97, -1.2 - floor), (-1, .55, keel), (1, .55, keel), (1, .97, -1.2 - floor), (1, 1, deck), (1, 1, deck + .9))])
    for p, q in zip(rows, rows[1:]):
        for k in range(7): b.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
        b.faces.new((p[1], q[1], q[6], p[6]))
    b.faces.new(rows[0]); put(b, 'metal', c)
    aft = z - length / 2 + 6; y = deck
    for h, w, d, k in ((2.6, .86, 8, 0), (2.6, .78, 7, 1), (2.5, .72, 6, 2), (2.4, .9, 4.5, 3)): box(x, y + h / 2, aft + (k == 3) * .6, beam * w, h, d, 'paint', WHITE); [box(x - beam * w * .36 + i * beam * w * .18, y + h * .55, aft + d / 2 + (k == 3) * .6 + .01, .7 if k < 3 else 1.5, .6 if k < 3 else 1, .05, 'glass' if (i + k) % 3 else 'lamp') for i in range(5)]; y += h
    rod((x, y, aft - 1), (x, y + 5, aft - 1), .12, 'paint', WHITE, 8); rod((x - 2, y + 3, aft - 1), (x + 2, y + 3, aft - 1), .05, 'paint', WHITE, 6); box(x, y + 1.3, aft - 2.6, 2, 2.8, 1.8, 'paint', RED); box(x, y + 2.9, aft - 2.6, 2.1, .4, 1.9, 'paint', DARK)
    box(x, deck + .5, z + 4, beam * .74, 1, length * .56, 'metal', 0x5a6063)
    for i in range(3):
        for k, col in ((-1, BLUE), (0, RED), (1, YELLOW)):
            m = place(x + k * 2.6, floor + deck + 1, z - 6 + i * 6.6); box(0, 1.3, 0, 2.4, 2.56, 6, 'metal', (col, TEAL, RUST)[(i + k) % 3], at=m)
    for i in range(18):
        for s in (-1, 1): zz = z - length * .3 + i * length * .034; rod((x + s * beam * .48, deck + .9, zz), (x + s * beam * .48, deck + 1.7, zz), .03, 'paint', WHITE, 5)
    for s in (-1, 1): rod((x + s * beam * .48, deck + 1.7, z - length * .3), (x + s * beam * .48, deck + 1.7, z + length * .29), .03, 'paint', WHITE, 5)
    block([x - beam / 2, -4, z - length / 2, x + beam / 2, 14, z + length / 2])
def lighthouse(x, z, h):
    for k in range(6): r0, r1 = 2.6 - .19 * k, 2.6 - .19 * (k + 1); lathe(x, z, [(r0, h * k / 6 - .3 * (k == 0)), (r1, h * (k + 1) / 6)], 'paint', RED if k % 2 else WHITE)
    lathe(x, z, [(1.4, h), (2.3, h + .1), (2.3, h + .35), (1.2, h + .35)], 'paint', DARK); lathe(x, z, [(1.1, h + .35), (1.1, h + 2.4)], 'glass', WHITE); lathe(x, z, [(1.35, h + 2.4), (1.3, h + 2.6), (.1, h + 3.7), (.02, h + 4.4)], 'paint', RED); box(x, h + 1.3, z, .7, .9, .7, 'lamp')
    for k in range(20): a, b = k * math.tau / 20, (k + 1) * math.tau / 20; p = lambda a, y: (x + 2.2 * math.cos(a), h + y, z + 2.2 * math.sin(a)); rod(p(a, .3), p(a, 1.4), .025, 'paint', DARK, 5); rod(p(a, 1.4), p(b, 1.4), .025, 'paint', DARK, 5)
    box(x, 1, z + 2.55, 1, 2, .15, 'paint', 0x3a4a50); solid(x, z, 4.8, 4.8, h)
def barracks(x, z, w, d, c, lit=True):
    """A log or plaster house with a steep roof and lit windows; its ridge runs along the longer side."""
    long_x = w >= d; m = place(x, floor, z, 0 if long_x else math.pi / 2); L, D, h = max(w, d), min(w, d), 2.7
    box(0, .25, 0, L + .2, .5, D + .2, 'concrete', 0x77746b, at=m); box(0, h / 2 + .4, 0, L, h, D, 'wood' if c == 0 else 'plaster', 0x7a5a3c if c == 0 else c, at=m)
    if c == 0:
        for i in range(11):
            for s in (-1, 1): rod((-L / 2 - .15, .62 + i * .245, s * D / 2), (L / 2 + .15, .62 + i * .245, s * D / 2), .125, 'wood', 0x8a6844, 8, at=m); rod((s * L / 2, .5 + i * .245, -D / 2 - .15), (s * L / 2, .5 + i * .245, D / 2 + .15), .125, 'wood', 0x8a6844, 8, at=m)
    rise = D * .42; top = h + .4
    for s in (-1, 1):
        slope = math.hypot(D / 2 + .6, rise * (D / 2 + .6) / (D / 2)); box(0, top + rise / 2 - .05, s * (D / 4 + .15), L + 1.1, .16, slope, 'wood', 0x4e3b2b, at=m, tilt=s * math.atan2(rise, D / 2)); box(0, top + rise / 2 + .1, s * (D / 4 + .15), L + 1.16, .16, slope + .05, 'metal', 0x59646a, at=m, tilt=s * math.atan2(rise, D / 2))
        b = bmesh.new(); e = [b.verts.new(m @ Vector(v)) for v in ((s * L / 2, top - .05, -D / 2), (s * L / 2, top - .05, D / 2), (s * L / 2, top + rise - .05, 0))]; b.faces.new(e); bmesh.ops.solidify(b, geom=b.faces[:], thickness=.1); put(b, 'wood', 0x6b5238)
        for i in range(int(L / 2.6)):
            u = -L / 2 + 1.5 + i * 2.6
            if s > 0 and i == 1: box(u, 1.45, s * (D / 2 + .13), 1.05, 2.1, .1, 'paint', 0x3a4a50, at=m); box(u, .3, s * (D / 2 + .6), 1.5, .3, .9, 'concrete', 0x8a877c, at=m); box(u, 2.7, s * (D / 2 + .2), .3, .14, .16, 'lamp', at=m); continue
            box(u, 1.75, s * (D / 2 + .12), 1.2, 1.1, .08, 'paint', 0xc9c2ab, at=m); box(u, 1.75, s * (D / 2 + .15), 1.02, .92, .06, 'lamp' if lit and (i + (s > 0)) % 3 == 0 else 'glass', at=m); box(u, 1.75, s * (D / 2 + .19), .05, .92, .03, 'paint', 0xc9c2ab, at=m); box(u, 1.75, s * (D / 2 + .19), 1.02, .05, .03, 'paint', 0xc9c2ab, at=m)
    box(L * .28, top + rise + .1, D * .12, .6, 1.5, .6, 'concrete', 0x7b4a3a, at=m); solid(x, z, w, d, h + rise * .7)
def logs(x, z, along_x=True, n=5):
    for r in range(3):
        for k in range(n - r): t, y = (k - (n - 1 - r) / 2) * .46, .23 + r * .4; a = (x - 2.6, y, z + t) if along_x else (x + t, y, z - 2.6); b2 = (x + 2.6, y, z + t) if along_x else (x + t, y, z + 2.6); rod(a, b2, .22, 'wood', 0x6b5238, 10)
    solid(x, z, 5.2 if along_x else n * .46, n * .46 if along_x else 5.2, 1.2)
def mast(x, z, h):
    for a in range(3):
        u, v = a * math.tau / 3, (a + 1) * math.tau / 3; p = lambda u, y: (x + .45 * math.cos(u), y, z + .45 * math.sin(u)); rod(p(u, 0), p(u, h), .04, 'paint', RED, 6)
        for k in range(int(h / .9)): rod(p(u, k * .9), p(v, k * .9 + .9), .02, 'paint', WHITE if k // 4 % 2 else RED, 5)
        rod((x + .45 * math.cos(u), h * .9, z + .45 * math.sin(u)), (x + h * .4 * math.cos(u), 0, z + h * .4 * math.sin(u)), .012, 'paint', DARK, 4)
    box(x, h + .1, z, .25, .3, .25, 'lamp'); solid(x, z, 1.1, 1.1, h)

# Salt Flats: the salt works west of the relay
site, floor = 'salt', 2.
hangar(8, -88, 11, 22, 6.4, 0x8d9698, along_x=True); hangar(-30, -14, 12, 24, 7, 0x9c7a5a)
for q in ((46, -60, 6.5, 5), (52, -70, 5, 4), (44, -48, 5.5, 4.4), (-6, -40, 7, 5.6), (-18, -52, 5, 4), (-52, -36, 6, 4.8), (84, -20, 6, 4.6), (28, 26, 6.5, 5)): heap(*q, 0xf0ede6)
belt((36, .9, -66), (46, 5.7, -60)); belt((-16, .9, -36), (-6, 6.2, -40)); digger(38.5, -53, 1.9, YELLOW); digger(-44, -28, 4.2, YELLOW)
for q in ((-4, -76, 1, RED), (3, -76, 1, BLUE), (-4, -76, 1, TEAL, 1), (20, -76, 0, YELLOW), (-46, -6, 0, BLUE), (-43, -6, 0, RUST), (-46, -6, 0, WHITE, 1), (58, -30, 1, RUST), (66, -28, 1, BLUE), (-14, 2, 1, RED)): container(*q)
water_tower(28, -78, 9, 0x9fa8a6); water_tower(-52, -16, 8, RUST); truck(-28, -18, 0); truck(8, -88, math.pi / 2); poles([(-70, -8), (-46, -20), (-20, -30), (8, -36), (34, -28), (58, -44)])
for x, z, a in ((-60, 0, 1), (-24, 4, 1), (14, -48, 0), (32, -34, 1), (-10, -64, 1), (60, -78, 1)): sandbags(x, z, bool(a))
cabin(-62, -6, 5, 3, 2.6, 0x8d9698, door=0); cabin(18, -34, 4.4, 3, 2.6, 0x77746b, door=0)

# The Quarry: the rim camp and the machines on the benches
site, floor = 'quarry', .6
digger(-100, 22, 2.6, YELLOW); truck(-72, 26, 1.2); heap(-104, 4, 4, 3, 0xa8754e); heap(-66, -6, 4.5, 3.4, 0xa8754e); lamp_post(-88, 26, 7, 2.4); lamp_post(-70, 14, 7, -1.5)
floor = 16.6
barracks(30, 34, 12, 5.5, 0xa58a6c); barracks(44, 26, 5.5, 11, 0xa58a6c); hangar(38, 4, 12, 18, 7, 0x9c7a5a, along_x=True); water_tower(54, 14, 9, RUST); digger(20, 6, .6, YELLOW); truck(38, 4, math.pi / 2)
for q in ((24, 27, 1, RUST), (48, 38, 1, YELLOW), (48, 38, 1, RED, 1), (28, -10, 0, TEAL), (31, -10, 0, RUST)): container(*q)
for x, z, a in ((16, 26, 0), (16, 13, 0), (40, 20, 1), (-16, 60, 0)): sandbags(x, z, bool(a))
floor = 16.26; sandbags(12, 58); floor = 16.6
lamp_post(22, 20, 7, .4); lamp_post(8, 74, 7, 3.6); fence(30, 42, 24); poles([(60, 40), (56, 4), (40, -14), (14, -14), (-6, -8)]); heap(4, 36, 5, 3.6, 0xa8754e); heap(12, 42, 6, 4.4, 0xb07a50)

# Pump Station Nine: the harbour, the storage yard and the light on the headland
site, floor = 'pump', 2.
ship(122.5, 32, 52, 13, 0x2c3f4e); crane(106.8, 28, 17)
for q in ((66, 60, 1, BLUE), (73, 60, 1, RED), (66, 60, 1, TEAL, 1), (80, 60, 1, YELLOW), (80, 60, 1, RUST, 1), (87, 60, 1, BLUE), (68, 4, 1, RUST), (75, 4, 1, BLUE), (75, 4, 1, RED, 1), (84, 4, 0, TEAL), (60, 22, 0, RED), (60, 30, 0, YELLOW), (60, 22, 0, BLUE, 1)): container(*q)
hangar(70, 74, 12, 26, 7, 0x6e7b80, along_x=True); barracks(66, -12, 14, 6, 0x9a978c); lamp_post(62, 40, 7, 1.5); lamp_post(100, 16, 7, 2.2); lamp_post(108, 6, 7, 1.6); lamp_post(130, 9.5, 6, 3.1); lamp_post(92, 56, 7, 3.1)
def pump(x, z, c):
    """A motor driving a pump on a concrete bed, sucking from the main line at z = 34.75 (north of it)."""
    box(x, .15, z, 1.3, .5, 2.7, 'concrete', 0x8a877c); box(x, .45, z, .8, .12, 2.4, 'metal', IRON); solid(x, z, 1.3, 2.7, 1.5)
    rod((x, .95, z + .1), (x, .95, z + 1.15), .36, 'paint', c, 28); rod((x, .95, z + 1.15), (x, .95, z + 1.3), .33, 'paint', DARK, 28, .26)
    for k in range(14): a = k * math.tau / 14; box(x + .38 * math.cos(a), .95 + .38 * math.sin(a), z + .62, .07, .02, .9, 'paint', c, bevel=0) if abs(math.cos(a)) > .3 else None
    box(x + .42, 1.08, z + .6, .2, .3, .34, 'paint', DARK); rod((x, .95, z - .25), (x, .95, z + .1), .07, 'paint', GREY, 12)
    for u in (-.25, .1): box(x, .95, z + u, .3, .34, .05, 'paint', YELLOW)
    rod((x, .95, z - .75), (x, .95, z - .3), .42, 'paint', 0x3f5f66, 28); rod((x, .95, z - .82), (x, .95, z - .74), .3, 'metal', IRON, 20); rod((x + .26, .95, z - .52), (x + .26, 1.7, z - .52), .13, 'paint', 0x3f5f66, 16)
    for k in range(8): a = k * math.tau / 8; rod((x + .36 * math.cos(a), .95 + .36 * math.sin(a), z - .79), (x + .36 * math.cos(a), .95 + .36 * math.sin(a), z - .73), .025, 'paint', GREY, 6)
    flange(x + .26, 1.7, z - .52, .22, 'y'); rod((x + .26, 1.7, z - .52), (x + .26, 2.7, z - .52), .13, 'paint', 0x3f5f66, 16); rod((x + .26, 2.7, z - .52), (x + .26, 2.7, 34.75), .13, 'paint', 0x3f5f66, 16)
    rod((x, .95, z - .8), (x, .95, z - 1.25), .15, 'metal', RUST, 16); rod((x, .95, z - 1.25), (x, 0, z - 1.25), .15, 'metal', RUST, 16)
    rod((x - .2, 1.36, z - .52), (x - .2, 1.6, z - .52), .015, 'paint', GREY, 6); rod((x - .2, 1.68, z - .56), (x - .2, 1.68, z - .48), .08, 'paint', DARK, 18); rod((x - .2, 1.68, z - .48), (x - .2, 1.68, z - .474), .066, 'paint', 0xd8d3c6, 18)
pump(82, 38, 0x2f5a7a); pump(85.2, 38, 0x2f5a7a)
# Welds, saddles and more valves along the main line, and a tray of cables over it
for x in range(65, 107, 6):
    for dz, r, y in ((0, .3, 2.75), (.75, .2, 2.7), (-.6, .15, 2.68)): rod((x - .02, y, 34 + dz), (x + .02, y, 34 + dz), r + .012, 'metal', IRON, 16)
for x, dz, r in ((67, 0, .3), (76, .75, .2), (98, 0, .3), (103, .75, .2)):
    rod((x - .3, 2.72, 34 + dz), (x + .3, 2.72, 34 + dz), r + .1, 'metal', 0x9b3b2a, 18); [flange(x + s * .32, 2.72, 34 + dz, r + .15, 'x') for s in (-1, 1)]; valve(x, 2.72 + r, 34 + dz)
for x in (64, 70, 81, 90, 101, 106): rod((x, 2.4, 33), (x, 3.42, 33), .045, 'metal', IRON, 8); box(x, 3.36, 33.2, .06, .06, .6)
for s in (32.95, 33.45): box(85, 3.44, s, 42, .1, .02, 'metal', GREY, bevel=0)
for i in range(70): box(64.3 + i * .6, 3.4, 33.2, .04, .02, .5, 'metal', GREY, bevel=0)
for k, z in enumerate((33.04, 33.12, 33.2, 33.29, 33.37)):
    for i in range(14): a, b = 64 + i * 3, 67 + i * 3; q = lambda u: (u, 3.43 + .012 * (k % 2), z + .015 * math.sin(u * 1.3 + k)); rod(q(a), q(b), .026, 'paint', (TYRE, TYRE, 0x5b2a22, TYRE, 0x2b3a4a)[k], 6)
rod((78, 1.6, 21.42), (78, 3.4, 21.42), .05, 'metal', IRON, 8); rod((78, 3.4, 21.42), (78, 3.4, 33.2), .05, 'metal', IRON, 8)
# The transformer that feeds it all
box(66.8, .1, 25.4, 2.2, .3, 1.9, 'concrete', 0x8a877c); box(66.8, .95, 25.4, 1.3, 1.4, 1, 'paint', 0x66706a); solid(66.8, 25.4, 2, 1.7, 2)
for s in (-1, 1):
    for k in range(9): box(66.8 - .56 + k * .14, .95, 25.4 + s * .66, .03, 1.1, .32, 'paint', 0x66706a, bevel=0)
    rod((66.8 + s * .9, .5, 25.4), (66.8 + s * .9, 1.5, 25.4), .16, 'paint', 0x66706a, 18); box(66.8 + s * .7, 1.3, 25.4, .3, .08, .08, 'metal', IRON)
for k in (-1, 0, 1):
    for j in range(4): rod((66.8 + k * .4, 1.66 + j * .09, 25.4), (66.8 + k * .4, 1.72 + j * .09, 25.4), .1 - .012 * j, 'paint', 0x6b3a2a, 16)
    rod((66.8 + k * .4, 2.0, 25.4), (66.8 + k * .4, 2.12, 25.4), .02, 'paint', GREY, 8)
cabinet(63.9, 26.4, 1.1, .7, 1.5, 0x59646a, math.pi / 2); solid(63.9, 26.4, .8, 1.1, 1.6)
# Gratings over the drains, manhole covers and a painted kerb by the tanks
for z in (31.2, 46.4):
    for i in range(44): box(64.4 + i * .85, .012, z, .8, .03, .42, 'metal', 0x2a2f31, bevel=0); [box(64.12 + i * .85 + j * .14, .03, z, .05, .016, .36, 'paint', 0x33393b, bevel=0) for j in range(5)]
for x, z in ((72, 20.4), (91, 20.2), (98, 46.2), (68.4, 51)): rod((x, -.05, z), (x, .05, z), .5, 'concrete', 0x77746b, 28); rod((x, 0, z), (x, .058, z), .4, 'paint', 0x2b3032, 28); [box(x - .24 + k * .16, .062, z, .05, .012, .5, 'paint', 0x3f4648, bevel=0) for k in range(4)]
# Stores along the containers: pallets of drums, spare pipe, a cable drum and gas bottles
def pallet(x, z, turn=0):
    m = place(x, floor, z, turn)
    for i in range(6): box(-.5 + i * .2, .135, 0, .15, .025, 1.1, 'wood', 0x9a7a52, at=m, bevel=0)
    for u in (-.48, 0, .48): box(0, .06, u, 1.15, .11, .1, 'wood', 0x8a6a45, at=m, bevel=0)
    return m
for x, z, turn, cols in ((71, 57.7, .05, (BLUE, BLUE, RED, BLUE)), (84.6, 57.8, -.08, (0x4b5a3c, 0x4b5a3c, 0x4b5a3c, YELLOW))):
    m = pallet(x, z, turn); solid(x, z, 1.3, 1.3, 1.1)
    for (u, v), col in zip(((-.29, -.27), (.29, -.27), (-.29, .29), (.29, .29)), cols):
        rod((u, .15, v), (u, 1.03, v), .28, 'paint', col, 22, at=m); [rod((u, y - .015, v), (u, y + .015, v), .29, 'paint', col, 22, at=m) for y in (.17, .44, .74, 1.02)]; rod((u + .15, 1.03, v), (u + .15, 1.05, v), .035, 'paint', GREY, 8, at=m)
for k, (y, z) in enumerate(((.2, 6.4), (.2, 6.76), (.2, 7.12), (.51, 6.58), (.51, 6.94))): rod((70.2, y, z - .3), (75.8, y, z - .3), .17, 'metal', (RUST, TEAL)[k % 2], 18)
for x in (71, 75): box(x, .03, 6.46, .12, .06, 1.3, 'wood', 0x8a6a45)
solid(73, 6.46, 5.6, 1.2, .8)
for s in (-.42, .42): rod((80.3 + s, .75, 5), (80.3 + s + .06, .75, 5), .75, 'wood', 0x8a6a45, 28)
[rod((79.92 + k * .085, .75, 5), (79.99 + k * .085, .75, 5), .54, 'paint', 0x2a2c2e, 28) for k in range(9)]; rod((79.9, .75, 5), (80.7, .75, 5), .5, 'paint', TYRE, 28); solid(80.3, 5, 1, 1.5, 1.4)
for i in range(4): rod((89.45, .05, 35.9 + i * .3), (89.45, 1.35, 35.9 + i * .3), .115, 'paint', (0x3b5a3c, 0x3b5a3c, 0x7b2d22, GREY)[i], 16); rod((89.45, 1.35, 35.9 + i * .3), (89.45, 1.52, 35.9 + i * .3), .1, 'paint', DARK, 16, .04)
rod((89.3, .9, 35.7), (89.3, .9, 37), .02, 'paint', YELLOW, 6); solid(89.45, 36.35, .3, 1.3, 1.5)
# Ladders of the pipe bridge: hose reels and red extinguisher boxes on its legs
for x in (70, 90): box(x, 1.2, 35.36, .36, .62, .2, 'paint', RED); box(x, 1.2, 35.47, .28, .5, .01, 'paint', 0xb9b6aa, bevel=0)
for x in (64, 81, 101):
    for k in range(6): rod((x, .1 + k * .2, 33), (x, .2 + k * .2, 33), .087, 'paint', (YELLOW, DARK)[k % 2], 12)
    for k in range(6): rod((x, .1 + k * .2, 35.2), (x, .2 + k * .2, 35.2), .087, 'paint', (YELLOW, DARK)[k % 2], 12)
for i in range(9): rod((112.2, -.2, 0 + i * 7.5), (112.2, .55, 0 + i * 7.5), .2, 'paint', DARK, 14, .26); solid(112.2, i * 7.5, .4, .4, .55)
for i in range(16): z = -3 + i * 4.4; box(113.05, -1.2, z, .25, 2.2, .7, 'paint', DARK, bevel=.08)
for x, z, a in ((56, 44, 0), (56, 12, 0), (76, 10, 1), (96, 6, 1), (120, 6, 0)): sandbags(x, z, bool(a))
truck(70, 74, math.pi / 2); poles([(64, -26), (62, -18), (60, 0), (58, 14)]); floor = 18.4; lighthouse(92, -88, 17); barracks(82, -82, 8, 5, WHITE)

# Northgate: the camp in the pass and the checkpoints on the road up
site, floor = 'north', 4.4
barracks(20, -30, 13, 6, 0); barracks(26, -18, 6, 11, 0); barracks(-8, -22, 10, 5.5, 0, False); logs(14, -20); logs(-12, -30, False); mast(28, -34, 20); sandbags(4, -40); sandbags(10, -40); truck(16, -12, 1.2); lamp_post(11, -28, 6.5, 1.6); lamp_post(-2, -26, 6.5, -1.6)
floor = 6.6; barracks(-14, 18, 9, 5.5, 0); barrier(-2, 8, 6, True); barrier(12, 8, 6, True); sandbags(-8, 10); logs(14, 16, False); lamp_post(-6, 14, 6.5, 1.2)
floor = 3.5; barracks(20, -88, 11, 6, 0x9a978c); barracks(-24, -86, 6, 12, 0x9a978c); container(26, -106, 0, TEAL); container(-28, -100, 1, RUST); mast(-26, -128, 24); lamp_post(-16, -92, 6.5, 1.5); lamp_post(24, -110, 6.5, -1.5); lamp_post(-30, -110, 6.5, 2)

# Black Ice: the research station in its bowl, and the laboratory inside the mountain
CONC, PALE, DOOR, SEA, STEEL = 0x8f8f88, 0xc4ccca, 0x4d5b61, 0x5f7f80, 0x8d9698
def wall(x0, z0, x1, z1, h=3.4, t=.4, doors=(), tall=0, band=SEA):
    """A straight inside wall with openings 2.1 m wide at the given places along it."""
    along = abs(x1 - x0) > abs(z1 - z0); lo, hi = sorted((x0, x1) if along else (z0, z1)); fix = z0 if along else x0
    marks = [lo] + [v for d in sorted(doors) for v in (d - 1.05, d + 1.05)] + [hi]; at = lambda u: (u, fix) if along else (fix, u); size = lambda l, t: (l, t) if along else (t, l)
    for a, b in zip(marks[::2], marks[1::2]):
        if b - a < .05: continue
        (x, z), (w, d) = at((a + b) / 2), size(b - a, t); box(x, h / 2, z, w, h, d, 'plaster', PALE, bevel=0); solid(x, z, w, d, max(h, tall))
        w, d = size(b - a, t + .03); box(x, .62, z, w, 1.24, d, 'plaster', band, bevel=0); box(x, 1.27, z, w, .05, d + .0, 'paint', 0x2f3a3d, bevel=0); w, d = size(b - a, t + .06); box(x, .07, z, w, .14, d, 'paint', 0x2a3033, bevel=0)
    for d in doors:
        (x, z), (w, dd) = at(d), size(2.1, t); box(x, (h + 2.3) / 2, z, w, h - 2.3, dd, 'plaster', PALE, bevel=0)
        for s in (-1, 1): (x, z), (w, dd) = at(d + s * 1.0), size(.12, t + .12); box(x, 1.17, z, w, 2.34, dd, 'metal', DOOR)
        (x, z), (w, dd) = at(d), size(2.12, t + .12); box(x, 2.34, z, w, .12, dd, 'metal', DOOR)
def glow(x, z, h=3.4, along_x=True, lit=True):
    """A pair of tubes under the ceiling, and the light they give."""
    w, d = (1.5, .34) if along_x else (.34, 1.5); box(x, h - .06, z, w, .1, d, 'paint', 0x59646a)
    if not lit: box(x, h - .12, z, w - .1, .03, d - .1, 'glass'); return
    box(x, h - .12, z, w - .1, .03, d - .1, 'lamp', bevel=0); GLOWS.setdefault(site, []).append((x, floor + h - .2, z))
def slab(x0, z0, x1, z1, h=3.4, beams=True):
    """Floor and ceiling of a room."""
    x, z, w, d = (x0 + x1) / 2, (z0 + z1) / 2, x1 - x0, z1 - z0
    box(x, -.02, z, w, .12, d, 'worn' if h > 5 else 'floor', 0x6d716d, bevel=0); box(x, h + .2, z, w, .4, d, 'concrete', CONC, bevel=0)
    if beams:
        for i in range(int(d / 4) + 1): box(x, h - .12, z0 + .3 + i * (d - .6) / max(1, int(d / 4)), w, .24, .3, 'concrete', CONC, bevel=0)
def desk(x, z, turn=0, screens=2, seat=True):
    m = place(x, floor, z, turn); box(0, .74, 0, 1.8, .05, .8, 'paint', 0xb9b6aa, at=m)
    for s in (-1, 1): box(s * .78, .37, 0, .22, .72, .7, 'paint', 0x59646a, at=m)
    for k in range(screens): u = (k - (screens - 1) / 2) * .62; box(u, 1.08, -.18, .54, .36, .05, 'paint', DARK, at=m); box(u, 1.08, -.15, .49, .31, .01, 'glass', at=m, bevel=0); rod((u, .76, -.2), (u, .95, -.2), .03, 'paint', DARK, 8, at=m)
    box(.1, .78, .16, .46, .03, .17, 'paint', 0x2f3336, at=m); box(-.55, .79, .1, .3, .04, .22, 'paint', 0xe8e4da, at=m, turn=.3)
    if seat: rod((.1, .05, .85), (.1, .46, .85), .04, 'metal', IRON, 8, at=m); box(.1, .5, .85, .5, .08, .48, 'canvas', 0x2f3a3d, at=m, turn=.4); box(.18, .85, 1.08, .46, .5, .07, 'canvas', 0x2f3a3d, at=m, turn=.4); [rod((.1, .06, .85), (.1 + .3 * math.cos(k * 1.257), .04, .85 + .3 * math.sin(k * 1.257)), .02, 'metal', IRON, 6, at=m) for k in range(5)]
    w, d = (1.8, .8) if abs(math.cos(turn)) > .7 else (.8, 1.8); solid(x, z, w, d, .85)
def bed(x, z, turn=0):
    m = place(x, floor, z, turn)
    for s in (-1, 1):
        for e in (-1, 1): rod((s * .4, 0, e * .92), (s * .4, 1.0 if e < 0 else .8, e * .92), .025, 'paint', GREY, 8, at=m); rod((s * .4, .08, e * .92 - .02), (s * .4, .08, e * .92 + .02), .08, 'paint', DARK, 12, at=m)
        rod((s * .4, .72, -.5), (s * .4, .72, .5), .018, 'paint', GREY, 6, at=m)
    box(0, .5, 0, .86, .06, 1.9, 'metal', GREY, at=m); box(0, .6, 0, .84, .14, 1.86, 'canvas', 0xc9d2d2, at=m, bevel=.05); box(0, .71, -.68, .6, .11, .36, 'canvas', 0xe4e8e6, at=m, bevel=.05); box(0, .69, .35, .88, .05, 1.05, 'canvas', 0x5f7f80, at=m, bevel=.02)
    rod((.62, 0, -.8), (.62, 1.9, -.8), .018, 'paint', GREY, 6, at=m); box(.62, 1.7, -.8, .14, .24, .06, 'paint', 0xc9d8dc, at=m)
    w, d = (.95, 2) if abs(math.cos(turn)) > .7 else (2, .95); solid(x, z, w, d, .85)
def rack(x, z, turn=0):
    """A server cabinet with rows of little lights."""
    m = place(x, floor, z, turn); box(0, 1.05, 0, .72, 2.1, .95, 'paint', 0x23282b, at=m)
    for k in range(13):
        box(0, .2 + k * .145, .48, .62, .12, .02, 'paint', 0x363d41, at=m, bevel=0)
        for j in range(4): box(-.25 + j * .05, .2 + k * .145, .492, .018, .018, .006, 'paint', (0x54ff7a, 0x54ff7a, 0xffb13d, 0x3aa0ff)[(k * 3 + j) % 4], at=m, bevel=0)
    w, d = (.72, .95) if abs(math.cos(turn)) > .7 else (.95, .72); solid(x, z, w, d, 2.1)
def shelf(x, z, turn=0):
    m = place(x, floor, z, turn)
    for s in (-1, 1): box(s * .88, 1, 0, .05, 2, .45, 'metal', IRON, at=m)
    for y in (.15, .75, 1.35, 1.95):
        box(0, y, 0, 1.8, .04, .45, 'metal', IRON, at=m)
        if y < 1.9:
            for k in range(5):
                if random.random() < .8: hh = random.uniform(.16, .4); box(-.68 + k * .34, y + .02 + hh / 2, random.uniform(-.05, .05), random.uniform(.18, .3), hh, .3, 'paint', random.choice((0xb79c72, 0x5b6d72, 0x8a3b2c, 0xc4ccca, 0x4b5a3c)), at=m)
    w, d = (1.85, .5) if abs(math.cos(turn)) > .7 else (.5, 1.85); solid(x, z, w, d, 2)
def frost(x, z, r):
    """Meltwater that ran in, froze and never left."""
    for k in range(7): a = random.uniform(0, 6.28); q = random.uniform(0, r * .5); lathe(x + q * math.cos(a), z + q * math.sin(a), [(r * random.uniform(.4, .75), .03), (r * .3, .09), (.02, .11)], 'paint', 0xb6d2e2, 14)
def icicles(x0, z0, x1, z1, y):
    n = round(math.hypot(x1 - x0, z1 - z0) / .22)
    for k in range(n):
        if random.random() < .75: t = (k + random.random()) / n; l = random.uniform(.12, .6); rod((x0 + (x1 - x0) * t, y, z0 + (z1 - z0) * t), (x0 + (x1 - x0) * t, y - l, z0 + (z1 - z0) * t), .035, 'paint', 0xc6dcea, 6, .004)
def pipe_run(points, r, c, kind='metal'):
    for a, b in zip(points, points[1:]): rod(a, b, r, kind, c, 14); rod(b, (b[0], b[1] + .001, b[2]), r * 1.25, kind, c, 14)
def portal(z, w, h, face, back):
    """A concrete mouth in the mountainside. `face` 1 looks towards +Z; it reaches `back` metres into the slope."""
    zz = z - face * back / 2
    for s in (-1, 1): box(s * (w / 2 + 2.1), h / 2 + 1, zz, 4.2, h + 3, back, 'concrete', CONC, bevel=.08); solid(s * (w / 2 + 2.1), zz, 4.2, back, 14); box(s * (w / 2 + 5.4), h * .3, z - face * (back / 2 + .8), 3.6, h * 1.3, back - 1.6, 'concrete', 0x7d7d77, bevel=.08); solid(s * (w / 2 + 5.4), z - face * (back / 2 + .8), 3.6, back - 1.6, 9)
    box(0, h + 1.25, zz, w + .1, 2.5, back, 'concrete', CONC, bevel=0); box(0, h + 2.65, zz + face * .15, w + 9.4, .4, back + .7, 'concrete', 0x7d7d77, bevel=.08)
    for i in range(round(w / .7)): box(-w / 2 + .35 + i * w / round(w / .7), h + .28, z + face * .04, .36, .34, .05, 'paint', YELLOW if i % 2 else DARK, bevel=0)
    icicles(-w / 2 - 4, z + face * .45, w / 2 + 4, z + face * .45, h + 2.5)

site, floor = 'ice', 6.
portal(-44.2, 5.2, 3.7, 1, 11)
for s in (-1, 1): box(s * 3.4, 3.1, -44, .5, .3, .4, 'paint', DARK); box(s * 3.4, 2.95, -43.9, .36, .06, .3, 'lamp'); LAMPS.setdefault(site, []).append((s * 3.4, floor + 2.9, -43.4))
# The way down: a sloping road between concrete walls with ribs, pipes and lights
def way_down():
    global floor
    n = 9
    for i in range(n):
        z0, z1 = -52 - i * 20 / n, -52 - (i + 1) * 20 / n; f = lambda z: 6 - 4 * (lambda t: t * t * (3 - 2 * t))(max(0, min(1, (-z - 52) / 18))); ya, yb = f(z0), f(z1); mid, tilt = (ya + yb) / 2, math.atan2(ya - yb, z0 - z1); floor = mid; L = math.hypot(z0 - z1, ya - yb) + .04; z = (z0 + z1) / 2
        box(0, -.02, z, 5.4, .12, L, 'floor', 0x6d716d, tilt=-tilt, bevel=0); box(0, 3.75, z, 5.4, .3, L, 'concrete', CONC, tilt=-tilt, bevel=0)
        for s in (-1, 1):
            box(s * 3.2, 1.7, z, 1.2, 4.6, z0 - z1 + .02, 'plaster', PALE, bevel=0); solid(s * 3.2, z, 1.2, z0 - z1, 12); box(s * 2.58, 1.8, z0, .18, 3.7, .35, 'concrete', CONC, bevel=0)
            rod((s * 2.42, 3.2, z0), (s * 2.42, 3.2 + yb - ya, z1), .09, 'metal', RUST if s > 0 else TEAL, 14); box(s * 2.45, 1.0, z, .06, .12, z0 - z1, 'paint', YELLOW, tilt=-tilt, bevel=0)
        if i % 2 == 0: glow(0, z, 3.55, False)
    floor = 6.
    for s in (-1, 1): box(s * 3.2, 1.9, -48, 1.2, 3.8, 8, 'plaster', PALE, bevel=0); solid(s * 3.2, -48, 1.2, 8, 12)
    box(0, -.02, -47.6, 5.4, .1, 9, 'floor', 0x6d716d, bevel=0); glow(0, -49, 3.65, False)
    for s in (-1, 1): box(s * 2.62, 1.8, -55.4, .3, 3.7, .7, 'metal', DOOR); box(s * 2.44, 1.8, -55.4, .06, 3.4, .5, 'paint', YELLOW)
    frost(-1.6, -46.2, 1.1); frost(1.4, -58, .8)
way_down()
floor = 2.
slab(-31, -109, 31, -72); solid(0, -110, 64, 2, 14); [solid(s * 31.4, -90.5, 2, 40, 14) for s in (-1, 1)]
box(0, 1.7, -108.9, 62, 3.4, .3, 'plaster', PALE, bevel=0); [box(s * 30.55, 1.7, -90.5, .3, 3.4, 37, 'plaster', PALE, bevel=0) for s in (-1, 1)]
wall(-31, -72, -2.6, -72, tall=14); wall(2.6, -72, 31, -72, tall=14)
wall(-8, -72, -8, -109, doors=(-80, -101)); wall(8, -72, 8, -109, doors=(-78, -98)); wall(-31, -92, -8, -92, doors=(-13,)); wall(8, -90, 31, -90, doors=(26,))
# The hall: Horizon's first antenna in the middle, a control desk, benches and stores
lathe(0, -90, [(2.1, 0), (2.1, .3), (1.7, .34), (1.7, .5)], 'metal', IRON); lathe(0, -90, [(.7, .5), (.62, 2.5), (.9, 2.7), (.9, 3.3)], 'paint', STEEL)
for k in range(5): lathe(0, -90, [(1.0 - k * .05, .7 + k * .36), (1.15 - k * .05, .74 + k * .36), (1.15 - k * .05, .84 + k * .36), (1.0 - k * .05, .88 + k * .36)], 'metal', 0xb5702a)
for k in range(6): a = k * math.tau / 6; rod((1.9 * math.cos(a), .3, -90 + 1.9 * math.sin(a)), (1.9 * math.cos(a), 1.1, -90 + 1.9 * math.sin(a)), .035, 'paint', YELLOW, 8); b = a + math.tau / 6; rod((1.9 * math.cos(a), 1.08, -90 + 1.9 * math.sin(a)), (1.9 * math.cos(b), 1.08, -90 + 1.9 * math.sin(b)), .03, 'paint', YELLOW, 8); rod((1.6 * math.cos(a), .4, -90 + 1.6 * math.sin(a)), (.8 * math.cos(a), 3.3, -90 + .8 * math.sin(a)), .05, 'paint', 0x22272a, 8)
solid(0, -90, 3.6, 3.6, 3.3)
desk(-5.6, -88, math.pi / 2, 3); desk(5.6, -88.5, -math.pi / 2, 2); desk(-3, -105.6, 0, 3); desk(3, -105.6, 0, 2)
for x, z in ((-6.9, -75.2), (6.9, -84), (-6.9, -95.6), (6.9, -104)): cabinet(x, z, 1.1, .6, 1.9, 0x66706a, math.pi / 2 if x < 0 else -math.pi / 2); solid(x, z, .7, 1.2, 1.9)
for x in (-3.4, 3.4): box(x, .045, -90, .12, .012, 35, 'paint', YELLOW, bevel=0)
for z in (-76, -82, -98, -103): glow(0, z)
glow(-5, -90, along_x=False); glow(5, -90, along_x=False)
pipe_run([(-7.4, 3.05, -72.4), (-7.4, 3.05, -108.6)], .12, RUST); pipe_run([(-7.05, 3.1, -72.4), (-7.05, 3.1, -108.6)], .07, TEAL); pipe_run([(7.4, 3.05, -72.4), (7.4, 3.05, -108.6)], .15, STEEL)
for i in range(17): box(6.9, 3.02, -73.2 - i * 2.15, .5, .05, .06, 'metal', IRON)
# The medical wing: beds behind screens, a lamp over the operating table, cupboards
for x in (-28.6, -25.2, -21.8, -18.4): bed(x, -74.2)
for x in (-26.9, -23.5, -20.1):
    for s in (-1, 1): rod((x, 0, -74.2 + s), (x, 1.85, -74.2 + s), .02, 'paint', GREY, 6)
    box(x, 1.05, -74.2, .03, 1.45, 1.95, 'canvas', 0x9fb8b8, bevel=0)
box(-20, .5, -84, .5, 1, .9, 'paint', STEEL); box(-20, .98, -84, .8, .12, 2.1, 'canvas', 0x3f5a5a, bevel=.04); solid(-20, -84, .9, 2.1, 1.05); rod((-20, 3.4, -84), (-20, 2.5, -84), .04, 'paint', GREY, 8); lathe(-20, -84, [(.5, 2.35), (.42, 2.5), (.1, 2.55)], 'paint', 0xdfe3e1); lathe(-20, -84, [(.4, 2.34), (.02, 2.33)], 'lamp', 0)
desk(-26.5, -84.6, 0, 2); desk(-11, -89.6, math.pi, 1); [shelf(x, -91.4) for x in (-28, -25.6, -23.2, -20.8)]; cabinet(-29.8, -80, 1, .6, 1.9, 0xc4ccca, math.pi / 2); box(-15.4, .45, -74, .9, .9, .6, 'paint', 0xc4ccca); solid(-15.4, -74, .9, .6, .9); box(-12.8, .45, -74, .9, .9, .6, 'paint', 0xc4ccca); solid(-12.8, -74, .9, .6, .9)
for x, z in ((-25, -78), (-14, -78), (-25, -87), (-14, -87)): glow(x, z)
box(-30.38, 2, -86, .04, .9, .9, 'paint', 0xe8e4da, bevel=0); box(-30.35, 2, -86, .04, .7, .22, 'paint', 0xa33224, bevel=0); box(-30.35, 2, -86, .04, .22, .7, 'paint', 0xa33224, bevel=0)
# The cells: bars along the back
for x in (-29.5, -23.5, -17.5): box(x - .9 if x > -29 else -30.3, 1.7, -105, .3, 3.4, 7.6, 'plaster', PALE, bevel=0)
solid(-24.4, -105, .4, 7.6, 3.4); solid(-18.4, -105, .4, 7.6, 3.4); box(-12.6, 1.7, -105, .3, 3.4, 7.6, 'plaster', PALE, bevel=0); solid(-12.6, -105, .4, 7.6, 3.4)
for x0, x1, gap in ((-30.2, -24.5, -27.4), (-24.3, -18.5, -21.4), (-18.3, -12.7, -15.5)):
    k = x0
    while k < x1:
        if abs(k - gap) > .95: rod((k, 0, -101.2), (k, 3.4, -101.2), .022, 'metal', IRON, 8)
        k += .16
    for y in (1.1, 2.3): [rod((a, y, -101.2), (b, y, -101.2), .03, 'metal', IRON, 6) for a, b in ((x0, gap - .95), (gap + .95, x1))]
    solid((x0 + gap - .95) / 2, -101.2, gap - .95 - x0, .2, 3.4); solid((x1 + gap + .95) / 2, -101.2, x1 - gap - .95, .2, 3.4)
    for q in range(12): rod((gap + 1.0 + q * .15, .05, -101.35), (gap + 1.0 + q * .15, 2.3, -101.35), .018, 'metal', RUST, 6)
    box(x0 + .75, .42, -107.6, 1, .12, 2, 'canvas', 0x59646a, bevel=.04); box(x0 + .75, .2, -107.6, .9, .36, 1.9, 'metal', IRON); solid(x0 + .75, -107.6, 1, 2, .5); glow((x0 + x1) / 2, -104.6, along_x=False, lit=gap != -21.4)
desk(-26, -94.2, math.pi, 2); glow(-24, -96.6); glow(-12, -97); shelf(-29.9, -97, math.pi / 2)
# The laboratories: benches with glassware, fume cupboards and test pieces
for x in (13, 19, 25):
    box(x, .45, -80.6, 1.1, .9, 4.6, 'paint', 0x59646a); box(x, .92, -80.6, 1.25, .05, 4.8, 'paint', 0xd8dcd8); solid(x, -80.6, 1.25, 4.8, .95)
    for k in range(9): u, v, hh = random.uniform(-.45, .45), random.uniform(-2.1, 2.1), random.uniform(.1, .36); rod((x + u, .94, -80.6 + v), (x + u, .94 + hh, -80.6 + v), random.uniform(.04, .1), random.choice(('glass', 'paint', 'paint')), random.choice((GREY, 0x8a3b2c, 0xc4ccca, SEA)), 14)
    box(x, 1.16, -79.4, .5, .42, .4, 'paint', DARK); box(x - .26, 1.16, -79.4, .01, .32, .32, 'glass', bevel=0)
for x in (12, 14.4, 16.8): box(x, 1.2, -73, 2.1, 2.4, 1, 'paint', STEEL); box(x, 1.55, -73.52, 1.8, .9, .04, 'glass'); solid(x, -73, 2.2, 1, 2.4)
for x in (21, 23.4, 28): cabinet(x, -73, 1.3, .7, 2, 0x66706a, math.pi); solid(x, -73, 1.4, .9, 2)
desk(29.4, -82, -math.pi / 2, 2); desk(12, -88.8, math.pi, 2)
for x, z in ((13, -76.5), (22, -76.5), (13, -85.5), (22, -85.5), (28.5, -80)): glow(x, z)
# The archive: rows of servers and shelves
for z in (-94, -97.4):
    for i in range(8): rack(13.4 + i * .76, z, 0 if z > -95 else math.pi)
for z in (-103, -106): [shelf(x, z) for x in (13, 15, 17, 19)]
desk(26, -104.6, 0, 3); desk(29.4, -96, -math.pi / 2, 2); cabinet(23.4, -108.2, 1.1, .7, 1.9); solid(23.4, -108.2, 1.2, .8, 1.9)
for x, z in ((14, -92), (24, -93), (14, -100.4), (25.4, -106), (16, -107.6), (27.5, -99.4)): glow(x, z)
frost(5.5, -107, 1); frost(-29, -88.6, .8); frost(28, -88, .9)
# The station above: halls, a radome, masts, the emergency generator and what was left behind
floor = 6.
hangar(-24, -14, 12, 20, 6.5, 0x6e7b80); barracks(-26, 8, 13, 7, 0x9a978c, False); barracks(25, 6, 7, 14, 0x9a978c); barracks(-14, -34, 10, 5.5, 0x9a978c, False)
cabin(22, -20.4, 6, 4, 2.8, 0x8d9698, door=0); cabinet(18, -17.4, 1.6, .9, 1.9); solid(18, -17.4, 1.8, 1.1, 2)
box(24.4, .25, -15.6, 3.6, .3, 1.7, 'concrete', 0x8a877c); box(24.4, 1.05, -15.6, 3.1, 1.3, 1.2, 'paint', 0xb98a2a, bevel=.05); box(22.9, 1.05, -15.6, .1, 1, 1, 'paint', DARK); rod((25.4, 1.7, -15.6), (25.4, 2.9, -15.6), .08, 'metal', RUST, 10); solid(24.4, -15.6, 3.6, 1.7, 1.9); tank(29.5, -14, 1.5, 3.6)
rod((19, .12, -17), (23, .12, -15.9), .05, 'paint', TYRE, 8)
box(28, 1.6, -32, 6, 3.2, 6, 'concrete', CONC); solid(28, -32, 6, 6, 9); lathe(28, -32, [(3.2, 3.2), (3.3, 3.3), (3.3, 3.6)] + [(3.9 * math.cos(a), 6.2 + 3.9 * math.sin(a)) for a in [-.7 + k * 2.25 / 12 for k in range(13)]] + [(.02, 10.1)], 'paint', 0xd5dadb, 40)
for k in range(10): a = k * math.tau / 10; pts = [(28 + 3.93 * math.cos(b) * math.cos(a), 6.2 + 3.93 * math.sin(b), -32 + 3.93 * math.cos(b) * math.sin(a)) for b in [-.65 + j * 2.2 / 9 for j in range(10)]]; [rod(p, q, .03, 'paint', 0x7d888c, 5) for p, q in zip(pts, pts[1:])]
mast(-34, -30, 26); mast(14, -38, 14); truck(8, 12, 2.5); container(-12, -2, 0, TEAL); container(12, -30, 1, RUST); container(16, 22, 0, BLUE); container(16, 22, 0, STEEL, 1); logs(-32, 18)
sandbags(-5, -38); sandbags(5, -38); sandbags(-3, 24); sandbags(8, 27); sandbags(-13, 34, False); sandbags(13, 38, False); sandbags(3, 51)
fence(-20, 27, 14); fence(26, 27, 12)
for x, z, t in ((-8, 18, 1.2), (12, 0, -1.4), (-14, -20, 1.4), (14, -24, -1.2), (-6, 44, 2), (8, 32, -2.4)): lamp_post(x, z, 6.5, t)
for k in range(8): a = k * math.tau / 8; box(9 * math.cos(a), .12, 38 + 9 * math.sin(a), .3, .16, .3, 'paint', YELLOW); box(9 * math.cos(a), .22, 38 + 9 * math.sin(a), .16, .05, .16, 'lamp')
poles([(-17, 22), (-15, 4), (-18, -8), (-20, -26)])

# Friendly Fire: the landing place, the damaged road, the railway tunnel and the radio station
site, floor = 'vale', 9.
for x, z, t in ((32, 92, -1), (10, 112, 2.4)): lamp_post(x, z, 6.5, t)
sandbags(14, 92); sandbags(26, 108); sandbags(30, 98, False); container(33, 104, 0, OLIVE); truck(11, 100, .5); barrier(20, 113, 6, True)
def wreck(x, z, turn, c, y=0):
    """A burnt-out car, half in the snow."""
    m = place(x, floor + y, z, turn, .05); box(0, .55, 0, 1.75, .55, 4.2, 'paint', c, at=m, bevel=.12); box(0, 1.02, -.25, 1.5, .5, 2.1, 'paint', c, at=m, bevel=.16); box(0, 1.05, -.25, 1.54, .34, 1.7, 'glass', at=m); box(0, .75, 2.12, 1.4, .2, .05, 'paint', DARK, at=m)
    for s in (-1, 1):
        for e in (-1.3, 1.3): wheel(m, s * .82, e, .32, .22)
    w, d = (1.9, 4.3) if abs(math.cos(turn)) > .7 else (4.3, 1.9); solid(x, z, w, d, 1.3, floor + y)
floor = 7.6; wreck(1.5, 66, .7, 0x4a4038); wreck(-9, 54, 2.2, 0x3b4a50, -1.4); barrier(6, 71, 4, True); logs(-8, 72)
floor = 4.8; barracks(20, 34, 9, 6, 0); logs(12, 40); lamp_post(13, 28, 6, 1.2); sandbags(8, 26)
floor = 4.
def rails(z0, z1):
    for s in (-1, 1): box(s * .72, .2, (z0 + z1) / 2, .07, .14, abs(z1 - z0), 'metal', RUST, bevel=0); box(s * .72, .13, (z0 + z1) / 2, .15, .03, abs(z1 - z0), 'metal', RUST, bevel=0)
    for i in range(round(abs(z1 - z0) / .75)): box(random.uniform(-.04, .04), .06, max(z0, z1) - .4 - i * .75, 2.4, .13, .24, 'wood', 0x5b4634, turn=random.uniform(-.03, .03))
rails(22, -86)
def wagon(x, z, c, open_top=False):
    box(x, .95, z, 2.5, .22, 8, 'metal', IRON)
    for e in (-2.7, 2.7):
        for a in (-.8, .8): rod((x - .85, .47, z + e + a), (x + .85, .47, z + e + a), .36, 'metal', IRON, 20); rod((x - 1, .47, z + e + a), (x + 1, .47, z + e + a), .09, 'metal', RUST, 10)
    h = 1.2 if open_top else 2.4
    for s in (-1, 1):
        box(x + s * 1.22, 1.05 + h / 2, z, .08, h, 8, 'wood', c, bevel=0); box(x, 1.05 + h / 2, z + s * 3.96, 2.4, h, .08, 'wood', c, bevel=0)
        for i in range(9): box(x + s * 1.28, 1.05 + h / 2, z - 3.95 + i * .987, .07, h, .1, 'metal', IRON, bevel=0)
    if not open_top: box(x, 3.5, z, 2.7, .12, 8.2, 'metal', IRON); box(x, 3.62, z, 1.6, .14, 8.2, 'metal', IRON)
    solid(x, z, 2.7, 8.4, 3.6)
# The tunnel: horseshoe lining, a walkway, cables, lamps that still burn, and a wagon that never left
portal(-14.6, 5.8, 4.9, 1, 9.5); portal(-71.6, 5.8, 4.9, -1, 9.5)
for i in range(13): z = -22 - i * 3.55; box(0, 5.05, z, 5.9, .3, 3.56, 'concrete', 0x77746b, bevel=0); [box(s * 2.55, 4.55, z, 1.1, .5, 3.56, 'concrete', 0x77746b, tilt=0, bevel=.1) for s in (-1, 1)]; [box(s * 2.92, 2.4, z - 1.7, .2, 4.8, .4, 'concrete', CONC, bevel=0) for s in (-1, 1)]; box(0, 4.75, z - 1.7, 5.6, .25, .4, 'concrete', CONC, bevel=0)
for s in (-1, 1):
    box(s * 3.5, 2.4, -43.1, 1.2, 5, 50, 'concrete', 0x8a877c, bevel=0); solid(s * 3.5, -43.1, 1.2, 50, 14); rod((s * 2.8, 3.5, -16), (s * 2.8, 3.5, -70), .05, 'paint', TYRE, 8); rod((s * 2.8, 3.34, -16), (s * 2.8, 3.34, -70), .035, 'paint', 0x5b2a22, 8)
box(0, -.04, -43, 5.9, .1, 58, 'concrete', 0x5d5a52, bevel=0)
for i, z in enumerate((-20, -29, -38, -47, -56, -65)): glow(1.6 if i % 2 else -1.6, z, 4.55, False, lit=i != 2)
wagon(-1.35, -53, 0x6b3a2a); box(1.9, .2, -44.4, 1.2, .4, .9, 'wood', 0x8a6a45)
for x, z in ((1.9, -37), (2.1, -35.8)): pallet(x, z, .1)
wagon(-.0, 8, 0x4b5a3c, True)
rod((3.2, -.2, 2), (3.2, 5, 2), .08, 'paint', DARK, 10); box(3.2, 4.4, 2.1, .5, 1.1, .2, 'paint', DARK); solid(3.2, 2, .3, .3, 5)
poles([(-12, 44), (-9, 26), (-8, 8), (-8, -6)], 6.5); sandbags(-5, -8); sandbags(6, 12, False)
# North of the ridge: the station that kept the mountain in touch
barracks(-16, -102, 7, 10, 0x9a978c); mast(-7, -110, 24); cabinet(-7.6, -103.4, 1.5, .8, 1.8); solid(-7.6, -103.4, 1.7, 1, 1.9); cabin(4, -110, 5, 3, 2.7, 0x8d9698, door=0); sandbags(-4, -84); sandbags(7, -88, False); logs(14, -92); container(14, -106, 1, RUST)
for x, z, t in ((-4, -92, 1), (6, -104, -2), (3, -78, .4)): lamp_post(x, z, 6.5, t)
barrier(-60, -106, 6, False); barrier(-60, -91, 4, False); sandbags(-64, -94, False); sandbags(-106, -118, False); sandbags(-104, -106, False); lamp_post(-58, -107, 6.5, .3); lamp_post(-102, -104, 6.5, 2.6)

# The places of the last five missions
exec(compile(open(os.path.join(HERE, 'sites_late.py'), encoding='utf8').read(), 'sites_late.py', 'exec'))

def finish(bm, name, mat):
    mesh = bpy.data.meshes.new(name); bm.to_mesh(mesh); bm.free(); m = bpy.data.materials.get(mat) or bpy.data.materials.new(mat); m.use_nodes = True; mesh.materials.append(m)
    o = bpy.data.objects.new(name, mesh); bpy.context.scene.collection.objects.link(o); mesh.calc_loop_triangles(); print('SITE', name, len(mesh.loop_triangles)); return o
made = {}
for (where, kind), bm in sets.items():
    o = finish(bm, f'{where}_{kind}', kind); made.setdefault('camp' if where == 'outpost' else where, []).append(o)
    if kind != 'rock': o.modifiers.new('flat faces, soft edges', 'WEIGHTED_NORMAL').keep_sharp = True
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', 'sites.blend'), compress=True)
for name in ONLY:
    bpy.ops.object.select_all(action='DESELECT')
    for o in made.get(name, []): o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(LEVEL, name + '.glb'), export_format='GLB', use_selection=True, export_apply=True, export_tangents=True, export_vertex_color='ACTIVE', export_all_vertex_colors=True)

# Collision: the outpost file keeps what is not at a mission site, and each place gets its own.
number = lambda v: f'{v:.4f}'.rstrip('0').rstrip('.')
posts = [tuple(b) for b in old['boxes']]; middle = lambda b: ((b[0] + b[3]) / 2, (b[2] + b[5]) / 2)
keep = [b for b in base['boxes'] if not inside(*middle(b)) and tuple(b) not in posts]
# Boulders, jeeps, crates and barrels at the sites are still the old props, so their boxes stay too.
gone = {(79, 43), (95, 29), (6.5, -108), (6.5, -116), (73, 21), (94, 42)}  # replaced by modelled trucks and lamp posts
for b in base['boxes']:
    if b not in keep and tuple(b) not in posts and any((p[1], p[3]) not in gone and p[0].split('_')[0] in ('namaqualand', 'jeep', 'old', 'Barrel', 'concrete') and abs(middle(b)[0] - p[1]) < .6 and abs(middle(b)[1] - p[3]) < .6 for p in old['props']): solids.setdefault(inside(*middle(b)), []).append(b)
for b in posts: solids.setdefault(inside(*middle(b)) or 'camp', []).append(b)
rows = ['prop ' + ' '.join(map(str, p)) for p in base['props']] + ['box ' + ' '.join(map(number, b)) for b in keep] + [' '.join(map(str, ['sign', i, *s['p'], s['w'], s['h']])) for i, s in enumerate(base['signs'])]
open(os.path.join(LEVEL, 'outpost.txt'), 'w', newline='\n').write('\n'.join(rows) + '\n')
level = {'camp': None, 'salt': 2, 'quarry': .6, 'pump': 2, 'north': 3.5, 'ice': 6, 'vale': 4}
for index, name in enumerate(PLACES):
    if name not in ONLY: continue
    props = [p for p in old['props'] if (p[1], p[3]) not in gone and (inside(p[1], p[3]) or 'camp') == name and (name == 'camp' or p[0] in ('Barrel_02', 'old_military_crate', 'jeep', 'namaqualand_boulder_02'))]
    # Each place has its own ground, so its props are written down by their height above it.
    rows = ['prop ' + ' '.join(map(str, p if name == 'camp' else [p[0], p[1], number(max(-.3, min(.3, p[2] - level[name]))), *p[3:]])) for p in props] + ['box ' + ' '.join(map(number, b)) for b in solids.get(name, [])]
    rows += ['lamp ' + ' '.join(map(number, p)) for p in LAMPS.get(name, [])] + ['glow ' + ' '.join(map(number, p)) for p in GLOWS.get(name, [])]
    for l in old['ladders']:
        if l['mission'] != index: continue
        z = l.get('zip'); rows.append('ladder ' + ' '.join(map(number, [l['mission'], l['x'], l['z'], l['nx'], l['nz'], l['foot'], l['top'], l['reach']] + ([z['sx'], z['sz'], *z['from'], *z['to']] if z else []))))
    open(os.path.join(LEVEL, name + '.txt'), 'w', newline='\n').write('\n'.join(rows) + '\n'); print('SITE', name, len(props), 'props,', len(solids.get(name, [])), 'boxes')
print('SITE turned the right way out:', {n: FLIPPED.count(n) for n in set(FLIPPED)})
