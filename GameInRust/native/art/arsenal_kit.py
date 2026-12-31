"""The equipment every gun shares, for Blender scripts beside arsenal.py. Everything is in the gun's own space (+Y up, muzzle -Z, one unit is 48 cm).

    k = Kit()                                    # collects pieces; k.box, k.turn, k.pin, k.screw, k.plate, k.wire, k.strap add to it, the last word is one of PAINT
    laserbox(k, y, z)                            # aiming laser on a top rail whose top is at y, middle at z
    pad(k, x, y, z); cable(k, points)            # its switch and lead, with clips
    rail(k, z0, z1, y, x=0, roll=0)              # a rail with its teeth; y is the top. roll=90 looks to the left, -90 to the right, 180 down
    cover(k, z0, z1, y, x=0, roll=0, paint='poly')   # ribbed panel over a rail
    sling(k, points)                             # webbing with buckles and end hooks through these points
    irons(k, raised, rail, rear, front, line)    # flip-up sights: folded bases into k, the standing leaves into `raised`
    lamp(k), pointer(k), stubby(k), hider(k, z, y, r)     # the models of light, laser and grip_v, and a flash hider in front of z
    o = k.done('name')                           # one object, to go into finish() or fitting()
    holo(), magnifier(), can(), angled(), aimpoint()      # shut(pair) drops the glass; lists of the artists' own objects: call after hands() or fresh(); holo and aimpoint give (objects, glass)
"""
from arsenal import *
import random
PAINT = ('black', 'black_w', 'poly', 'poly_w', 'fde', 'fde_w', 'web', 'rubber', 'knurl', 'steel', 'glass', 'label', 'dish', 'brass', 'grey', 'grey_w'); SPAN = .16
LOOK = {'black': ((.13, .135, .145), .46, .5), 'black_w': ((.27, .275, .29), .38, .7), 'poly': ((.105, .105, .11), .7, 0), 'poly_w': ((.18, .18, .185), .62, 0), 'fde': ((.49, .405, .31), .68, 0), 'fde_w': ((.6, .51, .4), .62, 0), 'web': ((.36, .31, .235), .95, 0), 'rubber': ((.07, .07, .075), .86, 0),
        'knurl': ((.14, .145, .155), .5, .5), 'steel': ((.5, .5, .52), .33, 1), 'glass': ((.05, .07, .13), .06, .6), 'label': ((.62, .61, .56), .6, 0), 'dish': ((.85, .85, .84), .15, 1), 'brass': ((.6, .46, .22), .35, 1), 'grey': ((.2, .205, .215), .5, .4), 'grey_w': ((.34, .345, .36), .42, .6)}

