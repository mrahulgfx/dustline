"""The Desert Eagle, the M110, the M1014 and the M249 from the models in art/source/guns (tools in arsenal.py and arsenal_kit.py).
Run: blender --background --factory-startup --python native/art/arsenal_heavy.py -- eagle m110 m1014 m249, then textures.py"""
import json, os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from arsenal_kit import *
asked = sys.argv[sys.argv.index('--') + 1:]

NODE['magazine_steel'] = 'Magazine'  # the belt, which is no part of its bag for the hand
def own(s): return {id(o): o for o in s.values()}.values()
def push(objs, *by):
    for o in objs: o.data.transform(UP @ Matrix.Translation(by) @ UP.inverted())
def inside(*boxes): return lambda c, lo, hi: any(all(b[0][i] <= lo[i] and hi[i] <= b[1][i] for i in range(3)) for b in boxes)
def fewer(o, ratio):
    d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = ratio; d.use_collapse_triangulate = True; pick([o]); bpy.ops.object.modifier_apply(modifier='fewer'); return o
def repaint(material, grade=None, clone=()):
    """Changes the artist's pictures before they are baked. `clone` covers a box with what lies beside it: (x0, y0, x1, y1, shift to the right), parts of the picture, y down."""
    p = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); found = []
    for socket in ('Base Color', 'Normal', 'Roughness'):
        todo = [l.from_node for l in p.inputs[socket].links]
        while todo:
            n = todo.pop()
            if n.type == 'TEX_IMAGE': found.append(n.image); break
            todo += [l.from_node for i in n.inputs for l in i.links]
    c, n, r = (pixels(i) for i in found); h, w = c.shape[:2]
    for x0, y0, x1, y1, dx in clone:
        ya, yb, xa, xb, d = int((1 - y1) * h), int((1 - y0) * h), int(x0 * w), int(x1 * w), int(dx * w)
        for a in (c, n, r): a[ya:yb, xa:xb] = a[ya:yb, xa + d:xb + d].copy()
    if grade: c, r[..., 1], r[..., 2] = grade(c, r[..., 1], r[..., 2])
    for i, a in zip(found, (c, n, r)): i.pixels.foreach_set(np.dstack([np.clip(a, 0, 1), np.ones((h, w), np.float32)]).astype(np.float32).ravel())
def slice_(o, axis, at, test):
    """Cuts the faces that pass the test along a plane, so that a colour can end there in a straight line."""
    m = o.data; n = np.empty(len(m.loops) * 3, np.float32); m.corner_normals.foreach_get('vector', n); m.attributes.new('kept', 'FLOAT_VECTOR', 'CORNER').data.foreach_set('vector', n)
    b = bmesh.new(); b.from_mesh(m); f = [f for f in b.faces if test(game(f.calc_center_median()))]; no = Vector((0, 0, 0)); no[axis] = 1; co = no * at
    bmesh.ops.bisect_plane(b, geom=[*f, *{e for x in f for e in x.edges}, *{v for x in f for v in x.verts}], plane_co=UP @ co, plane_no=UP.to_3x3() @ no); bmesh.ops.triangulate(b, faces=[x for x in b.faces if len(x.verts) > 3]); b.to_mesh(m); b.free(); restore(m)
def tint(objs, rgb, test=lambda c: True):
    """Gives faces whose middle passes the test another colour; the artist's wear stays."""
    twins = {}
    for o in objs:
        for f in o.data.polygons:
            if not test(game(f.center)): continue
            m = o.data.materials[f.material_index]
            if m.name.endswith('_tint'): continue
            if m not in twins:
                twins[m] = n = m.copy(); n.name = m.name + '_tint'
                for x in n.node_tree.nodes:
                    if x.type == 'TEX_IMAGE': a = x.image; x.image = a.copy(); x.image.pixels.foreach_set(np.array(a.pixels[:], np.float32))
                def grade(c, r, m, ): g = c.mean(2, keepdims=True); return np.array(rgb) * np.clip(.8 + 1.4 * (g - np.median(g)), .45, 1.35), np.clip(.35 + .6 * r, 0, 1), m * 0
                repaint(n, grade)
            if twins[m].name not in o.data.materials: o.data.materials.append(twins[m])
            f.material_index = o.data.materials.find(twins[m].name)
def boxes(size, *b): return [tuple(v / size for v in x) for x in b]

