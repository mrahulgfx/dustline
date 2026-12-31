"""Shared tools that turn a downloaded gun (art/source/guns/<name>/scene.gltf, CC BY 4.0) into ours. Import them from a script that Blender runs:

    import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); from arsenal import *
    hands('m4a1')                                      # opens the arms (m4a1 for rifles, p226 for pistols) and takes the old gun out
    s = source('ak', scale=.31, at=(0, .1, 0))         # {name: object}, in game space: +Y up, muzzle -Z, one unit is 48 cm. turn=180 when the muzzle points to +Z
    trigger = cut(s['Object_3'], lambda c: c.y < 0)    # takes the loose pieces whose middle passes the test out as an object of their own
    finish('ak', {'body': [...], 'magazine': [...], 'slide': [...], 'sight': [...]}, muzzle=(0, .118, -.965), tone=f, blank={...})
    fitting('reddot', [...], size=1024)                # one thing fixed to a gun, after a fresh() and a source()

`finish` weighs, packs and bakes every texture set into one atlas (2048 colour, 1024 normal, 1024 rough and metal), hangs the parts on the nodes the code moves (NODE), then exports fp_<name> and the light gun_<name> (1024, 512, 512).
`tone(rgb, rough, metal)` gets arrays 0..1 as stored in the files (colour is sRGB) and gives them back, or is one function for each material name; `calm` takes the glare off worn edges, `edges_only` paints over broad bare patches. `blank` maps a material name to boxes (x0, y0, x1, y1 as parts of the picture, y down) whose lettering is painted out.
`relief` deepens the normals (1 as the artist made them); `also` are objects only the light version shows, such as sights that are files of their own in the player's hands.
The shared kit is in arsenal_kit.py (`from arsenal_kit import *`): laser box, cables, slings, lights, rails, covers, grips and the sights as pieces for a gun's body or a `fitting`.
`lens` names objects that become clear glass. Exports go to art/staged (or to the folder in the environment variable ARSENAL_OUT, for trying things out): run textures.py afterwards, which moves them into the game and adds the sockets."""
import bpy, bmesh, math, os
import numpy as np
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); STAGED = os.environ.get('ARSENAL_OUT') or os.path.join(HERE, 'staged'); GUNS = os.path.join(HERE, 'source', 'guns')
UP = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))  # game space to Blender
NODE = {'magazine': 'Magazine', 'slide': 'ChargingHandle'}  # everything else hangs on the gun itself

def game(v): return Vector((v.x, v.z, -v.y))
def corners(o): p = np.array([game(v.co) for v in o.data.vertices]); return p.min(0), p.max(0)
def fresh(): bpy.ops.wm.read_factory_settings(use_empty=True)
def pick(objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
def hands(who='m4a1'):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', f'fp_{who}.blend')); bpy.context.view_layer.update()
    for o in [o for o in bpy.data.objects['Gun_' + who].children_recursive if o.type == 'MESH']: bpy.data.objects.remove(o)
def source(name, scale=1, at=(0, 0, 0), turn=0):
    """Brings the model in with every transform baked into its points and its seams welded (the artist's normals stay)."""
    old = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=os.path.join(GUNS, name, 'scene.gltf')); bpy.context.view_layer.update(); new = [o for o in bpy.data.objects if o not in old]; out = {}
    move = UP @ Matrix.Translation(at) @ Matrix.Rotation(math.radians(turn), 4, 'Y') @ Matrix.Scale(scale, 4) @ UP.inverted()
    for o in [o for o in new if o.type == 'MESH']:
        m = move @ o.matrix_world; o.data = o.data.copy(); [o.data.color_attributes.remove(c) for c in list(o.data.color_attributes)]  # the game multiplies by them
        o.data.transform(m); o.parent = None; o.matrix_world = Matrix(); weld(o)
        for key in (o.name.split('_low')[0], o.name): out.setdefault(key, o)
    for o in [o for o in new if o.type != 'MESH']: bpy.data.objects.remove(o)
    return out
def weld(o, near=1e-5):
    m = o.data; n = np.empty(len(m.loops) * 3, np.float32); m.corner_normals.foreach_get('vector', n); keep = m.attributes.new('kept', 'FLOAT_VECTOR', 'CORNER'); keep.data.foreach_set('vector', n)
    b = bmesh.new(); b.from_mesh(m); bmesh.ops.remove_doubles(b, verts=b.verts, dist=near); b.to_mesh(m); b.free(); restore(m)
