"""Models what moves and works on missions: the army truck and jeep with turning wheels, the helicopter with spinning rotors, security cameras and field equipment.
Uses the modelling tools of sites.py and the finishes of guns.py. Run: blender --background --factory-startup --python native/art/machines.py [-- preview folder], then textures.py"""
import bpy, bmesh, math, os, random, sys
import numpy as np
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'models')
preview = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else None
read = lambda n: open(os.path.join(HERE, n), encoding='utf8').read()
exec(read('sites.py').split('# Everything belonging')[0].split('"""', 2)[2]); tools = read('guns.py').split('# --- finishes')[1].split('def export')[0]
GAIN = {}; SCALE = {k: 1.6 for k in SCALE}; floor = 0.; exec(tools)
def export(name): bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_vertex_color='ACTIVE', export_all_vertex_colors=True, export_yup=True)
def looks():
    """The gun finishes, dustier and rougher, under the names the pieces use."""
    finishes()
    for old, new, rough in (('gun_steel', 'car_metal', None), ('gun_poly', 'car_paint', None), ('gun_wood', 'car_wood', None), ('gun_glass', 'car_glass', None)): bpy.data.materials[old].name = new
    for name in ('car_canvas', 'lamp', 'screen'): m = bpy.data.materials.new(name); m.use_nodes = True
    m = bpy.data.materials['car_canvas']; n, l = m.node_tree.nodes, m.node_tree.links; p = n['Principled BSDF']; p.inputs['Roughness'].default_value = .95
    paint = n.new('ShaderNodeVertexColor'); paint.layer_name = 'Color'; l.new(paint.outputs[0], p.inputs['Base Color'])
    s = 512; y, x = np.mgrid[0:s, 0:s]; weave = np.sin(x * math.tau / 8) * .5 + np.sin(y * math.tau / 8) * .5 + grain(s, (9, 9), 5) * 3
    t = n.new('ShaderNodeTexImage'); t.image = picture('canvas_normal', bumps(weave, .35), False); nm = n.new('ShaderNodeNormalMap'); l.new(t.outputs[0], nm.inputs[1]); l.new(nm.outputs[0], p.inputs['Normal'])
    p = bpy.data.materials['screen'].node_tree.nodes['Principled BSDF']; p.inputs['Base Color'].default_value = (0, 0, 0, 1); p.inputs['Emission Color'].default_value = (.25, .75, 1, 1); p.inputs['Emission Strength'].default_value = 3
NAMES = {'metal': 'car_metal', 'paint': 'car_paint', 'glass': 'car_glass', 'wood': 'car_wood', 'canvas': 'car_canvas', 'lamp': 'lamp', 'screen': 'screen', 'concrete': 'car_paint'}
SCALE['screen'] = 1
def fresh(): bpy.ops.wm.read_factory_settings(use_empty=True); sets.clear(); solids.clear(); looks()
def node(name, at=(0, 0, 0)): o = bpy.data.objects.new(name, None); o.location = UP @ Vector(at); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.update(); return o
def gather(parent):
    """Turns the pieces made so far into meshes under a node."""
    for (where, kind), b in list(sets.items()): make(f'{parent.name}_{kind}', b, NAMES[kind], parent)
    sets.clear()
def done(name): bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', name + '.blend'), compress=True); export(name)
def shoot(name, eye, at, fov=40):
    if not preview: return
    s = bpy.context.scene; cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.location = UP @ Vector(eye); cam.rotation_euler = (UP @ Vector(at) - cam.location).to_track_quat('-Z', 'Y').to_euler(); cam.data.angle = math.radians(fov); cam.data.clip_start = .01
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 4; sun.rotation_euler = (.8, .5, .6); s.collection.objects.link(sun)
    s.world = bpy.data.worlds.new('w'); s.world.use_nodes = True; s.world.node_tree.nodes['Background'].inputs[0].default_value = (.55, .6, .68, 1)
    s.render.engine = 'BLENDER_EEVEE'; s.eevee.taa_render_samples = 16; s.render.resolution_x, s.render.resolution_y = 800, 450; s.render.image_settings.file_format = 'JPEG'; s.render.filepath = os.path.join(preview, name + '.jpg'); bpy.ops.render.render(write_still=True)