def eagle():
    hands('p226'); polish_arms(); k = .2177; s = source('eagle', k, (.5745 * k, .104 - 2.82 * k, .227 - 2.063 * k), 180); f = lambda n: next(o for o in own(s) if o.name.startswith(n)); T = 1932
    frame, top = f('DE_BODY_MAIN').data.materials[0], f('DE_TOP_SLIDER').data.materials[0]
    # The grips' emblem goes under more of the same pattern; the frame is satin black, the slide bare dark steel.
    repaint(frame, lambda c, r, m: (calm(c), np.where(m < .3, .5 + .25 * r, .3 + .22 * r), np.where(m < .3, 0, 1)), boxes(T, (46, 1690, 204, 1850, 164), (450, 1688, 608, 1848, -167)))
    repaint(top, lambda c, r, m: (calm(c), .3 + .3 * r, m))
    small = f('DE_TOP_PARTSA'); slide = [f('DE_TOP_SLIDER'), small]; front = cut(small, lambda c, lo, hi: hi.z < -.25); hammer = cut(small, lambda c, lo, hi: hi.z > .18 and abs(c.x) < .01 and c.z > .16)
    mag = f('DE_BODY_CLIP_Low.001'); round_ = f('DE_BODY_CLIP_Low.003'); lo, hi = corners(round_); a, b = corners(mag); push([round_], *-(Vector(lo) + Vector(hi)) / 2)
    # One round lies ready between the lips, its point ahead and a little up.
    round_.data.transform(UP @ Matrix.Translation((float(a[0] + b[0]) / 2, float(b[1]) - .003, .083)) @ Matrix.Rotation(-math.pi / 2 + .12, 4, 'X') @ UP.inverted()); fewer(round_, .16)
    body = [f(n) for n in ('DE_BODY_MAIN', 'DE_BODY_GRIP_', 'DE_BODY_GRIP2', 'DE_BODY_PARTSA', 'DE_BODY_PARTSB', 'DE_TOP_BARREL')] + [front, hammer]
    for o in [o for o in own(s) if o not in (*body, *slide, mag, round_)]: bpy.data.objects.remove(o)
    # The two sets of pictures lie a whole width apart, or the packing takes them for one.
    for o in [body[5], front, hammer, *slide]:
        for l in o.data.uv_layers.active.uv: l.vector.x += 2
    blank = {frame.name: boxes(T, (636, 895, 698, 1220), (1035, 885, 1098, 1165)), top.name: boxes(T, (1370, 225, 1440, 608), (1073, 1003, 1145, 1330), (758, 968, 838, 1048), (90, 1260, 170, 1340))}
    finish('eagle', {'body': body, 'slide': slide, 'magazine': [mag, round_]}, (0, .104, -.342), who='p226', blank=blank, tris=10500, relief=1.15, small=1, lossless=True)
def stuff(name, rgb, rough, metal=0, grain=.05, weave=0):
    """A paint of our own: colour with fine grain and larger stains, and the threads of cloth when `weave` is their number across the picture."""
    r = np.random.default_rng(sum(map(ord, name))); n = 256; y, x = np.mgrid[0:n, 0:n] / n * math.tau
    fine = r.normal(size=(n, n)); big = sum(np.sin(a * x + r.uniform(0, 7)) * np.sin(b * y + r.uniform(0, 7)) / 2 for a, b in ((1, 2), (2, 1), (3, 3), (5, 2), (2, 5))) / 2
    high = fine * .25 + (np.sin(x * weave) * np.cos(y * weave) if weave else 0); dy, dx = (np.roll(high, -1, i) - np.roll(high, 1, i) for i in (0, 1)); k = .1 if weave else .05
    c = np.array(rgb, np.float32) * (1 + grain * (fine + 2 * big + (high if weave else 0)))[..., None]
    m = bpy.data.materials.new(name); m.use_nodes = True; t, l = m.node_tree.nodes, m.node_tree.links; p = t['Principled BSDF']
    for key, a in (('Base Color', c), ('Normal', np.dstack([.5 - dx * k, .5 - dy * k, np.ones((n, n))])), ('Roughness', np.dstack([np.ones((n, n)), np.clip(rough + .05 * fine + .07 * big, 0, 1), np.full((n, n), metal)]))):
        i = t.new('ShaderNodeTexImage'); i.image = image(name + key, a, key == 'Base Color'); l.new(i.outputs[0], p.inputs[key])
    return m