def restore(m):
    keep = m.attributes['kept']; n = np.empty(len(m.loops) * 3, np.float32); keep.data.foreach_get('vector', n); m.attributes.remove(keep); m.shade_smooth(); m.normals_split_custom_set(n.reshape(-1, 3).tolist())
def cut(o, test):
    """Loose pieces whose middle (game space) passes the test become an object of their own. `test` gets the middle, the lowest and the highest corner."""
    m = o.data; n = np.empty(len(m.loops) * 3, np.float32); m.corner_normals.foreach_get('vector', n); m.attributes.new('kept', 'FLOAT_VECTOR', 'CORNER').data.foreach_set('vector', n)
    b = bmesh.new(); b.from_mesh(m); b.faces.ensure_lookup_table(); seen, take = set(), set()
    for f in b.faces:
        if f in seen: continue
        piece, todo = [], [f]; seen.add(f)
        while todo:
            g = todo.pop(); piece.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h not in seen: seen.add(h); todo.append(h)
        p = np.array([game(v.co) for g in piece for v in g.verts]); lo, hi = Vector(p.min(0)), Vector(p.max(0))
        if test((lo + hi) / 2, lo, hi): take.update(g.index for g in piece)
    new = o.copy(); new.data = m.copy(); bpy.context.scene.collection.objects.link(new)
    for mesh, gone in ((m, take), (new.data, set(range(len(m.polygons))) - take)):
        c = bmesh.new(); c.from_mesh(mesh); c.faces.ensure_lookup_table(); bmesh.ops.delete(c, geom=[c.faces[i] for i in gone], context='FACES'); c.to_mesh(mesh); c.free(); restore(mesh)
    b.free(); return new
def shape(name, solid, material, patch, density):
    """A piece of our own from a bmesh in game space, painted with the box `patch` (x0, y0, x1, y1, y down) of one of the artist's materials; `density` is that box's width in units."""
    solid.transform(UP); bmesh.ops.recalc_face_normals(solid, faces=solid.faces); uv = solid.loops.layers.uv.new('UVMap'); x0, y0, x1, y1 = patch; k = (x1 - x0) / density
    for f in solid.faces:
        n = [abs(v) for v in f.normal]; a, b = [i for i in range(3) if i != n.index(max(n))]; mid = f.calc_center_median()
        for l in f.loops: q = l.vert.co; l[uv].uv = ((x0 + x1) / 2 + (q[a] - mid[a]) * k, 1 - (y0 + y1) / 2 + (q[b] - mid[b]) * k)
    m = bpy.data.meshes.new(name); solid.to_mesh(m); solid.free(); m.materials.append(material); o = bpy.data.objects.new(name, m); bpy.context.scene.collection.objects.link(o); m.shade_smooth(); pick([o])
    o.modifiers.new('t', 'TRIANGULATE'); bpy.ops.object.modifier_apply(modifier='t'); w = o.modifiers.new('n', 'WEIGHTED_NORMAL'); w.keep_sharp = True; bpy.ops.object.modifier_apply(modifier='n'); return o
def bar(outline, width, x=0, bevel=.0012):
    """A bevelled plate from its side outline [(z, y), ...], as a bmesh for `shape`."""
    b = bmesh.new(); f = b.faces.new([b.verts.new((x - width / 2, y, z)) for z, y in outline]); r = bmesh.ops.extrude_face_region(b, geom=[f]); bmesh.ops.translate(b, verts=[v for v in r['geom'] if isinstance(v, bmesh.types.BMVert)], vec=(width, 0, 0))
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    if bevel: bmesh.ops.bevel(b, geom=b.edges[:], offset=bevel, segments=1, affect='EDGES', clamp_overlap=True)
    return b

def pixels(i): w, h = i.size; a = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(a); return a.reshape(h, w, 4)[..., :3].copy()  # rows from the bottom, as uv
def image(name, a, colour):
    h, w = a.shape[:2]; i = bpy.data.images.new(name, w, h); i.colorspace_settings.name = 'sRGB' if colour else 'Non-Color'; i.pixels.foreach_set(np.dstack([np.clip(a, 0, 1), np.ones((h, w))]).astype(np.float32).ravel()); i.pack(); return i