def army_truck():
    global wheel
    fresh(); turned, wheel = wheel, lambda *a, **k: None; truck(0, 0, 0); wheel = turned
    b = lambda *a, c=0x24282a, **k: box(*a, kind='paint', c=c, **k)
    # What the parked trucks lack: bow ribs under the canvas edge, mud flaps, a tow hook, ladder steps, roof hatch and aerial
    for s in (-1, 1):
        b(s * 1.02, .62, -3.42, .44, .5, .03, c=0x141516); b(s * 1.0, .62, 1.28, .3, .05, .3); b(s * 1.0, .95, 1.28, .22, .04, .2); b(s * .6, .72, 3.74, .1, .16, .1)
        for z in (-3.55, .18): rod((s * 1.2, 1.5, z), (s * 1.2, 1.95, z), .025, 'paint', 0x24282a)
    rod((0, 2.46, 1.1), (0, 2.52, 1.1), .32, 'paint', 0x3f4c33, 20); rod((.85, 2.4, .5), (.95, 4.0, .3), .008, 'paint', 0x141516, 5); rod((0, .78, 3.75), (0, .78, 3.87), .07, 'metal', IRON, 12)
    for s in (-1, 1): box(s * .93, 1.25, -3.79, .16, .1, .03, kind='paint', c=0x8c1b12)
    gather(node('hull'))
    for i, (x, z) in enumerate([(s * 1.02, z) for z in (2.45, -1.45, -2.7) for s in (1, -1)]):
        wheel(place(0, 0, 0), x, z); s = 1 if x > 0 else -1
        for k in range(8): a = k * math.tau / 8; rod((x + s * .17, .52 + .2 * math.cos(a), z + .2 * math.sin(a)), (x + s * .2, .52 + .2 * math.cos(a), z + .2 * math.sin(a)), .022, 'metal', IRON, 6)
        for k in range(28): a = k * math.tau / 28; box(x, .52 + .515 * math.cos(a), z + .515 * math.sin(a), .33, .035, .05, 'paint', TYRE, tilt=a, bevel=0)
        gather(node(f'wheel{i}', (x, .52, z)))
    shoot('truck', (6, 3.4, 8), (0, 1.4, 0)); done('truck')

def loose(o):
    """Splits an object into the connected pieces a viewer would call parts, as (faces, low corner, high corner, material names)."""
    b = bmesh.new(); b.from_mesh(o.data); keys = {}; group = list(range(len(b.verts)))
    def root(i):
        while group[i] != i: group[i] = group[group[i]]; i = group[i]
        return i
    for v in b.verts: k = tuple(round(c, 4) for c in v.co); group[root(v.index)] = root(keys.setdefault(k, v.index))
    for e in b.edges: group[root(e.verts[0].index)] = root(e.verts[1].index)
    found = {}
    for f in b.faces: found.setdefault(root(f.verts[0].index), []).append(f.index)
    out = []
    for faces in found.values():
        vs = [o.data.vertices[j].co for i in faces for j in o.data.polygons[i].vertices]
        out.append((faces, [min(v[k] for v in vs) for k in range(3)], [max(v[k] for v in vs) for k in range(3)], {o.data.materials[o.data.polygons[i].material_index].name for i in faces}))
    b.free(); return out
def carve(o, name, faces, pivot):
    """Moves some faces into a new object that turns about `pivot` (Blender space)."""
    for p in o.data.polygons: p.select = False
    for v in o.data.vertices: v.select = False
    for e in o.data.edges: e.select = False
    for i in faces: o.data.polygons[i].select = True
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o; bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='FACE'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    n = next(p for p in bpy.context.selected_objects if p != o); n.name = n.data.name = name; n.data.transform(Matrix.Translation(-Vector(pivot))); n.location = pivot; return n
def fewer(o, ratio): d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = ratio; bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier='fewer')