def m249():
    hands(); polish_arms(); k = 2.083; at = (.1925 * k, .18 - .2975 * k, .008); s = source('m249', k, at, -90); o = [x for x in own(s) if 'mod_2' in x.name] or list(own(s)); print('PARTS', [x.name for x in o])
    for x in [x for x in own(s) if x not in o]: bpy.data.objects.remove(x)
    [fewer(x, .74) for x in o]; old = lambda v: Vector(((v[2] - at[2]) / k, (v[0] - at[0]) / k, (v[1] - at[1]) / k))  # where a point lay in the artist's file, x to the back and y to the right
    def take(test):
        def was(c, lo, hi): a, b = old(lo), old(hi); return test(Vector(map(min, a, b)), Vector(map(max, a, b)))
        got = [cut(x, was) for x in o]; full = [g for g in got if len(g.data.polygons)]
        for g in got: len(g.data.polygons) or bpy.data.objects.remove(g)
        return full
    within = lambda *b: lambda lo, hi: all(b[i] <= lo[i] and hi[i] <= b[i + 3] for i in range(3))
    # Its own sight, the suppressor, the hard box, the front sight and the coils inside the stock go.
    for test in (lambda lo, hi: lo.x > .01 and hi.x < .12 and hi.z > .345 and lo.z > .328, lambda lo, hi: lo.x < -.48, within(-.01, -.3, .09, .07, -.1, .25), lambda lo, hi: hi.x < -.29 and hi.z > .34, lambda lo, hi: hi.x - lo.x < .0026 and .28 < lo.x < .36 and .24 < lo.z and hi.z < .262):
        for x in take(test): bpy.data.objects.remove(x)
    move = lambda objs, m: [x.data.transform(UP @ m @ UP.inverted()) for x in objs]; point = lambda x, y, z: Vector((y * k + at[0], z * k + at[1], x * k + at[2]))
    slide = take(within(-.016, -.202, .277, .08, -.12, .307))
    # The legs fold back under the handguard, pushed together.
    legs = take(lambda lo, hi: lo.z < .01 and lo.x < -.23 and lo.y < -.3) + take(lambda lo, hi: lo.z < .01 and lo.x < -.23); hinge = point(-.264, -.195, .222)
    for leg in legs:
        c = [game(v.co) - hinge for v in leg.data.vertices]; foot = max(c, key=lambda v: v.length); way = Vector((foot.x, foot.y, 0)); end = way.length; way.normalize(); aim = Vector((math.copysign(.12, way.x), -.02, 1)).normalized(); turn = way.rotation_difference(aim).to_matrix()
        for v, p in zip(leg.data.vertices, c):
            t = p.dot(way); gone = max(0, min(t, end - .06) - .05) * (1 - .07 / (end - .11)); v.co = UP @ (hinge + Vector((math.copysign(.03, way.x), 0, 0)) + turn @ (p - way * gone - Vector((math.copysign(.03, way.x), 0, 0))))
        leg.data.normals_split_custom_set([(0, 0, 0)] * len(leg.data.loops))
    # The carrying handle lies flat to the right, the stock is pushed in a little.
    handle = take(within(-.126, -.17, .318, -.03, -.12, .39)); pin = point(-.05, -.165, .327); move(handle, Matrix.Translation(pin) @ Matrix.Rotation(-math.radians(62), 4, 'Z') @ Matrix.Translation(-pin)); stock = take(lambda lo, hi: lo.x > .342); push(stock, 0, 0, -.07)
    for x in take(lambda lo, hi: lo.x > .115 and lo.z > .3255 and hi.z > .3415): bpy.data.objects.remove(x)
    fde = (.32, .30, .255); near = lambda c: -.6 < c.z < 0 and c.y < .24
    for x in o: slice_(x, 1, .014, lambda c: c.z > .25 and c.y < .08); slice_(x, 2, .272, lambda c: c.z > .2 and c.y < .05); slice_(x, 1, .171, near); slice_(x, 2, -.056, near); slice_(x, 2, -.507, near)
    tint(o, fde, lambda c: (c.z > .272 and c.y < .014) or (-.507 < c.z < -.056 and c.y < .171)); tint(stock + take(within(-.16, -.22, .1, -.09, -.17, .2005)), fde, lambda c: c.z > .7 or c.z < 0)
    cloth = stuff('cloth', (.42, .36, .25), .95, 0, .07, 60)
    # The bag hangs where the box was; the cloth sags between its seams.
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); bmesh.ops.subdivide_edges(b, edges=b.edges[:], cuts=9, use_grid_fill=True); mid, size = Vector((-.025, -.115, .068)), Vector((.2, .235, .135))
    for v in b.verts:
        p = v.co * 2; q = p.copy()
        for i in range(3): j, l = (i + 1) % 3, (i + 2) % 3; q[i] = p[i] * math.sqrt(max(0, 1 - (p[j] ** 10 + p[l] ** 10) * .07)) * (1 + .05 * (1 - p[j] ** 2) * (1 - p[l] ** 2))
        fold = .004 * math.sin(p.x * 5 + 3 * math.sin(p.y * 2.3)) * (1 - p.y * .4) + .003 * math.sin(p.y * 9 + p.x * 2); v.co = mid + Vector((q[i] * size[i] / 2 for i in range(3))) + Vector((0, 0, fold * math.copysign(1, p.z) * (abs(p.z) > .9)))
    bag, m = shape('bag', b, cloth, (0, 0, 1, 1), .16), Kit()
    for side in (-1, 1):
        for y in (-.075, -.115, -.155, -.195): m.box(-.025, y, .068 + side * .072, .176, .022, .009, 'web', .001)
        for x in (-.09, -.025, .04): m.box(x, -.115, .068 + side * .0735, .024, .2, .009, 'web', .001); m.box(x, -.035, .068 + side * .078, .034, .03, .01, 'poly', .002)
        for y in (-.09, -.16): m.box(-.025 + side * .101, y, .068, .008, .024, .11, 'web', .001)
    m.box(-.025, .004, .068, .19, .014, .132, 'poly', .004); m.box(-.012, .02, .068, .09, .03, .06, 'poly', .003)
    # The belt climbs out of the bag into the feed tray.
    way = [Vector((*p, .06)) for p in ((-.125, 0), (-.134, .033), (-.13, .066), (-.115, .096), (-.098, .122), (-.082, .148), (-.068, .174))]
    for p, q in zip(way, way[1:] + [way[-1] * 2 - way[-2]]): m.turn([(-.02, .001), (-.008, .0045), (.014, .0062), (.017, .0066), (.026, .0097), (.103, .0098), (.105, .0085)], p.x, p.y, 0, 'brass', 14); m.box((p.x + q.x) / 2, (p.y + q.y) / 2, .068, .021, .021, .024, 'black', .004)
    k, r = Kit(), Kit(); irons(k, r, .262, .235, -.632, .333); k.box(0, .251, -.632, .034, .018, .045)
    cover(k, -.12, -.06, .068, 0, 180)
    kit, leaves, m = k.done('kit'), r.done('leaves'), m.done('steel_belt')
    optic, glass = holo(); [bpy.data.objects.remove(x) for x in glass]; shift(optic, Matrix.Translation((0, .071, .16)))
    finish('m249', {'body': [*o, *legs, *handle, *stock, kit], 'slide': slide, 'magazine': [bag], 'magazine_steel': [m], 'sight': [leaves]}, (0, .18, -.7143), tone=lambda c, r, m: (calm(np.clip(c * 1.5 + .012, 0, 1), .4, .4), np.clip(r * 1.06, .34, .92), m), tris=14500, far=[leaves], also=optic, weight={bag: .6} | {x: .45 for x in optic}, relief=1.15, small=1, lossless=True)