def half(a): return (a[::2, ::2] + a[1::2, ::2] + a[::2, 1::2] + a[1::2, 1::2]) / 4
def calm(rgb, start=.3, keep=.3):
    """Worn edges lose most of their glare; colours stay."""
    top = rgb.max(2, keepdims=True); grey = np.clip(1 - (top - rgb.min(2, keepdims=True)) / np.maximum(top, .01) * 3, 0, 1); less = np.where(top > start, (start + (top - start) * keep) / np.maximum(top, .01), 1); return rgb * (1 + (less - 1) * grey)
def edges_only(rgb, rough, metal, dark=.2, size=9):
    """Bare metal stays where it is worn along edges and in scratches; broad bare patches get the finish of the rest."""
    top = rgb.max(2); grey = top - rgb.min(2) < top * .2; wide = np.where(grey, top, 0)
    for a in (0, 1): sums = np.cumsum(np.concatenate([np.take(wide, range(-size, 0), a), wide, np.take(wide, range(size), a)], a), a, np.float64); n = wide.shape[a]; wide = (np.take(sums, range(2 * size, 2 * size + n), a) - np.take(sums, range(n), a)) / (2 * size)
    k = np.clip((wide - .34) / .12, 0, 1) * grey; return rgb * (1 - k + k * dark / np.maximum(top, .05))[..., None], rough * (1 - k) + np.maximum(rough, .48) * k, metal
def sets_of(material, tone, blank):
    """Colour, normal and (1, rough, metal) of one of the artist's materials."""
    base = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); found = {}
    for key, socket in (('c', 'Base Color'), ('n', 'Normal'), ('r', 'Roughness')):
        todo = [l.from_node for l in base.inputs[socket].links]
        while todo:
            n = todo.pop()
            if n.type == 'TEX_IMAGE': found[key] = pixels(n.image); break
            todo += [l.from_node for i in n.inputs for l in i.links]
    size = max([a.shape[0] for a in found.values()] or [64]); fill = {'c': base.inputs['Base Color'].default_value[:3], 'n': (.5, .5, 1), 'r': (1, base.inputs['Roughness'].default_value, base.inputs['Metallic'].default_value)}
    c, n, r = (found.get(k, np.broadcast_to(np.array(fill[k], np.float32), (size, size, 3)).copy()) for k in 'cnr')
    if r[..., 0].std() > .03: r[..., 0] = np.clip(.45 + .55 * r[..., 0], .45, 1.0)  # keep artist baked AO without crushing dark crevices
    for x0, y0, x1, y1 in blank:
        # Lettering: each row runs straight from the left edge of the box to the right one, with the grain of its surroundings.
        for a in (c, n, r): h, w = a.shape[:2]; ya, yb, xa, xb = int((1 - y1) * h), int((1 - y0) * h), int(x0 * w), int(x1 * w); t = np.linspace(0, 1, xb - xa)[None, :, None]; a[ya:yb, xa:xb] = a[ya:yb, max(0, xa - 6):xa].mean(1, keepdims=True) * (1 - t) + a[ya:yb, xb:xb + 6].mean(1, keepdims=True) * t
    if isinstance(tone, dict): tone = tone.get(material.name.split('.')[0])
    if tone and material.name != 'kit': c, r[..., 1], r[..., 2] = tone(c, r[..., 1], r[..., 2])
    return c, n, r