def jeep():
    """"UAZ 001" by hawol (sketchfab.com/hawol), CC BY 4.0: the credit stands in the game's settings. Written twice: with turning wheels, and parked at three levels of detail."""
    pictures = {n: os.path.join(HERE, 'source', 'uaz', 'ready', n + '.png') for n in ('baseColor', 'normal', 'metallicRoughness')}  # made by uaz.py
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'source', 'uaz', 'scene.gltf')); meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    # From millimetres with the bonnet to -X; a tenth larger than life, so that it fills the box the game drives.
    turned = Matrix.Scale(.0011, 4) @ Matrix.Rotation(math.pi / 2, 4, 'Z')
    for o in meshes: world = o.matrix_world.copy(); o.parent = None; o.data.transform(turned @ world); o.matrix_world.identity()
    for o in [o for o in bpy.data.objects if o.type != 'MESH']: bpy.data.objects.remove(o)
    bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in meshes]; bpy.context.view_layer.objects.active = meshes[0]; bpy.ops.object.join(); o = bpy.context.view_layer.objects.active
    pts = [v.co for v in o.data.vertices]; mid = [(min(p[k] for p in pts) + max(p[k] for p in pts)) / 2 for k in range(3)]; o.data.transform(Matrix.Translation((-mid[0], -mid[1], -min(p[2] for p in pts))))
    m = bpy.data.materials.new('car_uaz'); m.use_nodes = True; n, l = m.node_tree.nodes, m.node_tree.links; p = n['Principled BSDF']; o.data.materials.clear(); o.data.materials.append(m)
    def look(name, colour): t = n.new('ShaderNodeTexImage'); t.image = bpy.data.images.load(pictures[name]); t.image.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'; t.image.pack(); return t.outputs[0]
    l.new(look('baseColor', True), p.inputs['Base Color']); s = n.new('ShaderNodeSeparateColor'); l.new(look('metallicRoughness', False), s.inputs[0]); l.new(s.outputs['Green'], p.inputs['Roughness']); l.new(s.outputs['Blue'], p.inputs['Metallic'])
    bump = n.new('ShaderNodeNormalMap'); l.new(look('normal', False), bump.inputs['Color']); l.new(bump.outputs[0], p.inputs['Normal'])
    for spare in list(bpy.data.materials):
        if spare != m: bpy.data.materials.remove(spare)
    whole = o.data.copy(); o.name = o.data.name = 'hull'
    # A wheel is whatever lies inside its own box: tyre, rim and nuts.
    wheels = sorted((q for q in loose(o) if q[1][2] < .02 and q[2][2] - q[1][2] > .7), key=lambda q: (round(q[1][1]), -q[1][0])); assert len(wheels) == 4, len(wheels)
    hubs = [Vector([(q[1][k] + q[2][k]) / 2 for k in range(3)]) for q in wheels]
    for i, hub in enumerate(hubs):
        r = hub.z; near = lambda lo, hi: abs((lo[0] + hi[0]) / 2 - hub.x) < .16 and hi[0] - lo[0] < .3 and all(lo[k] > hub[k] - r - .01 and hi[k] < hub[k] + r + .01 for k in (1, 2)) and math.hypot((lo[1] + hi[1]) / 2 - hub.y, (lo[2] + hi[2]) / 2 - hub.z) < r * .75
        carve(o, f'wheel{i}', [f for q in loose(o) if near(q[1], q[2]) for f in q[0]], hub)
    print('MACHINE jeep', {q.name: (len(q.data.polygons), [round(v, 2) for v in q.location]) for q in bpy.data.objects if q.type == 'MESH'}); shoot('jeep_live', (4, 2.4, 5), (0, 1, 0)); done('jeep_live')
    for q in [q for q in bpy.data.objects if q.type != 'MESH' or q.data != whole]: bpy.data.objects.remove(q)
    for i, ratio in ((0, 1), (1, .35), (2, .1)):
        q = bpy.data.objects.new(f'jeep_lod{i}', whole.copy()); q.data.name = q.name; bpy.context.scene.collection.objects.link(q); ratio < 1 and fewer(q, ratio); print('MACHINE', q.name, len(q.data.polygons))
    done('jeep')