def reflex(k, y=0, z=0):
    """A small open red dot whose foot stands at height y; one looks through it .035 higher."""
    k.box(0, y + .006, z, .06, .013, .096, 'black', .003); k.box(0, y + .015, z + .026, .05, .009, .036, 'black', .003); k.box(0, y + .02, z + .03, .014, .004, .012, 'glass', .001)
    for x in (-1, 1): k.plate([(z - .047, y + .008), (z - .008, y + .008), (z - .02, y + .034), (z - .024, y + .06), (z - .044, y + .06)], .007, x * .0275); k.pin(0, .004, .0075, x * .031 - .002, y + .02, z + .018, 'X', 'rubber', 14); k.screw(x * .02, y + .0125, z + .001, .005, 'Y')
    k.box(0, y + .0585, z - .034, .06, .006, .022, 'black', .002); return k
def shell(k, x, y, z, up=True, hull=None):
    """A shotgun shell: its brass goes into `k`, the plastic into `hull`."""
    a = 'Y' if up else 'Z'; s = -1 if up else 1; k.turn([(s * (c + .046), r) for c, r in ((.021, .0195), (.0205, .0235), (.0165, .0235), (.0165, .0215), (-.014, .0215), (-.015, .02))], x, y, z, 'brass', 18, a); (hull or k).turn([(s * (c + .046), r) for c, r in ((-.0135, .0208), (-.108, .0208), (-.113, .0185), (-.111, .008))], x, y, z, 'poly', 18, a)
