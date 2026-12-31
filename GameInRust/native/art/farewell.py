"""The things of the last scene: David's portrait, his headstone, the framed photograph, the falcon pin and Tanya's envelope.
Run: blender --background --factory-startup --python native/art/farewell.py [-- props], then textures.py. With `props` the portrait is kept as it is."""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); PHOTO = os.path.join(HERE, 'source', 'photo.png'); BACK = os.path.join(HERE, 'source', 'photo_back.jpg')
keep = 'props' in sys.argv; sys.argv = sys.argv[:1]
code = open(os.path.join(HERE, 'operators.py'), encoding='utf8').read(); exec(code[:code.rindex('for name in only or PEOPLE')])
def load(path): i = bpy.data.images.load(path); w, h = i.size; p = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(p); return p.reshape(h, w, 4)
def store(p, path): h, w = p.shape[:2]; i = bpy.data.images.new('out', w, h); i.pixels.foreach_set(np.dstack([p[..., :3], np.ones((h, w))]).astype(np.float32).ravel()); i.filepath_raw = path; i.file_format = 'PNG'; i.save()
if not keep:
    # David without his helmet, arms at his sides, looking just past the camera
    OUT = bpy.app.tempdir; big = dict(BARE['sizes'], Head=(4096, 256, 256), Face=(2048, 256, 256)); PEOPLE['portrait'] = dict(BARE_HEADED, source='swat', head='nathan', sizes=big); build('portrait')
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE'); arm.data.pose_position = 'POSE'; S = bpy.context.scene
    for o in bpy.data.objects: o.hide_render = o.type == 'MESH' and o.name != 'soldier_lod0'
    bone = lambda n: next(b for b in arm.pose.bones if short(b.name) == n); W = arm.matrix_world
    def turn(n, axis, angle):
        b = bone(n); at = W @ b.head; b.matrix = W.inverted() @ Matrix.Translation(at) @ Matrix.Rotation(angle, 4, axis) @ Matrix.Translation(-at) @ W @ b.matrix; bpy.context.view_layer.update()
    for side, s in (('Left', 1), ('Right', -1)):
        for n, end, to in (('Arm', 'ForeArm', (s * .2, .04, -1)), ('ForeArm', 'Hand', (s * .06, -.1, -1))):
            d = (W @ bone(side + end).head - W @ bone(side + n).head).normalized().rotation_difference(Vector(to).normalized()); turn(side + n, d.axis, d.angle)
    turn('Head', 'Z', .16); head = W @ bone('Head').head
    S.render.engine = 'CYCLES'; S.cycles.samples = 64; S.cycles.use_denoising = True; S.render.threads_mode = 'FIXED'; S.render.threads = 9; S.render.film_transparent = True; S.view_settings.view_transform = 'AgX'
    S.world = bpy.data.worlds.new('w'); S.world.use_nodes = True; S.world.node_tree.nodes['Background'].inputs[0].default_value = (.62, .72, .9, 1); S.world.node_tree.nodes['Background'].inputs[1].default_value = .7
    for at, energy, size, c in (((-1.6, -1.8, 1.2), 95, 1.1, (1, .86, .7)), ((1.9, 1.1, .8), 70, .6, (1, .8, .58)), ((1.5, -2.2, .1), 16, 1.6, (.8, .88, 1))):
        l = bpy.data.lights.new('l', 'AREA'); l.energy, l.size, l.color = energy, size, c; o = bpy.data.objects.new('l', l); S.collection.objects.link(o); o.location = head + Vector(at); o.rotation_euler = (-Vector(at)).to_track_quat('-Z', 'Y').to_euler()
    c = bpy.data.objects.new('c', bpy.data.cameras.new('c')); S.collection.objects.link(c); S.camera = c; c.data.lens = 85; look = head + Vector((0, 0, .015)); c.location = look + Vector((.1, -1.42, .03)); c.rotation_euler = (look - c.location).to_track_quat('-Z', 'Y').to_euler()
    S.render.resolution_x, S.render.resolution_y = 768, 960; S.render.filepath = os.path.join(OUT, 'david.png'); S.render.image_settings.file_format = 'PNG'; S.render.image_settings.color_mode = 'RGBA'; bpy.ops.render.render(write_still=True)
    p = load(S.render.filepath); back = load(BACK)[..., :3]; h, w = p.shape[:2]; back = back[np.linspace(0, back.shape[0] - 1, h).astype(int)][:, np.linspace(0, back.shape[1] - 1, w).astype(int)]
    a = p[..., 3:]; q = p[..., :3] * (a > 0) * a + back * (1 - a)
    # An old print: lifted blacks, a warm cast, a little less colour, paler at the rim, with a white border
    grey = (q @ np.array([.3, .59, .11]))[..., None]; q = np.clip(((q * .8 + grey * .2) - .5) * 1.32 + .55, 0, 1) * .92 * np.array([1.04, .99, .9]) + np.array([.035, .028, .026]); y, x = np.mgrid[-1:1:h * 1j, -1:1:w * 1j]; q = q * (1 - .22 * ((x * x + y * y) / 2)[..., None]) + np.random.default_rng(1).normal(0, .012, (h, w, 1))
    e = 34; q[:e] = q[-e:] = (.86, .84, .78); q[:, :e] = q[:, -e:] = (.86, .84, .78); store(np.clip(q, 0, 1), PHOTO)