def helicopter():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', 'uh60.blend')); hub, size = (-.2735, 0, .6), 5.1
    turned = Matrix.Rotation(math.pi / 2, 4, 'Z') @ Matrix.Scale(size, 4)
    bpy.data.objects.remove(bpy.data.objects['uh60_lod0']); o = bpy.data.objects['uh60_lod1']; far = bpy.data.objects['uh60_lod2']; o.name = o.data.name = 'hull'; bpy.data.objects.remove(far)
    parts = loose(o); mid = lambda p: [(p[1][k] + p[2][k]) / 2 for k in range(3)]
    span = lambda p, k: p[2][k] - p[1][k]
    # The hub is painted with its own picture; the blades are whatever else hangs that high in front of the fin.
    away = lambda p: math.hypot(mid(p)[0] - hub[0], mid(p)[1])
    main = [i for p in parts if p[1][2] > .5 and p[2][0] < 1.2 and (any('mainrotor' in m for m in p[3]) and away(p) < .3 or (p[1][2] > .57 and away(p) > .3 and (away(p) > .45 or span(p, 0) + span(p, 1) > .5))) for i in p[0]]
    m = carve(o, 'rotor', main, hub); parts = loose(o)
    # The tail rotor stands on the fin's right side, thin across the machine and round about its own hub.
    tail = [p for p in parts if mid(p)[0] > 1.33 and p[1][2] > .4 and mid(p)[1] > .01 and span(p, 1) < .12]; centre = mid(max(tail, key=lambda p: len(p[0]))); carve(o, 'tail', [i for p in tail for i in p[0]], centre)
    for q in [q for q in bpy.data.objects if q.type == 'MESH']: at = turned @ q.location; q.location = at; q.data.transform(turned)
    print('MACHINE helicopter', {p.name: (len(p.data.polygons), [round(v, 2) for v in p.dimensions]) for p in bpy.data.objects if p.type == 'MESH'})
    # A smoky disc stands in for blades too fast to see.
    looks(); m = bpy.data.materials.new('rotor_blur'); m.use_nodes = True; p = m.node_tree.nodes['Principled BSDF']; m.surface_render_method = 'BLENDED'
    s = 512; y, x = (np.mgrid[0:s, 0:s] + .5) / s * 2 - 1; r = np.hypot(x, y); a = np.arctan2(y, x); alpha = np.clip((1 - r) * 40, 0, 1) * np.clip((r - .08) * 12, 0, 1) * (.1 + .16 * np.maximum(0, np.cos(a * 4)) ** 5 + .05 * (np.abs(r - .97) < .02))
    i = bpy.data.images.new('blur', s, s, alpha=True); i.pixels.foreach_set(np.dstack([np.full((s, s), .03)] * 3 + [alpha]).astype(np.float32).ravel()); i.pack(); t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = i; m.node_tree.links.new(t.outputs[0], p.inputs['Base Color']); m.node_tree.links.new(t.outputs[1], p.inputs['Alpha']); p.inputs['Roughness'].default_value = 1
    for name, on, rad, up in (('disc', 'rotor', 1.385 * size, .02), ('tail_disc', 'tail', .24 * size, 0)):
        if on not in bpy.data.objects: continue
        d = bpy.data.meshes.new(name); q = [(-rad, -rad), (rad, -rad), (rad, rad), (-rad, rad)]; d.from_pydata([(a, b, up) if name == 'disc' else (up, a, b) for a, b in q], [], [(0, 1, 2, 3)]); u = d.uv_layers.new()
        for l, c in zip(u.data, ((0, 0), (1, 0), (1, 1), (0, 1))): l.uv = c
        d.materials.append(m); ob = bpy.data.objects.new(name, d); bpy.context.scene.collection.objects.link(ob); ob.location = bpy.data.objects[on].location
    shoot('helicopter', (13, 6, 13), (0, 2, -1), 45); done('helicopter')