def m1014():
    hands(); polish_arms(); s = source('m1014'); o = join(list(own(s)), 'all'); k = .568; q = next(n for n in json.load(open(os.path.join(GUNS, 'm1014', 'scene.gltf')))['nodes'] if n.get('name') == 'Sketchfab_model')['matrix']; top = UP @ Matrix([q[i::4] for i in range(4)]) @ UP.inverted()
    # The artist's gun lies askew: straightened, muzzle ahead, trigger where the others have theirs.
    o.data.transform(UP @ Matrix.Translation((0, .02, -.085)) @ Matrix(((0, 0, -k, 0), (0, -k, 0, 0), (-k, 0, 0, 0), (0, 0, 0, 1))) @ top.inverted()); lo, hi = corners(o); print('PLACED', lo, hi)
    at = lambda a, b, y=-9, top=9: lambda c, lo, hi: a <= lo.z and hi.z <= b and y <= lo.y and hi.y <= top
    rear = cut(o, at(.1, .24, .17)); front = cut(o, lambda c, lo, hi: hi.z < -1 and lo.y > .164); stock = cut(o, lambda c, lo, hi: lo.z > .5); push([stock], 0, .028, -.1); bolt = cut(o, lambda c, lo, hi: (lo.x > 0 and -.17 < lo.z and hi.z < .04 and lo.y > .115 and hi.y < .172 and hi.z - lo.z > .02))
    grade = lambda c, r, m: (lambda g, w: (np.clip(np.where(w, .2 + .55 * (g - np.median(g[w])), .15 + 1.1 * (g - np.median(g[~w]))), .11, .5) * np.array((.98, 1, 1.03)), np.where(w[..., 0], np.clip(.36 + .35 * r, .36, .7), np.clip(r, .55, .85)), np.where(w[..., 0], .75, 0)))(c.mean(2, keepdims=True), m[..., None] > .5)
    repaint(o.data.materials[0], grade, boxes(1932)); tan = (.36, .335, .28); tint([o], tan, lambda c: (-.6 < c.z < -.175 and c.y < .152) or (c.z > .235 and c.y < .15)); tint([stock], tan)
    k, red, m, hull = Kit(), Kit(), Kit(), Kit()
    # Rail above receiver, handguard and barrel, two clamps on the magazine tube, a light's rail in front.
    rail(k, -.6, -.19, .202); [k.box(0, .18, z, .034, .014, .03) for z in (-.57, -.4, -.24)]; cover(k, -.43, -.2, .202)
    for z in (-.66, -.86): k.turn([(-.012, .0335), (.012, .0335)], 0, .0875, z, 'black', 26); k.box(0, .12, z, .024, .03, .022); k.turn([(-.012, .031), (.012, .031)], 0, .151, z, 'black', 26); k.screw(.03, .118, z, .007)
    for x in (-1, 1): rail(k, -.74, -.62, .0875, x * .052, -x * 90)
    # Six shells ready on the left of the receiver.
    k.box(-.034, .093, -.005, .006, .09, .295, 'poly', .002); k.box(-.0585, .064, -.005, .004, .026, .292, 'poly', .0015); k.box(-.0585, .118, -.005, .004, .018, .292, 'poly', .0015)
    for i in range(7): k.box(-.046, .064, -.151 + i * .0487, .026, .026, .004, 'poly', .001)
    for z in (-.14, .13): k.screw(-.037, .131, z, .006, out=-1)
    for i in range(6): shell(k, -.0585 + .0005, .137 - .046 - .046, -.127 + i * .0487, True, red)
    k.turn([(0, .029), (-.006, .031), (-.03, .031), (-.034, .028)], 0, .089, -1.1, 'knurl', 26)
    shell(m, 0, .083, -.03, False, hull); red, hull, m, k = red.done('red'), hull.done('hull'), m.done('brass'), k.done('kit'); tint([red, hull], (.42, .07, .05))
    names = {m.name.split('.')[0] for x in (o, stock, front, rear, bolt) for m in x.data.materials}; dot = shut(aimpoint()); shift(dot, Matrix.Translation((0, .011, .02)))
    finish('m1014', {'body': [o, stock, front, k, red], 'slide': [bolt], 'magazine': [hull, m], 'sight': [rear]}, (0, .151, -1.143), tris=14500, also=dot, far=[rear], weight={x: .4 for x in dot}, blank={m: boxes(1932, (1055, 1565, 1095, 1725), (56, 1115, 88, 1315), (1300, 46, 1324, 124), (1258, 714, 1280, 854), (127, 1421, 145, 1469), (605, 1291, 654, 1334), (1296, 286, 1329, 339)) for m in names}, relief=1.18, small=1, lossless=True)
