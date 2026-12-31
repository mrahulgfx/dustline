"""Models what grows and lies in the new countries: a pine in three levels of detail and two weathered rocks.
Run: blender --background --factory-startup --python native/art/plants.py [-- pine]"""
import bpy, bmesh, math, os, random
from mathutils import Matrix, Vector, noise
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'models')
def linear(c): return [((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 255 / 12.92 for v in (c >> 16, c >> 8 & 255, c & 255)]
def finish(b, name, mat, smooth):
    for f in b.faces: f.smooth = smooth
    mesh = bpy.data.meshes.new(name); b.to_mesh(mesh); b.free(); m = bpy.data.materials.get(mat) or bpy.data.materials.new(mat); m.use_nodes = True; mesh.materials.append(m)
    o = bpy.data.objects.new(name, mesh); bpy.context.scene.collection.objects.link(o); mesh.calc_loop_triangles(); print('PLANT', name, len(mesh.loop_triangles)); return o
def pine(level):
    """A trunk and drooping boughs. Each bough is a bent sheet or two that carry the needles drawn by needles.py. Trees stand 7.5 m tall."""
    if level: return pine_far(level)
    random.seed(4); b = bmesh.new(); uv, tint, H = b.loops.layers.uv.new('UVMap'), b.loops.layers.float_color.new('Color'), 7.5; normals = {}
    def face(points, spots, shades, out):
        vs = [b.verts.new(p) for p in points]; f = b.faces.new(vs)
        for l, s, k, n in zip(f.loops, spots, shades, out): l[uv].uv = s; l[tint] = [k[0]] * 3 + [k[1]]; normals[l.vert] = n
    sides = 9; rows = ((-.4, .24), (.3, .17), (2.5, .125), (5, .07), (7.3, .015)); ring = lambda k, z, r: Vector((r * math.cos(k * math.tau / sides), r * math.sin(k * math.tau / sides), z))
    for (z, r), (y, q) in zip(rows, rows[1:]):
        for k in range(sides):
            p = [ring(k, z, r), ring(k + 1, z, r), ring(k + 1, y, q), ring(k, y, q)]; u = [.77 + .21 * k / sides, .77 + .21 * (k + 1) / sides]
            face(p, [(u[0], z / 3), (u[1], z / 3), (u[1], y / 3), (u[0], y / 3)], [(.8, .02)] * 4, [Vector((v.x, v.y, 0)).normalized() for v in p])
    # The fourth colour channel is how much snow stays lying there: most along the middle of a bough.
    def bough(foot, d, r, droop, wide, roll, shade, steps):
        s, up = Vector((-d.y, d.x, 0)), Vector((0, 0, 1)); s = (s * math.cos(roll) + up * math.sin(roll)).normalized()
        spine = lambda u: foot + d * r * u + up * (.1 * r * u - droop * r * u * u * 1.35)
        for i in range(steps):
            u, v = i / steps, (i + 1) / steps
            for side in (-1, 1):
                # The outer needles hang lower than the stem, like a shallow roof.
                edge = lambda t: spine(t) + s * side * wide - up * wide * .34
                p = [spine(u), edge(u), edge(v), spine(v)]; q = [(.375, u), (.375 + side * .372, u), (.375 + side * .372, v), (.375, v)]
                k = [(shade * (.5 + .5 * u), .85), (shade * (.62 + .5 * u), .22), (shade * (.62 + .5 * v), .18), (shade * (.5 + .5 * v), .8)]
                if side > 0: p, q, k = p[::-1], q[::-1], k[::-1]
                face(p, q, k, [((v - Vector((0, 0, v.z))) * .35 + up * .9).normalized() for v in p])
    whorls = 20
    for w in range(whorls):
        t = w / (whorls - 1); z = .95 + (H - 1.2) * t ** .92; reach = 2.05 * (1 - t) ** .8 + .22; n = round(8 * (1 - .42 * t)); spin = w * 2.4
        for k in range(n):
            a = spin + k * math.tau / n + random.uniform(-.25, .25); r = reach * random.uniform(.78, 1.12); droop = random.uniform(.26, .46) * (1.15 - t); d = Vector((math.cos(a), math.sin(a), 0)); foot = Vector((0, 0, z + random.uniform(-.09, .09)))
            shade = random.uniform(.8, 1.25) * (.85 + .3 * t); wide = r * .36 + .05
            bough(foot, d, r, droop, wide, random.uniform(-.3, .3), shade, 4)
            # A second, smaller spray under it fills the bough out.
            c = a + random.choice((-1, 1)) * random.uniform(.25, .45); bough(foot - Vector((0, 0, .1)), Vector((math.cos(c), math.sin(c), 0)), r * .74, droop * 1.35, wide * .8, random.uniform(-.6, .6), shade * .72, 3)
    for i in range(3): a = i * math.tau / 6; d = Vector((math.cos(a), math.sin(a), 0)); face([Vector((0, 0, H - .85)) - d * .17, Vector((0, 0, H - .85)) + d * .17, Vector((0, 0, H + .42)) + d * .02, Vector((0, 0, H + .42)) - d * .02], [(.2, .5), (.55, .5), (.385, .9), (.365, .9)], [(1.1, .3)] * 4, [d] * 4)
    b.verts.index_update(); out = [normals[v].copy() for v in b.verts]; o = finish(b, 'pine_lod0', 'plant', True); o.data.normals_split_custom_set_from_vertices(out)
def pine_far(level):
    """The same tree from a distance, where solid needles cost far less to draw than see-through ones."""
    random.seed(4); wood, leaf = bmesh.new(), bmesh.new(); wt, lt = [(b.loops.layers.uv.new('UVMap'), b.loops.layers.float_color.new('Color')) for b in (wood, leaf)]; H = 7.5
    sides = (9, 6, 4)[level]; rows = [[wood.verts.new((r * math.cos(k * math.tau / sides), r * math.sin(k * math.tau / sides), z)) for k in range(sides)] for z, r in ((-.4, .24), (.3, .17), (2.5, .125), (5, .07), (7.2, .02))]
    for p, q in zip(rows, rows[1:]):
        for k in range(sides):
            f = wood.faces.new((p[k], p[(k + 1) % sides], q[(k + 1) % sides], q[k]))
            for l in f.loops: l[wt[0]].uv = (math.atan2(l.vert.co.y, l.vert.co.x), l.vert.co.z / 1.5); l[wt[1]] = linear(0x6a5140) + [1]
    # The fourth colour channel is how much snow stays lying there.
    def leafy(points, shade, snow=.35):
        f = leaf.faces.new([leaf.verts.new(p) for p in points]); c = [v * shade for v in linear(0x3d5a37)]
        for l in f.loops: l[lt[0]].uv = (l.vert.co.x, l.vert.co.y); l[lt[1]] = c + [snow]
    whorls = (19, 13, 8)[level]
    for w in range(whorls):
        t = w / (whorls - 1); z = 1.1 + (H - 1.35) * t ** .92; reach = 1.95 * (1 - t) ** .8 + .16; n = round(((9, 7, 5)[level]) * (1 - .45 * t)); spin = w * 2.4
        for k in range(n):
            a = spin + k * math.tau / n + random.uniform(-.2, .2); r = reach * random.uniform(.8, 1.1); droop = random.uniform(.24, .4) * (1.15 - t); d, s, up = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0)), Vector((0, 0, 1))
            spine = lambda u: d * r * u + up * (z - droop * r * u * u * 1.25 + .06 * u)
            shade = random.uniform(.75, 1.2) * (.8 + .35 * t)
            if level == 2: leafy([spine(0), spine(.6) + s * r * .34 - up * .1, spine(1.05), spine(.6) - s * r * .34 - up * .1], shade, random.uniform(.45, .9)); continue
            # The thick of the bough, where snow gathers: a low ridge with ragged edges along its spine.
            steps = [(u, spine(u), (r * .15 * math.sin(math.pi * min(1, .25 + u * .8)) + .025) * random.uniform(.75, 1.25)) for u in ((.12, .3, .48, .66, .84, 1.0) if level == 0 else (.12, .5, .95))]
            for (_, p, w), (_, q, x) in zip(steps, steps[1:]):
                for side in (-1, 1): leafy([p + up * .055, q + up * .045, q + s * side * x - up * .035, p + s * side * w - up * .035], shade * .8, 1)
            twigs = (16, 7)[level]
            for i in range(twigs):
                u = .16 + .8 * i / (twigs - 1); size = r * .46 * (1 - .62 * u) + .07
                for side in (-1, 1):
                    root, tip = spine(u - .08), spine(min(1.08, u + .2)) + s * side * size - up * (.09 + .22 * size); mid = (root + tip) / 2; across = (tip - root).cross(up).normalized() * size * (.1 if level == 0 else .3)
                    tone = shade * random.uniform(.8, 1.15) * (.6 + .55 * u); snow = random.choice((.05, .2, .75))
                    if level: leafy([root, mid + across - up * .03, tip, mid - across - up * .03], tone, snow); continue
                    # Short sprays left and right of the twig, each a little lower than the last.
                    way = tip - root; flat = way.cross(up).normalized()
                    for f, turn in ((.1, .6), (.36, -.6), (.62, .5), (.84, -.1)):
                        foot = root + way * f; end = foot + way * (.44 - .26 * f) + flat * way.length * turn * .42 - up * random.uniform(.01, .05); wide = (end - foot).cross(up).normalized() * min(.017, way.length * .035)
                        leafy([foot, (foot + end) / 2 + wide, end, (foot + end) / 2 - wide], tone * random.uniform(.85, 1.15), snow)
            leafy([spine(.55) + s * .05, spine(1.12), spine(.55) - s * .05], shade * 1.15)
    for i in range((6, 4, 3)[level]): a = i * math.tau / (6, 4, 3)[level]; leafy([Vector((0, 0, H + .25)), Vector((.17 * math.cos(a), .17 * math.sin(a), H - .5)), Vector((.17 * math.cos(a + .8), .17 * math.sin(a + .8), H - .5))], 1.2)
    a, b = finish(wood, f'pine_lod{level}', 'plant', True), finish(leaf, f'needles_lod{level}', 'plant', False)
    bpy.ops.object.select_all(action='DESELECT'); a.select_set(True); b.select_set(True); bpy.context.view_layer.objects.active = a; bpy.ops.object.join()