def equipment():
    """Each item is its own model with its origin on the ground, facing +Z."""
    dark, grey, olive = 0x1b1d1f, 0x6e7474, 0x4a5436
    for k in SCALE: SCALE[k] = .45
    # Security camera: a post with an arm, and a head that pans on it
    fresh(); rod((0, -.4, 0), (0, 4.1, 0), .055, 'metal', IRON, 14); box(0, .1, 0, .34, .24, .34, 'concrete', 0x8a877c); box(0, 4.0, .14, .07, .07, .34, 'metal', IRON); box(0, 1.5, .08, .24, .34, .12, 'metal', grey); rod((.05, 1.66, .06), (.05, 3.9, .06), .012, 'paint', dark, 6); gather(node('post'))
    m = place(0, 3.98, .34, 0, .3); rod((0, .02, -.06), (0, -.1, -.06), .03, 'metal', IRON, 12, at=m); box(0, -.16, .06, .15, .13, .42, 'paint', 0xb9bcb6, at=m, bevel=.015); box(0, -.085, .1, .18, .018, .5, 'paint', 0x8f938e, at=m); rod((0, -.16, .25), (0, -.16, .32), .055, 'paint', dark, 24, at=m); rod((0, -.16, .3), (0, -.16, .325), .044, 'glass', dark, 24, at=m)
    for k in range(8): a = k * math.tau / 8; rod((.05 * math.cos(a), -.16 + .05 * math.sin(a), .316), (.05 * math.cos(a), -.16 + .05 * math.sin(a), .324), .006, 'paint', 0x5b1f1a, 6, at=m)
    tube_from = [(0, -.1, -.14), (0, -.02, -.24), (0, .04, -.2)]
    for a, b in zip(tube_from, tube_from[1:]): rod(a, b, .012, 'paint', dark, 6, at=m)
    gather(node('head', (0, 3.98, .34))); shoot('cctv', (1.4, 4.4, 1.9), (0, 3.9, .3), 30); done('cctv')
    # Demolition charge: taped blocks, a timer and its wires
    fresh()
    for i in range(3): box(-.075 + i * .075, .035, 0, .07, .07, .26, 'paint', 0xa39a74, bevel=.008)
    for z in (-.07, .07): box(0, .036, z, .235, .076, .035, 'paint', dark, bevel=.004)
    box(0, .09, 0, .12, .04, .1, 'paint', 0x23282a); box(0, .1115, -.012, .08, .004, .04, 'screen', 0xffffff, bevel=0); [box(-.03 + i * .02, .1125, .032, .013, .006, .013, 'paint', 0x8c1b12 if i == 0 else grey, bevel=0) for i in range(4)]
    for s, c in ((-1, 0x8c1b12), (1, 0x2a4a6a)): rod((s * .05, .09, .05), (s * .08, .12, .09), .004, 'paint', c, 6); rod((s * .08, .12, .09), (s * .075, .07, .11), .004, 'paint', c, 6)
    gather(node('charge')); shoot('charge', (.4, .4, .5), (0, .04, 0), 35); done('charge')
    # Field terminal: a rugged case standing open on a folding table
    fresh(); box(0, .8, 0, 1.2, .04, .62, 'paint', olive)
    for x in (-.52, .52):
        for z in (-.25, .25): rod((x, 0, z), (x * .96, .8, z * .9), .018, 'metal', IRON, 8)
    box(0, .86, .02, .46, .07, .34, 'paint', dark, bevel=.014); box(0, .898, .06, .38, .008, .16, 'paint', 0x2f3436)
    for r in range(4):
        for k in range(12): box(-.17 + k * .031, .904, .0 + r * .034, .025, .008, .026, 'paint', 0x111314, bevel=0)
    m = place(0, .9, -.14, 0, -.25); box(0, .15, 0, .46, .3, .035, 'paint', dark, at=m, bevel=.012); box(0, .155, .02, .38, .22, .004, 'screen', 0xffffff, at=m, bevel=0)
    box(.44, .92, -.08, .22, .2, .3, 'paint', olive); box(.44, .95, .075, .18, .1, .01, 'paint', dark); [rod((.38 + i * .06, .87, .07), (.38 + i * .06, .87, .1), .018, 'paint', dark, 12) for i in range(3)]; rod((.52, 1.0, -.2), (.56, 1.9, -.24), .005, 'paint', dark, 5)
    box(-.42, .835, .1, .2, .03, .26, 'paint', 0x5b1f1a); rod((-.38, .82, -.18), (-.38, .93, -.18), .04, 'paint', 0xb9b6aa, 16)
    gather(node('terminal')); shoot('terminal', (1.2, 1.7, 1.8), (0, .9, 0), 35); done('terminal')
    # Weapon case with the lid open, and a stack of ammunition boxes
    fresh(); box(0, .13, 0, 1.3, .22, .46, 'paint', olive, bevel=.02); box(0, .235, 0, 1.2, .03, .38, 'paint', 0x15171a); m = place(0, .24, -.23, 0, -1.9); box(0, .03, .22, 1.3, .08, .46, 'paint', olive, at=m, bevel=.02); box(0, -.005, .22, 1.2, .02, .38, 'paint', 0x15171a, at=m)
    for x in (-.4, .4): box(x, .2, .24, .1, .09, .03, 'metal', IRON); box(x, .05, 0, .06, .1, .5, 'metal', IRON)
    for i, (x, y, z, t) in enumerate(((.95, .1, .0, .1), (.95, .1, .28, -.05), (.94, .3, .12, .3))):
        m = place(x, y, z, t); box(0, 0, 0, .32, .19, .16, 'paint', olive, at=m, bevel=.012); box(0, .1, 0, .33, .025, .17, 'paint', 0x3c452c, at=m); box(0, .13, 0, .14, .012, .02, 'metal', IRON, at=m); box(.165, .02, 0, .012, .1, .06, 'metal', IRON, at=m); box(0, 0, .082, .2, .05, .002, 'paint', 0xb08a42, at=m, bevel=0)
    gather(node('crate')); shoot('crate', (1.2, 1.7, 2.2), (.25, .2, 0), 40); done('crate')
    # First-aid bag
    fresh(); box(0, .15, 0, .44, .28, .2, 'canvas', 0x2f5d3a, bevel=.05); box(0, .17, .105, .3, .16, .04, 'canvas', 0x285032, bevel=.02); box(0, .17, .128, .11, .034, .004, 'paint', 0xf0ece2, bevel=0); box(0, .17, .128, .034, .11, .005, 'paint', 0xf0ece2, bevel=0); box(0, .285, 0, .36, .012, .012, 'metal', IRON)
    rod((-.1, .28, 0), (-.07, .34, 0), .012, 'canvas', dark, 8); rod((-.07, .34, 0), (.07, .34, 0), .014, 'canvas', dark, 8); rod((.07, .34, 0), (.1, .28, 0), .012, 'canvas', dark, 8)
    gather(node('medkit')); shoot('medkit', (.7, .6, .9), (0, .15, 0), 30); done('medkit')

todo = {'truck': army_truck, 'jeep': jeep, 'helicopter': helicopter, 'equipment': equipment}
for name in [n for n in todo if n in sys.argv] or todo: todo[name]()