WEAR = {'material': ((.43, .365, .285), .55, .25, 1), 'fde_pol': ((.5, .425, .325), .68, 0, .3), 'h-190': ((.17, .173, .18), .46, .55, .6), 'polymer': ((.15, .15, .155), .66, 0, .3), 'stell': ((.42, .42, .43), .36, 1, .4), 'brass': ((.6, .46, .22), .35, 1, 0), 'copper': ((.55, .3, .18), .38, 1, 0)}
def weather(objs, size=2048):
    """Paints plain parts: rubbed edges, dirt in the corners, grain and scratches, all baked into one set of pictures. WEAR holds colour, roughness, metal and how much the edges are rubbed."""
    o = join(objs, 'weathered'); sc = bpy.context.scene; pick([o])
    for l in list(o.data.uv_layers): o.data.uv_layers.remove(l)
    o.data.uv_layers.new(name='UVMap'); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=1.1, island_margin=.0015); bpy.ops.object.mode_set(mode='OBJECT'); hide = {x: x.hide_render for x in bpy.data.objects}
    for x in hide: x.hide_render = x != o
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = False; sc.render.bake.margin = 6; made = {}; mats = [m for m in o.data.materials]; tuned = []
    for m in mats:
        rgb, rough, metal, rub = WEAR[m.name.split('.')[0]]; m.use_nodes = True; t, l = m.node_tree.nodes, m.node_tree.links; t.clear(); out = t.new('ShaderNodeOutputMaterial'); p = t.new('ShaderNodeBsdfPrincipled'); e = t.new('ShaderNodeEmission')
        def node(kind, **k):
            n = t.new('ShaderNode' + kind)
            for a, v in k.items(): setattr(n, a, v)
            return n
        def math_(op, a, b=0., c=0.):
            n = node('Math', operation=op, use_clamp=op == 'MULTIPLY_ADD')
            for i, v in enumerate((a, b, c)):
                if isinstance(v, (int, float)): n.inputs[i].default_value = v
                else: l.new(v, n.inputs[i])
            return n.outputs[0]
        place = node('TexCoord').outputs['Object']
        def noise(scale, detail=4, stretch=None):
            n = node('TexNoise'); n.inputs['Scale'].default_value = scale; n.inputs['Detail'].default_value = detail; v = place
            if stretch: q = node('Mapping'); q.inputs['Scale'].default_value = stretch; q.inputs['Rotation'].default_value = (.4, .5, .3); l.new(place, q.inputs[0]); v = q.outputs[0]
            l.new(v, n.inputs['Vector']); return n.outputs['Fac']
        bent = node('Bevel', samples=6); bent.inputs[0].default_value = .0042; g = node('NewGeometry'); d = node('VectorMath', operation='DOT_PRODUCT'); l.new(bent.outputs[0], d.inputs[0]); l.new(g.outputs['Normal'], d.inputs[1]); ao = node('AmbientOcclusion', samples=8); ao.inputs['Distance'].default_value = .035
        convex = node('AmbientOcclusion', samples=8, inside=True); convex.inputs['Distance'].default_value = .012
        edge = math_('MULTIPLY', math_('MULTIPLY_ADD', math_('SUBTRACT', 1., d.outputs['Value']), 9., -.12), math_('MULTIPLY_ADD', math_('ADD', noise(28), math_('MULTIPLY', noise(120), .4)), 3.2, -1.75)); edge = math_('MULTIPLY', edge, rub)
        lines = math_('MULTIPLY', math_('MULTIPLY_ADD', noise(30, 2, (1, 9, .35)), 14., -9.7), .35 * min(1, rub * 1.6)); worn = math_('MAXIMUM', edge, lines); dirt = math_('MULTIPLY_ADD', ao.outputs['AO'], .95, .1); cloud = math_('MULTIPLY_ADD', noise(7), .8, .6); grain = math_('MULTIPLY_ADD', noise(420, 2), .3, .85)
        base = node('Mix', data_type='RGBA'); base.inputs['A'].default_value = (*[c ** 2.2 for c in rgb], 1); bare = tuple(min(1, c * f) ** 2.2 for c, f in zip(rgb, (1.35, 1.35, 1.35))) if metal < .1 else (.27, .265, .26); base.inputs['B'].default_value = (*bare, 1); l.new(worn, base.inputs['Factor'])
        shade = node('Mix', data_type='RGBA', blend_type='MULTIPLY'); shade.inputs['Factor'].default_value = 1; l.new(base.outputs['Result'], shade.inputs['A']); both = math_('MULTIPLY', math_('MULTIPLY', dirt, cloud), grain); comb = node('CombineColor'); [l.new(both, comb.inputs[i]) for i in range(3)]; l.new(comb.outputs[0], shade.inputs['B'])
        r = math_('ADD', math_('MULTIPLY_ADD', worn, -.16, rough), math_('MULTIPLY_ADD', noise(16), .3, -.15)); mt = math_('MULTIPLY_ADD', worn, .75 if metal > .1 else 0., metal); orm = node('CombineColor'); l.new(math_('MULTIPLY_ADD', ao.outputs['AO'], .52, .48), orm.inputs[0]); l.new(r, orm.inputs[1]); l.new(mt, orm.inputs[2])
        bump = node('Bump'); bump.inputs['Strength'].default_value = .16; bump.inputs['Distance'].default_value = .002; l.new(noise(260, 3), bump.inputs['Height']); l.new(bent.outputs[0], bump.inputs['Normal']); l.new(bump.outputs[0], p.inputs['Normal']); target = node('TexImage'); t.active = target; tuned.append((l, out, p, e, shade.outputs['Result'], orm.outputs[0], target))
    for key in ('c', 'r', 'n'):
        i = bpy.data.images.new('w' + key, size, size, float_buffer=key != 'c'); i.colorspace_settings.name = 'sRGB' if key == 'c' else 'Non-Color'; made[key] = i
        for l, out, p, e, c, r, target in tuned: target.image = i; l.new(e.outputs[0] if key != 'n' else p.outputs[0], out.inputs[0]); key != 'n' and l.new(c if key == 'c' else r, e.inputs[0])
        pick([o]); bpy.ops.object.bake(type='NORMAL' if key == 'n' else 'EMIT', margin=6)
    m = dressed('weathered', pixels(made['c']), pixels(made['n']), pixels(made['r'])); o.data.materials.clear(); o.data.materials.append(m); o.data.polygons.foreach_set('material_index', [0] * len(o.data.polygons))
    for x, v in hide.items():
        try: x.hide_render = v
        except ReferenceError: pass
    return o