# ---- The things themselves; Blender's Z is up and -Y is the game's +Z
exec(open(os.path.join(HERE, 'logo.py'), encoding='utf8').read().split("BRAND = ")[0].replace('from PIL import Image, ImageChops, ImageDraw', '')); logo = open(os.path.join(HERE, 'logo.py'), encoding='utf8').read(); exec(logo[logo.index('FALCON ='):logo.index('# Upright letters')]); exec(logo[logo.index('def outlines'):logo.index('def place')])
def fresh(): bpy.ops.wm.read_factory_settings(use_empty=True)
def mat(name, c, rough, metal=0, image=None, glow=0):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*c, 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
    if image: n = m.node_tree.nodes.new('ShaderNodeTexImage'); n.image = bpy.data.images.load(image) if isinstance(image, str) else image; m.node_tree.links.new(n.outputs[0], b.inputs['Base Color'])
    return m
def granite(name, base, spread):
    r = np.random.default_rng(4); n = 512; v = r.normal(0, 1, (n, n)); soft = sum(np.roll(v, (i, j), (0, 1)) for i in range(2) for j in range(2)) / 2; far = np.kron(r.normal(0, 1, (32, 32)), np.ones((16, 16))); p = np.array(base) * (1 + spread * soft + .04 * far)[..., None]
    i = bpy.data.images.new(name, n, n); i.pixels.foreach_set(np.dstack([np.clip(p, 0, 1), np.ones((n, n))]).astype(np.float32).ravel()); i.pack(); return i
def cut(points, depth, name, m, bevel=0, seg=2, holes=()):
    """A flat outline (x, height) given a thickness, its face towards the game's +Z."""
    c = bpy.data.curves.new(name, 'CURVE'); c.dimensions = '2D'; c.fill_mode = 'BOTH'; c.extrude = depth / 2 - bevel; c.bevel_depth = bevel; c.bevel_resolution = seg
    for s in [points, *holes]: q = c.splines.new('POLY'); q.points.add(len(s) - 1); q.use_cyclic_u = True; [setattr(u, 'co', (x, y, 0, 1)) for u, (x, y) in zip(q.points, s)]
    return solid_of(c, m, bevel)
def solid_of(c, m, bevel=0):
    o = bpy.data.objects.new('c', c); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.update(); t = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(o); t.transform(Matrix.Rotation(math.pi / 2, 4, 'X')); t.materials.clear(); t.materials.append(m)
    return add(t, m)