def paint():
    """One picture of 16 tiles: colour, normals and roughness for everything modelled here."""
    if 'kit' in bpy.data.materials: return bpy.data.materials['kit']
    T = 256; g = np.random.default_rng(5); c, n, r = (np.zeros((4 * T, 4 * T, 3), np.float32) for _ in range(3)); y, x = np.mgrid[0:T, 0:T]
    def soft(cells):
        a = g.random((cells, cells)); at = np.linspace(0, cells, T, endpoint=False); i = at.astype(int); f = at - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells; row = a[i] * (1 - f[:, None]) + a[j] * f[:, None]; return row[:, i] * (1 - f) + row[:, j] * f
    for k, name in enumerate(PAINT):
        (rgb, rough, metal), fine = LOOK[name], g.random((T, T)); cloud = soft(5) * .5 + soft(14) * .3 + soft(40) * .2; scratch = np.zeros((T, T)); h = fine * .12; tone = .86 + .28 * cloud
        if metal and name not in ('glass', 'dish'):
            for _ in range(26):
                a, b, t, l = g.integers(T), g.integers(T), g.normal(0, .6), g.integers(8, 60)
                for s in range(l): scratch[int(a + math.sin(t) * s) % T, int(b + math.cos(t) * s) % T] = .35 + .5 * g.random()
            h -= scratch * .5
        if name.startswith(('poly', 'fde', 'rubber', 'grey')): h = soft(120) * 1.1 + fine * .3
        if name == 'knurl': h = 2.2 * np.maximum(abs((x + y) % 12 - 6), abs((x - y) % 12 - 6)) / 6; tone = tone * (.7 + .25 * h)
        if name == 'web': h = 1.6 * (abs(y % 8 - 4) / 4 + .5 * ((x // 6 + y // 8) % 2)); tone = tone * (.75 + .2 * h) * np.where(abs(x - T / 2) > T * .4, .8, 1)
        if name == 'label': rows = (y % 26 > 9) & (y % 26 < 17) & (g.random((T // 26 + 1, T // 5 + 1))[y // 26, x // 5] > .25) & (abs(x - T / 2) < 100); tone = tone * np.where(rows, .2, 1)
        base = np.array(rgb)[None, None] * tone[..., None]; base = base + (.42 - base) * (scratch * .5)[..., None]; dy, dx = [np.roll(h, -1, a) - np.roll(h, 1, a) for a in (0, 1)]; v = np.dstack([-dx * .6, -dy * .6, np.ones_like(h)]); v /= np.linalg.norm(v, axis=2, keepdims=True); box = np.s_[k // 4 * T:(k // 4 + 1) * T, k % 4 * T:(k % 4 + 1) * T]
        c[box] = base; n[box] = v * .5 + .5 if name not in ('glass', 'dish') else (.5, .5, 1); r[box] = np.dstack([np.ones((T, T)), np.clip(rough + .16 * (cloud - .5) - .1 * scratch, .03, 1), np.full((T, T), metal)])
    m = dressed('kit', c, n, r); m.name = 'kit'; return m
class Kit:
    def __init__(k): k.b = bmesh.new(); k.uv = k.b.loops.layers.uv.new('UVMap'); k.edge = k.b.faces.layers.int.new('tile')
    def add(k, solid, tile, bevel=0, flat=None):
        """Bevels a piece, rubs its edges and lays its paint. `flat(vertex)` gives the place on the paint, in units; without it each face lies flat on it."""
        bmesh.ops.recalc_face_normals(solid, faces=solid.faces); worn = tile + '_w' if tile + '_w' in PAINT else tile; rubbed = set()
        if bevel: rubbed = set(bmesh.ops.bevel(solid, geom=[e for e in solid.edges if len(e.link_faces) == 2 and e.calc_face_angle() > .6], offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)['faces'])
        solid.normal_update(); new = {v: k.b.verts.new(v.co) for v in solid.verts}; mid = sum((v.co for v in solid.verts), Vector()) / len(solid.verts); spot = random.Random(len(k.b.verts)); at = []
        for f in solid.faces:
            try: g = k.b.faces.new([new[v] for v in f.verts])
            except ValueError: continue
            i = PAINT.index(worn if f in rubbed else tile); g[k.edge] = i; g.smooth = True; a = [abs(v) for v in f.normal]; u, w = {0: (2, 1), 1: (0, 2), 2: (0, 1)}[a.index(max(a))]
            at.append((g, i, [flat(v.co) if flat else (v.co[u] - mid[u], v.co[w] - mid[w]) for v in f.verts]))
        p = np.array([q for _, _, v in at for q in v]); low, big = p.min(0), p.max(0) - p.min(0); s = np.minimum(1, SPAN * .94 / np.maximum(big, 1e-6)); room = SPAN * .97 - big * s; off = SPAN * .015 + room * (spot.random(), spot.random())
        for g, i, v in at:
            for l, q in zip(g.loops, v): a = ((np.array(q) - low) * s + off) / SPAN; l[k.uv].uv = ((i % 4 + a[0]) / 4, (i // 4 + a[1]) / 4)
        solid.free(); return k
    def box(k, x, y, z, w, h, d, tile='black', r=.002, roll=0):
        b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(roll), 4, 'Z') @ Matrix.Diagonal((w, h, d, 1))); return k.add(b, tile, r)
    def plate(k, outline, width, x=0, tile='black', r=.0015): return k.add(bar(outline, width, x, 0), tile, r)
    def turn(k, profile, x=0, y=0, z=0, tile='black', sides=28, axis='Z', open=False):
        """Turned round an axis through (x, y, z) from (place along it, radius) pairs."""
        b = bmesh.new(); rows = [[b.verts.new((r * math.cos(i * math.tau / sides), r * math.sin(i * math.tau / sides), a)) for i in range(sides)] for a, r in profile]
        for p, q in zip(rows, rows[1:] + rows[:1] * open):
            for i in range(sides): b.faces.new((p[i], p[(i + 1) % sides], q[(i + 1) % sides], q[i]))
        if not open: b.faces.new(rows[0]); b.faces.new(rows[-1])
        m = Matrix.Translation((x, y, z)) @ {'Z': Matrix(), 'X': Matrix.Rotation(math.pi / 2, 4, 'Y'), 'Y': Matrix.Rotation(-math.pi / 2, 4, 'X')}[axis]; b.transform(m); back = m.inverted(); big = max(r for _, r in profile)
        return k.add(b, tile, flat=lambda v: (abs(math.atan2((back @ v).y, (back @ v).x)) * big, (back @ v).z + .5 * (back @ v).xy.length))
    def pin(k, a, b, r, x=0, y=0, z=0, axis='X', tile='black', sides=20): c = min(.0015, r * .2); return k.turn([(a, r - c), (a + c, r), (b - c, r), (b, r - c)], x, y, z, tile, sides, axis)
    def screw(k, x, y, z, r=.006, axis='X', out=1, tile='steel'): s = r * .5 * out; return k.turn([(0, r), (s * .8, r), (s, r * .8), (s, r * .5), (s * .3, r * .45)], x, y, z, tile, 12, axis)
    def wire(k, points, r=.003, tile='rubber', sides=8, step=7):
        p = smooth(points, step); b = bmesh.new(); rows = []; run = 0
        for i, q in enumerate(p):
            d = (p[min(i + 1, len(p) - 1)] - p[max(i - 1, 0)]).normalized(); u = d.cross(Vector((0, 1, 0)) if abs(d.y) < .9 else Vector((1, 0, 0))).normalized(); w = d.cross(u); rows.append([b.verts.new(q + (u * math.cos(a * math.tau / sides) + w * math.sin(a * math.tau / sides)) * r) for a in range(sides)])
        for m, n in zip(rows, rows[1:]):
            for i in range(sides): b.faces.new((m[i], m[(i + 1) % sides], n[(i + 1) % sides], n[i]))
        b.faces.new(rows[0]); b.faces.new(rows[-1]); return k.add(b, tile)
    def strap(k, points, width=.052, thick=.004, tile='web', step=9):
        """Webbing that stands on edge: its width points up."""
        p = smooth(points, step); far = [0]
        for a, b in zip(p, p[1:]): far.append(far[-1] + (b - a).length)
        for lo in range(0, len(p) - 1, 4):  # in lengths, so that the weave keeps its size
            part = p[lo:lo + 5]; b = bmesh.new(); rows = []; place = {}
            for j, q in enumerate(part):
                i = lo + j; d = (p[min(i + 1, len(p) - 1)] - p[max(i - 1, 0)]).normalized(); out = d.cross(Vector((0, 1, 0))); out = (out if out.length > .2 else Vector((1, 0, 0))).normalized(); up = out.cross(d).normalized(); row = []
                for a, c in ((-1, -1), (1, -1), (1, 1), (-1, 1)): v = b.verts.new(q + up * a * width / 2 + out * c * thick / 2); place[v.co.to_tuple(5)] = (a * width / 2, far[i]); row.append(v)
                rows.append(row)
            for m, n in zip(rows, rows[1:]):
                for i in range(4): b.faces.new((m[i], m[(i + 1) % 4], n[(i + 1) % 4], n[i]))
            k.add(b, tile, flat=lambda v: place[v.to_tuple(5)])
        return k
    def move(k, matrix, since=0): k.b.verts.ensure_lookup_table(); bmesh.ops.transform(k.b, matrix=matrix, verts=k.b.verts[since:]); return k
    def done(k, name):
        k.b.transform(UP); m = bpy.data.meshes.new(name); k.b.to_mesh(m); k.b.free(); m.materials.append(paint()); m.set_sharp_from_angle(angle=.7); o = bpy.data.objects.new(name, m); bpy.context.scene.collection.objects.link(o); pick([o])
        for a, b in (('t', 'TRIANGULATE'), ('n', 'WEIGHTED_NORMAL')): d = o.modifiers.new(a, b); setattr(d, 'keep_sharp', True) if a == 'n' else None; bpy.ops.object.modifier_apply(modifier=a)
        print('KIT', name, len(m.polygons)); return o
def smooth(points, step):
    p = [Vector(v) for v in points]; p = [p[0] * 2 - p[1], *p, p[-1] * 2 - p[-2]]; out = []
    for a, b, c, d in zip(p, p[1:], p[2:], p[3:]):
        for i in range(step): t = i / step; out.append((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * t * t + (b * 3 - a - c * 3 + d) * t ** 3) / 2)
    return out + [p[-2]]
def turned(k, roll, x, y, build):
    """Builds on a rail that looks up and turns it: `build` works with its top at height 0."""
    since = len(k.b.verts); build(); return k.move(Matrix.Translation((x, y, 0)) @ Matrix.Rotation(math.radians(roll), 4, 'Z'), since)

def rail(k, z0, z1, y, x=0, roll=0, tile='black'):
    def build():
        k.plate([(z0, -.022), (z1, -.022), (z1, -.008), (z0, -.008)], .032, tile=tile); n = int((z1 - z0) / .021)
        for i in range(n): z = z0 + (i + .5) * (z1 - z0) / n; b = bmesh.new(); f = b.faces.new([b.verts.new((a, h, z - .0055)) for a, h in ((-.0165, -.009), (.0165, -.009), (.022, -.0045), (.018, 0), (-.018, 0), (-.022, -.0045))]); e = bmesh.ops.extrude_face_region(b, geom=[f]); bmesh.ops.translate(b, verts=[v for v in e['geom'] if isinstance(v, bmesh.types.BMVert)], vec=(0, 0, .011)); k.add(b, tile, .001)
    return turned(k, roll, x, y, build)
def cover(k, z0, z1, y, x=0, roll=0, tile='poly'):
    def build():
        k.box(0, -.001, (z0 + z1) / 2, .048, .012, z1 - z0, tile, .003); n = int((z1 - z0) / .013)
        for i in range(n): k.box(0, .006, z0 + (i + .5) * (z1 - z0) / n, .036, .005, .006, tile, .0015)
    return turned(k, roll, x, y, build)
def laserbox(k, y, z, tile='grey'):
    """A laser and infrared unit across the top rail: two eyes ahead, battery cap, knobs, buttons."""
    k.box(0, y + .003, z + .01, .05, .016, .07, 'black'); k.box(.031, y + .002, z + .01, .012, .014, .034, 'black'); k.screw(.037, y + .002, z + .01, .008)
    k.box(0, y + .027, z + .002, .098, .034, .125, tile, .005); k.box(-.004, y + .046, z + .012, .062, .008, .074, tile, .003); k.box(-.012, y + .0505, z + .02, .026, .004, .03, 'label', .0005)
    for x, r in ((-.032, .0125), (.034, .0125), (.001, .0085)):
        k.turn([(-.078, r), (-.074, r + .0025), (-.056, r + .0025)], x, y + .026, z, 'black'); k.turn([(-.0785, r - .002), (-.077, r - .002)], x, y + .026, z, 'glass' if x else 'steel', 20)
    k.pin(.058, .078, .0155, .031, y + .027, z, 'Z', 'knurl', 24); k.pin(.077, .081, .009, .031, y + .027, z, 'Z', 'black')
    for s in (-1, 1): k.pin(.047, .058, .0095, 0, y + .03, z - .035, 'X', 'knurl') if s > 0 else k.pin(-.058, -.047, .0095, 0, y + .03, z - .035, 'X', 'knurl')
    k.pin(0, .007, .0085, .022, y + .044, z - .03, 'Y', 'rubber'); k.pin(0, .006, .006, -.026, y + .044, z - .034, 'Y', 'steel'); k.box(-.04, y + .044, z + .03, .012, .006, .022, 'rubber', .002)
    for sx in (-1, 1):
        for sz in (-.05, .055): k.screw(sx * .042, y + .044, z + sz, .0045, 'Y')
    return k
def pad(k, x, y, z, roll=0): return turned(k, roll, x, y, lambda: (k.box(0, .004, z, .034, .009, .086, 'rubber', .003), k.box(0, .009, z - .012, .022, .004, .042, 'poly', .0015), [k.box(0, .009, z + .022 + i * .006, .024, .003, .003, 'poly', .0008) for i in range(3)]))
def cable(k, points, clips=()):
    k.wire(points, .0034)
    for x, y, z in clips: k.box(x, y, z, .013, .012, .012, 'poly', .002)
    return k
def sling(k, points):
    k.strap(points); a, b = Vector(points[0]), Vector(points[-1]); p = smooth(points, 9)
    for end, near in ((a, p[2]), (b, p[-3])):
        d = (near - end).normalized(); k.wire([end + Vector((0, .024, 0)), end + d * -.018 + Vector((0, .024, 0)), end + d * -.018 - Vector((0, .024, 0)), end - Vector((0, .024, 0))], .0035, 'steel', step=4); k.box(*(end + d * -.022), .012, .024, .012, 'black')
    for i in (len(p) // 5, len(p) * 4 // 5): k.box(*p[i], .012, .062, .022, 'poly', .003)
    return k
def irons(k, raised, rail, rear, front, line):
    for z in (rear, front):
        k.box(0, rail + .003, z, .052, .013, .052); k.box(0, rail + .012, z + .004, .031, .01, .04); k.pin(-.03, .034, .0075, 0, rail + .003, z + .012, 'X', 'steel'); k.pin(.026, .037, .0095, 0, rail + .003, z + .012, 'X', 'knurl'); k.screw(-.026, rail + .004, z - .012, .005, out=-1)
    r, low = raised, rail + .014; k = r
    k.turn([(-.0035, .0125), (-.0025, .0135), (.0025, .0135), (.0035, .0125), (.0035, .0078), (.001, .0064), (-.0035, .0064)], 0, line, rear, 'black', 32, open=True)
    for x in (-1, 1): k.plate([(rear - .005, low), (rear + .005, low), (rear + .004, line + .006), (rear - .004, line + .006)], .006, x * .0145); k.plate([(front - .011, low), (front + .011, low), (front + .007, line + .013), (front - .003, line + .013)], .004, x * .0175)
    k.box(0, (low + line - .013) / 2, rear, .024, line - .013 - low, .005); k.pin(-.021, .021, .0035, 0, low + .004, rear); k.pin(.018, .026, .008, 0, line - .02, rear, 'X', 'knurl')
    k.box(0, low + .007, front, .036, .018, .014); k.pin(0, line - low - .014, .0026, 0, low + .014, front, 'Y', 'steel', 10); return k
def lamp(k):
    """The weapon light, its bracket towards +X."""
    k.turn([(-.102, .0275), (-.1, .03), (-.07, .03), (-.056, .0225), (-.02, .0215)], tile='black'); k.turn([(-.0995, .0245), (-.099, .0245)], tile='glass'); k.turn([(-.1025, .0275), (-.1025, .0245), (-.0985, .024), (-.0985, .0275)], tile='steel', open=True)
    for i in range(8): k.box(.0295 * math.cos(i * math.tau / 8), .0295 * math.sin(i * math.tau / 8), -.085, .004, .009, .026, 'black', .001, roll=i * 45)
    k.pin(-.022, .052, .0215, axis='Z', tile='knurl', sides=28); k.pin(.05, .085, .0235, axis='Z'); k.pin(.084, .094, .0165, axis='Z', tile='rubber')
    for z in (-.012, .03): k.turn([(-.006, .0245), (.006, .0245)], z=z, tile='black')
    k.box(.028, 0, .009, .018, .022, .05); k.box(.037, 0, .009, .014, .046, .044); k.screw(.03, .02, .009, .006, 'Y'); k.screw(.03, -.02, .009, .006, 'Y', -1); return k
def pointer(k):
    k.box(0, 0, 0, .034, .04, .13, 'grey', .004); k.box(.024, 0, .005, .024, .034, .05)
    for y in (-.009, .01): k.turn([(-.074, .0075), (-.071, .0095), (-.06, .0095)], 0, y, 0, 'black', 20); k.turn([(-.0745, .006), (-.073, .006)], 0, y, 0, 'glass', 16)
    k.pin(.062, .076, .0125, 0, .002, 0, 'Z', 'knurl'); k.box(-.0175, .004, .02, .003, .018, .036, 'label', .0004); k.pin(-.023, -.016, .007, 0, .004, -.03, 'X', 'rubber'); k.screw(.03, .017, .005, .006, 'Y'); return k
def stubby(k):
    k.box(0, .012, 0, .05, .026, .086, 'black', .003); k.pin(-.03, .031, .0065, 0, .012, .025, 'X', 'steel'); k.turn([(0, .0245), (-.012, .0215), (-.05, .02), (-.1, .0215), (-.118, .0245), (-.126, .0225)], 0, .002, .004, 'poly', 24, 'Y')
    for i in range(9): k.turn([(-.0018, .0215), (0, .0232), (.0018, .0215)], 0, -.022 - i * .0095, .004, 'poly', 24, 'Y')
    k.pin(-.132, -.122, .0195, 0, .002, .004, 'Y', 'rubber'); return k
def hider(k, z, y, r=.0185, length=.075):
    """A flash hider whose back end is at z: prongs with slots between them."""
    k.turn([(0, r * .8), (-.004, r), (-.02, r), (-.022, r * .85)], 0, y, z, 'black', 24); k.turn([(-.02, r * .62), (-length, r * .62), (-length, r * .42), (-.02, r * .42)], 0, y, z, 'black', 18, open=True)
    for i in range(6): a = i * math.tau / 6; k.box(r * .82 * math.cos(a), y + r * .82 * math.sin(a), z - .02 - (length - .02) / 2, r * .42, r * .62, length - .02, 'black', .0012, roll=math.degrees(a))
    k.turn([(-length - .001, r * .88), (-length + .002, r), (-length + .009, r), (-length + .009, r * .6), (-length - .001, r * .6)], 0, y, z, 'black', 24, open=True); return k

def m4(*names): s = source('m4a1', .1, (0, .0425, .174)); all_of = {id(o): o for o in s.values()}.values(); keep = [o for o in all_of if o.name.startswith(names)]; [bpy.data.objects.remove(o) for o in list(all_of) if o not in keep]; return keep
def shift(objs, matrix):
    for o in objs: o.data.transform(UP @ matrix @ UP.inverted())
    return objs
def holo():
    o = m4('EOTech', 'Bolt.003')
    for x in o[:]:
        if 'Glass' in x.name and 'Glass.001' not in x.name:
            o.remove(x)
            bpy.data.objects.remove(x)
    return [x for x in o if 'Glass' not in x.name], [x for x in o if 'Glass.001' in x.name]
def magnifier(): return m4('Scope', 'Switch_scope', 'Glass_scope')
def can(): return m4('Suppressor')
def angled(): return m4('Handle')
def aimpoint(k=.3):
    """The AK's sight without its rail and lens caps, on the line of the others: (objects, glass)."""
    s = source('ak', k, (0, .262 - .934 * k, .02 - .78 * k)); keep = [s['accessories_' + c] for c in 'cdefghij']; glass = []
    for o in {id(o): o for o in s.values()}.values():
        if o not in keep: bpy.data.objects.remove(o)
    def lens(f): c, n = game(f.calc_center_median()), game(f.normal); return abs(n.z) > .8 and math.hypot(c.x, c.y - .262) < .0215
    for o in keep:  # its panes are solid discs: they leave the body and become clear
        b = bmesh.new(); b.from_mesh(o.data); b.faces.ensure_lookup_table(); panes = [f for f in b.faces if lens(f)]
        if not panes: b.free(); continue
        print('KIT panes', o.name, sorted({round(game(f.calc_center_median()).z, 3) for f in panes})); n = np.empty(len(o.data.loops) * 3, np.float32); o.data.corner_normals.foreach_get('vector', n); o.data.attributes.new('kept', 'FLOAT_VECTOR', 'CORNER').data.foreach_set('vector', n)
        take = {f.index for f in panes}; b.free(); new = o.copy(); new.data = o.data.copy(); bpy.context.scene.collection.objects.link(new); glass.append(new)
        for mesh, inside in ((o.data, True), (new.data, False)): c = bmesh.new(); c.from_mesh(mesh); c.faces.ensure_lookup_table(); bmesh.ops.delete(c, geom=[f for f in c.faces if (f.index in take) == inside], context='FACES'); c.to_mesh(mesh); c.free(); restore(mesh)
    return keep, glass
def shut(pair):
    """Only the objects of holo() or aimpoint(), for soldiers' guns."""
    for o in pair[1]: bpy.data.objects.remove(o)
    return pair[0]