def m110():
    hands(); polish_arms(); k = .203; s = source('m110', k, (0, .118 - .256 * k, 5.538 * k - 1.165), 90); f = {int(o.name.split('_')[1]): o for o in own(s)}; [print('PART', n, *(tuple(round(float(x), 3) for x in c) for c in corners(f[n]))) for n in sorted(f)]
    push([f[n] for n in (10, 11, 12)], 0, .0812, .215); push([f[55], f[52]], 0, 0, -.05); sight = cut(f[39], lambda c, lo, hi: hi.y > .2 and hi.y - lo.y < .12)
    for o in (sight, *(f.pop(n) for n in (4, 5, 7, 14, 16, 35))): bpy.data.objects.remove(o)
    slide, mag, rounds = [f.pop(29)], [f.pop(10)], [f.pop(11), f.pop(12)]; body = list(f.values())
    # Each part lies in the pictures as one of its own, so they are painted together and taken apart again.
    marks = {}
    for n, group in enumerate((body, slide, mag + rounds)):
        for o in group: o.data.attributes.new('group', 'INT', 'FACE').data.foreach_set('value', [n] * len(o.data.polygons))
    whole = weather(body + slide + mag + rounds); parts = []
    for n in range(3):
        c = whole.copy(); c.data = whole.data.copy(); bpy.context.scene.collection.objects.link(c); b = bmesh.new(); b.from_mesh(c.data); g = b.faces.layers.int['group']; bmesh.ops.delete(b, geom=[x for x in b.faces if x[g] != n], context='FACES'); b.to_mesh(c.data); b.free(); parts.append(c)
    bpy.data.objects.remove(whole); k = Kit(); y = .262
    # The scope: bell, tube, turrets, eyepiece, caps flipped open, on a one-piece mount.
    k.turn([(-.215, .054), (-.21, .0565), (-.13, .0565), (-.085, .036), (.075, .036), (.09, .0365), (.165, .036), (.18, .046), (.2, .0475), (.285, .0475), (.292, .045)], 0, y, 0, 'black', 40); k.turn([(-.2145, .054), (-.2135, .054)], 0, y, 0, 'glass', 32); k.turn([(.2895, .0465), (.291, .0465)], 0, y, 0, 'glass', 32); k.pin(.205, .235, .0495, 0, y, 0, 'Z', 'knurl', 40)
    k.turn([(-.03, .037), (.03, .037)], 0, y, .03, 'black', 36); k.pin(.03, .05, .023, 0, y, .03, 'Y', 'black', 28); k.pin(.05, .078, .0255, 0, y, .03, 'Y', 'knurl', 32); k.pin(.078, .082, .02, 0, y, .03, 'Y', 'black', 28); k.pin(.03, .047, .022, 0, y, .03, 'X', 'black', 28); k.pin(.047, .07, .024, 0, y, .03, 'X', 'knurl', 32); k.pin(-.062, -.03, .0245, 0, y, .03, 'X', 'knurl', 32)
    for z, r in ((-.222, .058), (.3, .049)): k.turn([(-.006, r), (.008, r), (.008, r - .004), (-.006, r - .004)], 0, y, z, 'rubber', 36, open=True); k.box(0, y + r + .002, z, .022, .01, .016, 'poly', .002)
    k.turn([(-.004, .05), (-.003, .054), (.004, .054), (.005, .05)], 0, y + .058 + .053, -.226, 'poly', 32)
    k.box(0, .196, .035, .05, .026, .22, 'black', .004); k.box(0, .183, .035, .06, .012, .2)
    for z in (-.055, .115): k.turn([(-.016, .0425), (.016, .0425)], 0, y, z, 'black', 32); k.box(0, .216, z, .05, .03, .032); [k.box(x * .046, y, z, .014, .02, .032) for x in (-1, 1)]; [k.screw(x * .046, y + .01, z + d, .005, 'Y') for x in (-1, 1) for d in (-.008, .008)]; k.pin(.028, .042, .01, 0, .184, z, 'X', 'steel')
    # The second sight, tilted to the right for what comes close.
    n = len(k.b.verts); reflex(k, .058, 0); k.box(0, .05, 0, .034, .016, .07); k.move(Matrix.Translation((0, .19, -.3)) @ Matrix.Rotation(-math.radians(45), 4, 'Z'), n); k.box(.012, .19, -.3, .056, .024, .06)
    # The bipod folded forward under the rail, covers on the free rails.
    k.box(0, .05, -.6, .05, .03, .07, 'black', .003); k.pin(-.044, .044, .013, 0, .038, -.625, 'X', 'black'); k.pin(-.048, .048, .007, 0, .038, -.625, 'X', 'steel')
    for x in (-1, 1): k.pin(-.8, -.62, .0105, x * .034, .036, 0, 'Z', 'black'); k.pin(-.812, -.79, .0135, x * .034, .036, 0, 'Z', 'knurl'); k.pin(-.9, -.8, .0075, x * .034, .036, 0, 'Z', 'steel'); k.pin(-.925, -.895, .0125, x * .034, .036, 0, 'Z', 'rubber'); k.pin(-.74, -.7, .0128, x * .034, .036, 0, 'Z', 'fde')
    can_ = can(); lo, hi = corners(can_[0]); lo, hi = Vector(lo), Vector(hi); r = (hi.y - lo.y) / 2; shift(can_, Matrix.Translation((0, .118, -.77)) @ Matrix.Diagonal((.043 / r, .043 / r, .4 / (hi.z - lo.z), 1)) @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -hi.z)))
    for x in (-1, 1): cover(k, -.5, -.13, .118, x * .057, -x * 90, 'fde')
    cover(k, -.5, -.13, .061, 0, 180, 'fde'); k.box(0, .172, .7, .056, .036, .19, 'fde', .009); k.box(0, .14, .7, .077, .05, .15, 'web', .004); laserbox(k, .181, -.51, 'fde')
    from_m4 = lambda c, r, m: (np.clip(calm(c) * .6 + .1, 0, 1), np.clip(r, .45, 1), m * .6); kit = k.done('kit'); names = {x.name.split('.')[0] for o in can_ for x in o.data.materials}
    finish('m110', {'body': [parts[0], kit, *can_], 'slide': [parts[1]], 'magazine': [parts[2]]}, (0, .118, -1.17), tone={n: from_m4 for n in names}, weight={parts[0]: 1.2, kit: .9}, tris=14500, relief=1.15, small=1, lossless=True)