def add(t, m, scale=2.4):
    o = bpy.data.objects.new('part', t); bpy.context.scene.collection.objects.link(o)
    uv = t.uv_layers.active or t.uv_layers.new(name='UVMap')
    for f in t.polygons:
        a = max(range(3), key=lambda i: abs(f.normal[i]))
        for l in f.loop_indices: v = t.vertices[t.loops[l].vertex_index].co; uv.data[l].uv = [v[i] * scale for i in range(3) if i != a]
    t.shade_smooth(); t.set_sharp_from_angle(angle=.6); return o
def block(size, at, m, bevel=.01):
    b = bmesh.new(); bmesh.ops.create_cube(b, size=1); b.transform(Matrix.Translation(at) @ Matrix.Diagonal((*size, 1))); bevel and bmesh.ops.bevel(b, geom=b.edges[:], offset=bevel, segments=2, affect='EDGES', profile=.6); t = bpy.data.meshes.new('b'); b.to_mesh(t); b.free(); t.materials.append(m); return add(t, m)
def words(text, size, y, m, out):
    c = bpy.data.curves.new('t', 'FONT'); c.body = text; c.size = size; c.align_x = 'CENTER'; c.space_character = 1.12; c.extrude = .003; c.font = bpy.data.fonts.load('C:/Windows/Fonts/georgiab.ttf'); o = solid_of(c, m); o.location = (0, out, y); return o
def drift(at, size, m, seed):
    """Snow lying where the wind left it."""
    b = bmesh.new(); bmesh.ops.create_uvsphere(b, u_segments=28, v_segments=14, radius=1); b.transform(Matrix.Translation(at) @ Matrix.Diagonal((*size, 1)))
    for v in b.verts: v.co += Vector((noise.noise(v.co * 5 + Vector((seed, 0, 0))), noise.noise(v.co * 5 + Vector((0, seed, 0))), noise.noise(v.co * 7) * .5)) * .05 * min(size[:2]) / .4
    t = bpy.data.meshes.new('s'); b.to_mesh(t); b.free(); t.materials.append(m); o = add(t, m); o.data.set_sharp_from_angle(angle=3); return o