def pack(objs, weight, gap):
    """Lays the pieces of every picture out side by side, equally sharp on the gun. Pieces that share their paint go on sharing it. (Blender's own packing takes minutes here.)"""
    slots, places = {}, []
    for o in objs:
        m = o.data; n = len(m.loops); uv = np.empty(n * 2, np.float32); m.uv_layers['from'].uv.foreach_get('vector', uv); uv = uv.reshape(-1, 2).astype(np.float64); above = list(range(n)); first = {}
        def top(i):
            while above[i] != i: above[i] = above[above[i]]; i = above[i]
            return i
        for f in m.polygons:
            a = top(f.loop_start)
            for i in f.loop_indices: b = top(first.setdefault((m.loops[i].vertex_index, *np.round(uv[i], 5)), i)); above[top(i)] = above[b] = a; a = top(a)
        pieces = {}
        for f in m.polygons: pieces.setdefault(top(f.loop_start), []).append(f)
        for faces in pieces.values():
            at = np.array([i for f in faces for i in f.loop_indices]); q = uv[at]; lo, hi = q.min(0), q.max(0); flat = 0; tile = m.materials[faces[0].material_index].name == 'kit'
            for f in faces: x, y = uv[list(f.loop_indices)].T; flat += abs(np.dot(x, np.roll(y, 1)) - np.dot(y, np.roll(x, 1))) / 2
            if tile: lo = np.floor(q.mean(0) * 4) / 4; hi = lo + .25  # a whole tile of the kit's paint, shared by everything that wears it
            k = .18 * 4 * weight.get('kit', 1) if tile else min(math.sqrt(sum(f.area for f in faces) / max(flat, 1e-9)), 40) * weight.get(o, 1); key = (m.materials[faces[0].material_index].name, *np.round(np.r_[lo, hi], 3)); slots[key] = max(slots.get(key, (0,))[0], k), hi - lo; places.append((o, at, lo, key))
    order = sorted(slots, key=lambda s: -slots[s][0] * slots[s][1][1])
    def lay(s):
        x = y = gap; row = 0; out = {}
        for key in order:
            w, h = slots[key][0] * s * slots[key][1] + gap
            if x + w > 1: x, y, row = gap, y + row, 0
            if x + w > 1 or y + h > 1: return None
            out[key] = np.array((x, y)); x += w; row = max(row, h)
        return out
    low, high = 0, 10
    for _ in range(24): mid = (low + high) / 2; low, high = (mid, high) if lay(mid) else (low, mid)
    where = lay(low); new = {o: np.empty((len(o.data.loops), 2), np.float32) for o in objs}
    for o, at, lo, key in places: new[o][at] = where[key]
    for o in objs:
        uv = np.empty(len(o.data.loops) * 2, np.float32); o.data.uv_layers['from'].uv.foreach_get('vector', uv); uv = uv.reshape(-1, 2)
        for p, at, lo, key in places:
            if p is o: new[o][at] += (uv[at] - lo) * slots[key][0] * low
        o.data.uv_layers['UVMap'].uv.foreach_set('vector', new[o].ravel())
def bake(name, objs, size=2048, tone=None, blank={}, weight={}, small=2, relief=1):
    """Packs all of them into one picture and gives them one material. `weight` maps an object to how sharp it should be against the others."""
    for o in objs:
        m = o.data; u = m.uv_layers.active or m.uv_layers.new(name='UVMap'); a = np.empty(len(m.loops) * 2, np.float32); u.uv.foreach_get('vector', a)
        for l in list(m.uv_layers)[::-1]: m.uv_layers.remove(l)
        for k in ('from', 'UVMap'): m.uv_layers.new(name=k).uv.foreach_set('vector', a)
        m.uv_layers.active = m.uv_layers['UVMap']; m.uv_layers['UVMap'].active_render = True
    pack(objs, weight, 4 / size)
    made = [np.zeros((size, size, 3), np.float32) for _ in range(3)]; full = np.zeros((size, size), bool); know = {}
    for o in objs:
        m = o.data; m.calc_loop_triangles(); n = len(m.loop_triangles); tri = np.empty(n * 3, np.int32); m.loop_triangles.foreach_get('loops', tri); kind = np.empty(n, np.int32); m.loop_triangles.foreach_get('material_index', kind); uv = []
        for k in ('UVMap', 'from'): a = np.empty(len(m.loops) * 2, np.float32); m.uv_layers[k].uv.foreach_get('vector', a); uv.append(a.reshape(-1, 2)[tri].reshape(-1, 3, 2).astype(np.float64))
        for new, old, k in zip(*uv, kind):
            material = m.materials[k]
            if material.name not in know: know[material.name] = sets_of(material, tone, blank.get(material.name.split('.')[0], ()))
            p = new * size - .5; lo = np.maximum(np.floor(p.min(0)).astype(int) - 1, 0); hi = np.minimum(np.ceil(p.max(0)).astype(int) + 2, size); d = (p[1] - p[0])[0] * (p[2] - p[0])[1] - (p[1] - p[0])[1] * (p[2] - p[0])[0]
            if abs(d) < 1e-9 or (hi <= lo).any(): continue
            y, x = np.mgrid[lo[1]:hi[1], lo[0]:hi[0]]; b = ((x - p[0, 0]) * (p[2, 1] - p[0, 1]) - (y - p[0, 1]) * (p[2, 0] - p[0, 0])) / d; c = ((p[1, 0] - p[0, 0]) * (y - p[0, 1]) - (p[1, 1] - p[0, 1]) * (x - p[0, 0])) / d
            # Half a pixel over every edge, so that no seam shows.
            over = .75 * np.linalg.norm(p - np.roll(p, 1, 0), axis=1).max() / abs(d); inside = (b > -over) & (c > -over) & (b + c < 1 + over)
            if not inside.any(): continue
            y, x, b, c = y[inside], x[inside], b[inside][:, None], c[inside][:, None]; q = old[0] * (1 - b - c) + old[1] * b + old[2] * c
            for to, a in zip(made, know[material.name]):
                h, w = a.shape[:2]; s = q * (w, h) - .5; i = np.floor(s).astype(int); f = s - i; g = lambda dx, dy: a[(i[:, 1] + dy) % h, (i[:, 0] + dx) % w]; to[y, x] = (g(0, 0) * (1 - f[:, :1]) + g(1, 0) * f[:, :1]) * (1 - f[:, 1:]) + (g(0, 1) * (1 - f[:, :1]) + g(1, 1) * f[:, :1]) * f[:, 1:]
            full[y, x] = True
    print('ATLAS', name, f'{full.mean():.0%} used')
    for _ in range(12):  # the paint runs on past the edges, for the smaller pictures
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            near = np.roll(full, (dy, dx), (0, 1)) & ~full
            for a in made: a[near] = np.roll(a, (dy, dx), (0, 1))[near]
            full |= near
    c, n, r = made; n[..., :2] = .5 + (n[..., :2] - .5) * relief
    for a, flat in ((c, (.1, .1, .1)), (n, (.5, .5, 1)), (r, (1, .6, 0))): a[~full] = flat
    paint = (c, *(half(a) if small == 2 else a for a in (n, r)))
    material = dressed(name, *paint)
    for o in objs: o.data.uv_layers.remove(o.data.uv_layers['from']); o.data.materials.clear(); o.data.materials.append(material); o.data.polygons.foreach_set('material_index', [0] * len(o.data.polygons))
    return paint