def p226():
    """The artist's pistol stays; its barrel gets a thread for the suppressor, arms and atlas get fixed AO + lossless PBR."""
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', 'fp_p226.blend')); polish_arms(); find = bpy.data.objects.get; print('HAS', [o.name for o in bpy.data.objects if o.type == 'MESH'])
    # Fix gun_atlas broken 0.1-median AO-Image_10 and refine matte slide/polymer roughness
    if gm := bpy.data.materials.get('gun_atlas'):
        if aoi := bpy.data.images.get('AO-Image_10'):
            a = pixels(aoi); a[..., 0] = np.clip(.58 + .42 * a[..., 0], .58, 1.0)
            aoi.pixels.foreach_set(np.dstack([a, np.ones(a.shape[:2], np.float32)]).astype(np.float32).ravel()); aoi.update(); aoi.pack()
        if mr := bpy.data.images.get('atlas_mr'):
            a = pixels(mr); a[..., 1] = np.clip(a[..., 1] * 1.15 + .06, .34, .88)
            mr.pixels.foreach_set(np.dstack([a, np.ones(a.shape[:2], np.float32)]).astype(np.float32).ravel()); mr.update(); mr.pack()
    k = Kit(); k.pin(-.226, -.18, .0125, 0, .098, 0, 'Z', 'steel', 24); [k.pin(z - .0016, z + .0016, .0142, 0, .098, 0, 'Z', 'steel', 24) for z in (-.224, -.219, -.214, -.209, -.204, -.199)]; k.turn([(-.2265, .007), (-.226, .007)], 0, .098, 0, 'rubber', 20)
    o = k.done('p226_thread'); bake('p226_thread', [o], 512, small=1); up = find('Gun_p226'); o.parent = up; o.matrix_parent_inverse = up.matrix_world.inverted(); s = find('MuzzleSocket'); m = s.matrix_world.copy(); m.translation = UP @ Vector((0, .098, -.2265)); s.matrix_world = m; export('fp_p226', lossless=True)
def compact():
    """The small red dot of the pistols: like every sight it is looked through at .262."""
    fresh(); m = Matrix.Translation((0, .23, 0)) @ Matrix.Scale(.8, 4); k, l = Kit(), Kit(); reflex(k); k.move(m); l.box(0, .04, -.034, .05, .032, .0015, 'glass'); l.move(m); lens = l.done('pane'); fitting('compact', [k.done('compact'), lens], 512, lens=[lens], small=1, lossless=True)
for name in ('eagle', 'm110', 'm1014', 'm249', 'p226', 'compact'):
    if name in asked: globals()[name]()