def ship(name, at=(0, 0, 0), tilt=0):
    bpy.context.view_layer.update()
    M = Matrix.Translation(at) @ Matrix.Rotation(tilt, 4, 'X')
    for o in bpy.context.scene.collection.objects: o.select_set(True); o.matrix_world = M @ o.matrix_world
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', f'{name}.blend'), compress=True); bpy.ops.export_scene.gltf(filepath=os.path.join(HERE, 'staged', f'{name}.glb'), export_format='GLB', export_yup=True); print('MADE', name)
from mathutils import noise
arch = lambda w, h, r=.16, n=18: [(-w / 2, -.3), (w / 2, -.3), (w / 2, h - r)] + [(w / 2 * math.cos(k * math.pi / n), h - r + r * math.sin(k * math.pi / n)) for k in range(1, n)] + [(-w / 2, h - r)]
SNOW = (.80, .84, .90)
fresh(); stone = mat('stone', (1, 1, 1), .5, image=granite('granite', (.075, .078, .085), .5)); gold = mat('letters', (.62, .47, .24), .42, .85); snow = mat('snow', SNOW, .92); pale = mat('step', (1, 1, 1), .75, image=granite('step', (.26, .26, .25), .16))
cut(arch(.92, 1.3), .2, 'stone', stone, .014); o = cut(arch(.8, 1.235, .13)[2:-1] + [(-.4, .3), (.4, .3)], .004, 'rim', gold, holes=[arch(.786, 1.228, .13)[2:-1] + [(-.393, .307), (.393, .307)]]); o.location.y = -.101
words('DAVID MERCER', .088, .86, gold, -.1005); words('SPECTER', .05, .765, gold, -.1005); block((.26, .004, .004), (0, -.1015, .825), gold, 0)
block((1.3, .95, .26), (0, -.42, 0), pale, .012)
top = [(.46 * math.cos(a), 1.14 + .16 * math.sin(a), a) for a in np.linspace(.12, math.pi - .2, 40)]
cut([(x * 1.01, y + .012 + .04 * math.sin(a) ** .5 * (1 + .25 * math.sin(a * 5))) for x, y, a in top] + [(x * .985, y - .012) for x, y, a in top[::-1]], .215, 'cap', snow, .012, 3)
drift((-.52, -.12, .12), (.24, .17, .09), snow, 4); drift((.5, -.1, .12), (.2, .16, .1), snow, 5); drift((-.7, -.5, -.02), (.22, .6, .13), snow, 6); drift((.72, -.45, -.02), (.24, .6, .12), snow, 7); drift((-.1, -.98, -.03), (.75, .2, .1), snow, 8); ship('grave')
# The photograph in its frame, leaning back on its strut; its foot is at the origin
fresh(); wood = mat('frame', (.10, .045, .022), .38); photo = mat('photo', (1, 1, 1), .32, image=PHOTO); brass = mat('brass', (.6, .45, .2), .35, .9)
w, h, r = .25, .3125, .024
for x, z, a, b in ((0, r / 2, w + 2 * r, r), (0, h + r * 1.5, w + 2 * r, r), (-w / 2 - r / 2, h / 2 + r, r, h), (w / 2 + r / 2, h / 2 + r, r, h)): block((a, .022, b), (x, 0, z), wood, .004)
for x, z, a, b in ((0, r + .002, w, .004), (0, h + r - .002, w, .004), (-w / 2 + .002, h / 2 + r, .004, h), (w / 2 - .002, h / 2 + r, .004, h)): block((a, .012, b), (x, -.003, z), brass, 0)
b = bmesh.new(); l = b.loops.layers.uv.new('UVMap'); f = b.faces.new([b.verts.new((x * w / 2, -.004, r + h * z)) for x, z in ((-1, 0), (1, 0), (1, 1), (-1, 1))])
for q, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): q[l].uv = uv
t = bpy.data.meshes.new('p'); b.to_mesh(t); b.free(); t.materials.append(photo); bpy.context.scene.collection.objects.link(bpy.data.objects.new('photo', t)); block((w + r, .006, h + r), (0, .008, h / 2 + r), wood, 0); o = block((.05, .012, .3), (0, 0, 0), wood, 0); o.location = (0, .075, .1); o.rotation_euler.x = .42; ship('photo', tilt=-.2)
# The falcon: a cast pin, amber enamel with a darker rim, 12 cm wide so that it reads; it lies about its middle, face to the game's +Z
fresh(); amber = mat('amber', (.95, .33, .012), .26, .55); rim = mat('rim', (.32, .15, .03), .35, .9); shapes = outlines(FALCON, 10); xs = [p[0] for s in shapes for p in s]; ys = [p[1] for s in shapes for p in s]; k = .12 / (max(xs) - min(xs)); mid = ((max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2)
fit = [[((x - mid[0]) * k, (mid[1] - y) * k) for x, y in s] for s in shapes]; cut(fit[0], .009, 'falcon', amber, .0022, 3, fit[1:2]); [cut(s, .009, 'eye', amber, .001) for s in fit[2:]]; o = cut(fit[0], .005, 'under', rim, .0015); o.location.y = .0035; ship('falcon_pin')
fresh(); paper = mat('paper', (.72, .68, .58), .85); flap = mat('flap', (.62, .57, .47), .85); wax = mat('wax', (.35, .03, .02), .4); block((.23, .004, .15), (0, 0, 0), paper, .001); cut([(-.112, .073), (.112, .073), (0, -.012)], .0016, 'flap', flap).location.y = -.0028; cut([(.013 * math.cos(a * math.tau / 18), -.008 + .013 * math.sin(a * math.tau / 18)) for a in range(18)], .003, 'wax', wax, .001).location.y = -.004; ship('envelope')
