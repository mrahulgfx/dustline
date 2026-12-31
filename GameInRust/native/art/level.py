"""Builds the airfield outpost and the grass from source/outpost.json. Run: blender --background --factory-startup --python native/art/level.py"""
import bpy, bmesh, json, math, os, random
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); LEVEL = os.path.join(HERE, '..', 'assets', 'level')
data = json.load(open(os.path.join(HERE, 'source', 'outpost.json')))
bpy.ops.wm.read_factory_settings(use_empty=True)
UP = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # game space (Y up) to Blender (Z up)
METAL, WOOD, GLASS = {0x35414a, 0x19212b, 0x47616a, 0x844e39}, {0x926338, 0xcba477}, 0x223847
LAMP = {0xfff0d7, 0xeeeecc}
SCALE = {'metal': 3, 'wood': 2, 'concrete': 4, 'glass': 4, 'lamp': 4}
materials = {}
def material(name):
    if name not in materials:
        m = materials[name] = bpy.data.materials.new(name); m.use_nodes = True
    return materials[name]
def linear(c):
    return [((v / 255 + .055) / 1.055) ** 2.4 if v > 10 else v / 255 / 12.92 for v in (c >> 16, c >> 8 & 255, c & 255)]
sets = {k: bmesh.new() for k in SCALE}
for part in data['parts']:
    c = part['c']
    kind = 'glass' if c == GLASS else 'lamp' if c in LAMP else 'metal' if c in METAL else 'wood' if c in WOOD else 'concrete'
    e = part['m']; world = UP @ Matrix([[e[r + 4 * k] for k in range(4)] for r in range(4)])
    piece = bmesh.new()
    if part['t'] == 'BoxGeometry':
        bmesh.ops.create_cube(piece, size=1)
        size = world.to_scale(); piece.transform(world)
        width = min(.022, min(size) * .22)
        # Thin panels and painted markings keep plain edges; nobody can see a 2 mm bevel.
        if min(size) > .05 and kind != 'glass': bmesh.ops.bevel(piece, geom=piece.edges[:], offset=width, segments=2, profile=.6, affect='EDGES')
    else:
        p = part['p']; bmesh.ops.create_cone(piece, cap_ends=True, segments=18, radius1=p['radiusBottom'], radius2=p['radiusTop'], depth=p['height'])
        piece.transform(world @ UP.inverted())
    bmesh.ops.recalc_face_normals(piece, faces=piece.faces)
    uv, tint = piece.loops.layers.uv.new('UVMap'), piece.loops.layers.float_color.new('Color')
    gain = {'metal': 3, 'wood': 2}.get(kind, 1.45); rgb = [min(1, v * gain) for v in linear(c)]
    if kind in ('glass', 'lamp'): rgb = [1, 1, 1]
    s = SCALE[kind]
    for f in piece.faces:
        n = f.normal; f.smooth = True
        for l in f.loops:
            q = l.vert.co
            l[uv].uv = ((q.y if abs(n.x) > .7 else q.x) / s, (q.y if abs(n.z) > .7 else q.z) / s)
            ao = .6 + .4 * min(1, max(0, q.z) / 1.2)
            l[tint] = [v * ao for v in rgb] + [1]
    temp = bpy.data.meshes.new('t'); piece.to_mesh(temp); piece.free(); sets[kind].from_mesh(temp); bpy.data.meshes.remove(temp)
def add(name, bm, mat):
    mesh = bpy.data.meshes.new(name); bm.to_mesh(mesh); bm.free(); mesh.materials.append(material(mat))
    o = bpy.data.objects.new(name, mesh); bpy.context.scene.collection.objects.link(o); mesh.calc_loop_triangles()
    print('LEVEL', name, len(mesh.loop_triangles)); return o
for kind, bm in sets.items():
    if not bm.faces: bm.free(); continue
    o = add(kind, bm, kind)
    w = o.modifiers.new('flat faces, soft edges', 'WEIGHTED_NORMAL'); w.keep_sharp = True