def gltf_ao_node(tree):
    """Creates or reuses Blender's glTF Material Output group so Occlusion exports into the GLB."""
    ng = bpy.data.node_groups.get('glTF Material Output')
    if not ng:
        ng = bpy.data.node_groups.new('glTF Material Output', 'ShaderNodeTree')
        ng.interface.new_socket('Occlusion', in_out='INPUT', socket_type='NodeSocketFloat')
    n = tree.nodes.new('ShaderNodeGroup'); n.node_tree = ng; return n
def dressed(name, c, n, r):
    n = n * 2 - 1; n = n / np.maximum(np.linalg.norm(n, axis=2, keepdims=True), .01) * .5 + .5
    m = bpy.data.materials.new('gun_' + name); m.use_nodes = True; t, l = m.node_tree.nodes, m.node_tree.links; p = t['Principled BSDF']
    def tex(i): x = t.new('ShaderNodeTexImage'); x.image = i; return x.outputs[0]
    l.new(tex(image(name + '_color', c, True)), p.inputs['Base Color']); s = t.new('ShaderNodeSeparateColor'); l.new(tex(image(name + '_rough', r, False)), s.inputs[0]); l.new(s.outputs[1], p.inputs['Roughness']); l.new(s.outputs[2], p.inputs['Metallic'])
    if r[..., 0].std() > .02: ao = gltf_ao_node(m.node_tree); l.new(s.outputs[0], ao.inputs['Occlusion'])
    b = t.new('ShaderNodeNormalMap'); l.new(tex(image(name + '_normal', n, False)), b.inputs[1]); l.new(b.outputs[0], p.inputs['Normal']); return m
def _upscale2(a):
    """Clean bilinear 2x upscale of an (H, W, C) float32 image."""
    h, w, c = a.shape; y = np.linspace(0, h - 1, h * 2, dtype=np.float32); x = np.linspace(0, w - 1, w * 2, dtype=np.float32)
    y0, x0 = np.floor(y).astype(int), np.floor(x).astype(int); y1, x1 = np.minimum(y0 + 1, h - 1), np.minimum(x0 + 1, w - 1)
    fy, fx = (y - y0)[:, None, None], (x - x0)[None, :, None]
    return (a[y0][:, x0] * (1 - fx) + a[y0][:, x1] * fx) * (1 - fy) + (a[y1][:, x0] * (1 - fx) + a[y1][:, x1] * fx) * fy