def rock(level, seed, flat):
    """A boulder: a ball cut by a few planes, then broken up by noise."""
    random.seed(seed); b = bmesh.new(); bmesh.ops.create_icosphere(b, subdivisions=(5, 4, 2)[level], radius=1); uv, tint = b.loops.layers.uv.new('UVMap'), b.loops.layers.float_color.new('Color')
    cuts = [(Vector((random.gauss(0, 1), random.gauss(0, 1), random.gauss(0, .7))).normalized(), random.uniform(.58, .86)) for _ in range(13)]
    for v in b.verts:
        p = v.co.copy()
        for n, d in cuts:
            over = p.dot(n) - d
            if over > 0: p -= n * over * .93
        q = p + Vector((seed, 0, 0)); p *= 1 + .1 * noise.noise(q * 2.1) + .045 * noise.noise(q * 6) + .018 * noise.noise(q * 17)
        p.z += .02 * math.sin(p.z * 26 + 3 * noise.noise(q * 1.5)); v.co = Vector((p.x * 1.25, p.y * 1.05, p.z * flat + flat * .55))
    b.normal_update()
    for f in b.faces:
        n = f.normal; g = .85 + .3 * noise.noise(f.calc_center_median() * 1.7)
        for l in f.loops: q = l.vert.co; l[uv].uv = ((q.y if abs(n.x) > .7 else q.x) / 2, (q.y if abs(n.z) > .7 else q.z) / 2); ao = .5 + .5 * min(1, max(0, q.z) / .7); l[tint] = [g * ao * v for v in linear(0xc4b8a8)] + [1]
    finish(b, f'rock_lod{level}', 'crag', True)
import sys
ONLY = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ('pine', 'crag', 'stone')
for name, build in (('pine', pine), ('crag', lambda k: rock(k, 3, .86)), ('stone', lambda k: rock(k, 8, .6))):
    if name not in ONLY: continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for k in range(3): build(k)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', name + '.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_tangents=True, export_vertex_color='ACTIVE', export_all_vertex_colors=True)