# Power cables
bm = bmesh.new()
for a, b, c in data['cables']:
    a, b, c = [UP @ Vector(v) for v in (a, b, c)]; rings = []
    for i in range(25):
        t = i / 24; p = a * (1 - t) ** 2 + b * 2 * t * (1 - t) + c * t * t
        side = (c - a).cross(Vector((0, 0, 1))).normalized()
        rings.append([bm.verts.new(p + side * math.cos(k * math.tau / 6) * .016 + Vector((0, 0, math.sin(k * math.tau / 6) * .016))) for k in range(6)])
    for r, q in zip(rings, rings[1:]):
        for k in range(6): bm.faces.new((r[k], r[(k + 1) % 6], q[(k + 1) % 6], q[k])).smooth = True
bmesh.ops.recalc_face_normals(bm, faces=bm.faces); add('cable', bm, 'cable')
# Rocky ridges on the horizon
sin, cos = math.sin, math.cos
for j in range(2):
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap'); W, H = 640, 32; grid = []
    for y in range(H + 1):
        t = y / H; row = []
        for x in range(W):
            a = x / W * math.tau
            ridge = 11 + sin(7 * a + j * 2) * 3 + cos(13 * a - j) * 2 + sin(29 * a) * 1.2 + cos(65 * a) * .55
            rock = sin(109 * a + t * 4) * .37 + cos(221 * a - t * 3) * .23 + sin(69 * a + t * 15) * .26
            r = 34 + j * 24 + t * 17 + sin(9 * a) * 3 + rock * 1.55
            row.append(bm.verts.new((r * sin(a), -r * cos(a), t * (ridge + j * 7) + sin(a * 42 + t * 7) * .65 + rock - 1)))
        grid.append(row)
    for y in range(H):
        for x in range(W):
            f = bm.faces.new((grid[y][(x + 1) % W], grid[y][x], grid[y + 1][x], grid[y + 1][(x + 1) % W])); f.smooth = True
            for l, (u, v) in zip(f.loops, ((x + 1, y), (x, y), (x, y + 1), (x + 1, y + 1))): l[uv].uv = (u / W * 36, v / H * 3)
    add(f'ridge{j}', bm, 'ridge')
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', 'outpost.blend'), compress=True)
bpy.ops.export_scene.gltf(filepath=os.path.join(LEVEL, 'outpost.glb'), export_format='GLB', export_apply=True, export_tangents=True, export_vertex_color='ACTIVE', export_all_vertex_colors=True)

# Grass: tapered, curved blades with a dry-to-green colour from root to tip. Height is stored in the texture coordinate for the wind.
bpy.ops.wm.read_factory_settings(use_empty=True); materials.clear(); random.seed(4)
for level, (blades, parts) in enumerate(((46, 4), (20, 2), (9, 1))):
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap'); tint = bm.loops.layers.float_color.new('Color')
    for i in range(blades):
        a, d = random.random() * math.tau, random.random() ** .6 * .24; root = Vector((cos(a) * d, sin(a) * d, -.02))
        lean = Vector((cos(a + random.uniform(-.8, .8)), sin(a + random.uniform(-.8, .8)), 0)) * random.uniform(.04, .2)
        h, w = random.uniform(.16, .4), random.uniform(.004, .0075) * (1 + level * .9); side = Vector((-lean.y, lean.x, 0)).normalized() * w
        dry = random.random(); tip = (.50, .40, .20) if dry < .6 else (.30, .31, .12) if dry < .85 else (.62, .53, .32); rows = []
        for k in range(parts + 1):
            t = k / parts; p = root + lean * t * t + Vector((0, 0, h * (t - .18 * t * t)))
            rows.append([bm.verts.new(p + side * (1 - t * .92)), bm.verts.new(p - side * (1 - t * .92))])
        for k, (r, q) in enumerate(zip(rows, rows[1:])):
            f = bm.faces.new((r[0], r[1], q[1], q[0])); f.smooth = True
            for l, t in zip(f.loops, (k, k, k + 1, k + 1)):
                t /= parts; l[uv].uv = (dry, t); l[tint] = [(.16, .11, .05)[n] * (1 - t) + tip[n] * t for n in range(3)] + [1]
    o = add(f'grass_lod{level}', bm, 'grass')
    # Blades take the light of the ground they grow from.
    o.data.normals_split_custom_set_from_vertices([(0, 0, 1)] * len(o.data.vertices))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', 'grass.blend'), compress=True)
bpy.ops.export_scene.gltf(filepath=os.path.join(HERE, '..', 'assets', 'models', 'grass.glb'), export_format='GLB', export_vertex_color='ACTIVE', export_all_vertex_colors=True)