def polish_arms(upscale=False):
    """Fixes FPArms broken AO (0.02/0.1 median), removes waxy metallic sheen, and exports lossless PBR with fabric/leather micro-detail."""
    m = bpy.data.materials.get('arms')
    if not m or not m.use_nodes: return
    t, l = m.node_tree.nodes, m.node_tree.links; p = next(n for n in t if n.type == 'BSDF_PRINCIPLED')
    imgs = {n.image.name: n.image for n in t if n.type == 'TEX_IMAGE' and n.image}
    ic, ir, ino = imgs.get('Image_0'), imgs.get('AO-Image_1'), imgs.get('Image_2')
    if not (ic and ir and ino): return
    c, r, n = (pixels(ic), pixels(ir), pixels(ino))
    if upscale: c, r, n = _upscale2(c), _upscale2(r), _upscale2(n)
    H, W = c.shape[:2]; g = np.random.default_rng(23); pitch = 7 if upscale else 4
    y, x = np.mgrid[0:H, 0:W]
    weave = (np.cos(x * (math.tau / pitch)) + np.cos(y * (math.tau / pitch))) * .035
    grain = g.normal(0, .042, (H // 2, W // 2)).astype(np.float32); grain = np.repeat(np.repeat(grain, 2, 0), 2, 1)
    hmap = weave + grain
    dx = np.roll(hmap, -1, 1) - np.roll(hmap, 1, 1); dy = np.roll(hmap, -1, 0) - np.roll(hmap, 1, 0)
    nx = (n[..., 0] * 2 - 1) * 1.15 + dx * .55; ny = (n[..., 1] * 2 - 1) * 1.15 + dy * .55
    nz = np.sqrt(np.clip(1 - nx * nx - ny * ny, .04, 1))
    n_out = np.dstack([np.clip(nx * .5 + .5, 0, 1), np.clip(ny * .5 + .5, 0, 1), nz * .5 + .5])
    c_out = np.clip(c * 1.08 + grain[..., None] * .018, 0, 1)
    luma = c_out @ np.array([.3, .59, .11], np.float32)
    ao_out = np.clip(.64 + .36 * np.clip((luma - .06) / .22, 0, 1), .62, 1.0)
    rough_out = np.clip(.56 + .36 * np.clip((r[..., 1] - .30) / .55, 0, 1) + grain * .35, .52, .94)
    r_out = np.dstack([ao_out, rough_out, np.zeros((H, W), np.float32)])
    for node in list(t):
        if node.type not in ('OUTPUT_MATERIAL', 'BSDF_PRINCIPLED'): t.remove(node)
    p.inputs['Specular IOR Level'].default_value = .22; p.inputs['Metallic'].default_value = 0.0
    def tex(i): x = t.new('ShaderNodeTexImage'); x.image = i; return x.outputs[0]
    l.new(tex(image('arms_color', c_out, True)), p.inputs['Base Color'])
    s = t.new('ShaderNodeSeparateColor'); l.new(tex(image('arms_orm', r_out, False)), s.inputs[0])
    l.new(s.outputs[1], p.inputs['Roughness']); l.new(s.outputs[2], p.inputs['Metallic'])
    ao = gltf_ao_node(m.node_tree); l.new(s.outputs[0], ao.inputs['Occlusion'])
    b = t.new('ShaderNodeNormalMap'); l.new(tex(image('arms_normal', n_out, False)), b.inputs[1]); l.new(b.outputs[0], p.inputs['Normal'])
def clear(objs):
    """Glass one looks through."""
    m = bpy.data.materials.new('gun_lens'); m.use_nodes = True; p = m.node_tree.nodes['Principled BSDF']; p.inputs['Base Color'].default_value = (.3, .5, .6, 1); p.inputs['Alpha'].default_value = .06; p.inputs['Roughness'].default_value = .05; m.surface_render_method = 'BLENDED'
    for o in objs: o.data.materials.clear(); o.data.materials.append(m)
def join(objs, name):
    pick(objs); len(objs) > 1 and bpy.ops.object.join(); o = bpy.context.view_layer.objects.active; o.name = o.data.name = name; o.data.calc_loop_triangles(); print('GUN', name, len(o.data.loop_triangles), *(tuple(round(float(x), 3) for x in c) for c in corners(o))); return o
def export(name, lossless=False):
    os.makedirs(STAGED, exist_ok=True); part = os.path.join(STAGED, name + '.part.glb')
    fmt = 'AUTO' if lossless else 'JPEG'
    bpy.ops.export_scene.gltf(filepath=part, export_format='GLB', export_image_format=fmt, export_image_quality=94, export_tangents=True, export_yup=True); os.replace(part, os.path.join(STAGED, name + '.glb'))
def save(name): bpy.ops.file.pack_all(); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', name + '.blend'), compress=True)
def tidy(keep):
    for o in [o for o in bpy.data.objects if o not in keep]: bpy.data.objects.remove(o)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
def finish(name, parts, muzzle, who='m4a1', tone=None, blank={}, weight={}, tris=6500, far=(), also=(), relief=1, blend=None, small=2, lossless=False):
    """Bakes, hangs the parts on their nodes and exports both versions. `far` are objects the light version does without; `blend` is the file's name when fp_<name> is taken."""
    objs = [o for v in parts.values() for o in v]; paint = bake(name, objs + list(also), tone=tone, blank=blank, weight=weight, small=small, relief=relief); find = bpy.data.objects.get; bpy.context.view_layer.update()
    light = {k: [o.copy() for o in v if o not in far] for k, v in parts.items()}; light['body'] += [o.copy() for o in also]
    for o in (o for v in light.values() for o in v): o.data = o.data.copy(); bpy.context.scene.collection.objects.link(o)
    for o in also: bpy.data.objects.remove(o)
    for part, v in parts.items(): o = join(v, f'{name}_{part}_gun'); up = find(NODE.get(part, 'Gun_' + who)); o.parent = up; o.matrix_parent_inverse = up.matrix_world.inverted()
    socket = find('MuzzleSocket'); m = socket.matrix_world.copy(); m.translation = UP @ Vector(muzzle); socket.matrix_world = m; find('FP_' + who).name = 'FP_' + name
    apart = [o for v in light.values() for o in v]
    for o in apart: bpy.context.scene.collection.objects.unlink(o)
    # Keep the moving parts and sights intact. Only simplify the fixed body.
    body = find(name + '_body_gun')
    if body is not None:
        budget = 45000 - sum(len(o.data.loop_triangles) for o in bpy.context.scene.objects if o.type == 'MESH' and o != body and o.name != 'FPArms')
        if len(body.data.loop_triangles) > budget > 0:
            d = body.modifiers.new('budget', 'DECIMATE')
            d.ratio = (budget - 10) / len(body.data.loop_triangles)
            d.use_collapse_triangulate = True
            pick([body])
            bpy.ops.object.modifier_apply(modifier=d.name)
    export('fp_' + name, lossless=lossless); save(blend or 'fp_' + name)
    for o in apart: bpy.context.scene.collection.objects.link(o)
    tidy(apart); body = join([o for k, v in light.items() if k != 'magazine' for o in v], 'rifle_body'); two = [body, join(light['magazine'], 'rifle_magazine')] if light.get('magazine') else [body]
    count = sum(len(o.data.loop_triangles) for o in two); c, n, r = paint; m = dressed(name, half(c), half(n), half(r))
    for o in two:
        d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = min(1, tris / count); d.use_collapse_triangulate = True; pick([o]); bpy.ops.object.modifier_apply(modifier='fewer'); o.data.materials.clear(); o.data.materials.append(m); o.data.calc_loop_triangles(); print('GUN world', o.name, len(o.data.loop_triangles))
    bpy.ops.outliner.orphans_purge(do_recursive=True); export('rifle' if name == 'm4a1' else 'gun_' + name, lossless=lossless)
def fitting(name, objs, size=1024, lens=(), tone=None, blank={}, weight={}, relief=1, small=2, lossless=False):
    """One thing that is fixed to guns, in a file of its own."""
    objs = [o for o in objs if o not in lens]; bake(name, objs, size, tone, blank, weight, small=small, relief=relief); keep = [join(objs, name + '_gun')]
    if lens: clear(lens); keep.append(join(list(lens), name + '_lens'))
    tidy(keep); export(name, lossless=lossless); save(name)
