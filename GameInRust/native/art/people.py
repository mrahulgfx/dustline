"""Build the Dustline cast and uniforms on the shared animation rig.
Run: blender --background --factory-startup --python native/art/people.py -- [arctic seven kestrel elena tanya farah soren hale], then textures.py"""
import bpy, bmesh, math, os, random, sys
import numpy as np
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, 'staged'); os.makedirs(OUT, exist_ok=True)
only = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['arctic', 'seven', 'kestrel', 'elena', 'tanya', 'farah', 'soren', 'hale']

def patches(n, cells, seed):
    """Soft blotches, 0 to 1, that repeat at the edges."""
    g = np.random.default_rng(seed).random((cells, cells)); t = np.arange(n) * cells / n; i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells
    row = lambda a: g[a][:, i] * (1 - f) + g[a][:, j] * f
    return row(i) * (1 - f)[:, None] + row(j) * f[:, None]
def repaint(image, look):
    w, h = image.size; p = np.empty(w * h * 4, np.float32); image.pixels.foreach_get(p); p = p.reshape(h, w, 4)
    p[..., :3] = np.clip(look(p[..., :3], w), 0, 1); image.pixels.foreach_set(p.ravel()); image.update(); image.pack()
def colour_of(material):
    """The picture that paints a material."""
    link = material.node_tree.nodes['Principled BSDF'].inputs['Base Color'].links
    node = link[0].from_node if link else None
    while node and node.type != 'TEX_IMAGE': node = next((i.links[0].from_node for i in node.inputs if i.links), None)
    return node and node.image
grey = lambda c: c @ np.array([.3, .59, .11], np.float32)
def cloth(dark, light, blotch=None, amount=0.):
    """Keeps the folds and wear of the cloth and gives it a new colour, with blotches of another."""
    def look(c, n):
        g = grey(c); v = np.clip((g - np.percentile(g, 3)) / max(.04, np.percentile(g, 97) - np.percentile(g, 3)), 0, 1)[..., None]
        out = np.array(dark) * (1 - v) + np.array(light) * v
        if blotch: m = np.clip((patches(n, 9, 4) * .6 + patches(n, 23, 5) * .4 - .52) * 9, 0, 1)[..., None] * amount; out = out * (1 - m) + np.array(blotch) * (.7 + .5 * v) * m
        return out
    return look
def dress(looks):
    done = set()
    for m in bpy.data.materials:
        look = next((l for k, l in looks.items() if k == m.name), looks.get('*')); image = m.node_tree and m.node_tree.nodes.get('Principled BSDF') and colour_of(m)
        if image and look and image.name not in done: done.add(image.name); repaint(image, look)
def face(keep):
    """The mask changes, the eyes stay: skin is much redder than cloth."""
    def look(c, n):
        skin = np.clip((c[..., 0] - c[..., 2] - .12) * 9, 0, 1)[..., None]
        return keep(c, n) * (1 - skin) + c * skin
    return look

def add(o, bm, material, bone):
    """Joins a new piece to a body and hangs it on one bone, or on several by height: [(bone, z)...], or as a function of the place says: {bone: share}."""
    mesh = bpy.data.meshes.new('piece'); bm.to_mesh(mesh); bm.free(); mesh.materials.append(material); mesh.shade_smooth()
    p = bpy.data.objects.new('piece', mesh); bpy.context.scene.collection.objects.link(p); p.matrix_world = o.matrix_world.copy(); arm = o.find_armature(); back = arm.matrix_world.inverted()
    # The piece is shaped on the posed body, but a skin is stored unposed: each point goes back the way its bones will bring it.
    pose = lambda n: arm.matrix_world @ arm.pose.bones[n].matrix @ arm.data.bones[n].matrix_local.inverted() @ back
    names = {g.name for g in o.vertex_groups}
    for v in mesh.vertices:
        z = v.co.z; whole = Matrix.Diagonal((0, 0, 0, 0)); spots = bone if isinstance(bone, list) else [(bone, 0)]
        if callable(bone): shares = bone(v.co)
        else: near = sorted(spots, key=lambda b: abs(b[1] - z))[:2]; gaps = [abs(b[1] - z) + 1e-4 for b in near]; shares = {b: 1 if len(near) == 1 else gaps[1 - k] / sum(gaps) for k, (b, _) in enumerate(near)}
        for b, share in shares.items():
            full = next(n for n in names if b in n); g = p.vertex_groups.get(full) or p.vertex_groups.new(name=full)
            g.add([v.index], share, 'REPLACE'); whole += pose(full) * share
        v.co = o.matrix_world.inverted() @ whole.inverted() @ v.co
    bpy.ops.object.select_all(action='DESELECT'); p.select_set(True); o.select_set(True); bpy.context.view_layer.objects.active = o; bpy.ops.object.join()
def plain(name, c, rough=.9):
    m = bpy.data.materials.new(name); m.use_nodes = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*[((v / 255 + .055) / 1.055) ** 2.4 for v in (c >> 16, c >> 8 & 255, c & 255)], 1); b.inputs['Roughness'].default_value = rough; return m
def rings(rows, n=28):
    """A tube through rings (centre, half width, half depth), open at both ends."""
    b = bmesh.new(); vs = [[b.verts.new(Vector(c) + Vector((rx * math.cos(k * math.tau / n), ry * math.sin(k * math.tau / n), dz * math.sin(k * math.tau / n)))) for k in range(n)] for c, rx, ry, dz in rows]
    for p, q in zip(vs, vs[1:]):
        for k in range(n): b.faces.new((p[k], p[(k + 1) % n], q[(k + 1) % n], q[k]))
    bmesh.ops.recalc_face_normals(b, faces=b.faces); return b

def under(o, rows, pts):
    """Tucks the body into the coat and takes away what the coat always hides. Returns how the coat hangs: on the same bones as the cloth right under it, so that no step or kneel brings that through."""
    arm = o.find_armature(); back = arm.matrix_world.inverted(); names = {g.index: g.name for g in o.vertex_groups}; body = {}
    pose = {i: arm.matrix_world @ arm.pose.bones[n].matrix @ arm.data.bones[n].matrix_local.inverted() @ back for i, n in names.items() if n in arm.pose.bones}
    for v in o.data.vertices:
        held = {g.group: g.weight for g in v.groups if g.weight > .001}
        if .6 < pts[v.index].z < 1.25 and held and all(any(k in names[g] for k in ('Hips', 'Spine', 'UpLeg', 'Leg_')) for g in held): t = sum(held.values()); body[v.index] = {g: w / t for g, w in held.items()}
    at = np.array([pts[i] for i in body]); kinds = sorted({g for h in body.values() for g in h}); share = np.array([[h.get(g, 0) for g in kinds] for h in body.values()])
    def near(c):
        d = ((at - np.array(c)) ** 2).sum(1); w = np.exp((d.min() - d) / (2 * .035 ** 2)) @ share; best = np.argsort(-w)[:4]
        return {kinds[k]: float(w[k] / w[best].sum()) for k in best if w[k] > 0}
    table = np.array([(z, x, y, rx, ry) for (x, y, z), rx, ry, _ in rows][::-1]); hem, rim = table[0, 0], table[-1, 0]
    for i, own in body.items():
        p = pts[i]; x, y, rx, ry = (float(np.interp(p.z, table[:, 0], table[:, k])) for k in range(1, 5)); far = math.hypot((p.x - x) / rx, (p.y - y) / ry)
        # Free again 6 cm beyond either edge, so nothing looks laced in.
        out = max(hem - p.z, p.z - rim, 0) / .06
        if out >= 1: continue
        room = .88 + out * .27; k = min(1, room / max(far, 1e-6)); q = Vector((x + (p.x - x) * k, y + (p.y - y) * k, p.z))
        # Moves as the coat over it does
        c = near((x + (p.x - x) / max(far, 1e-6), y + (p.y - y) / max(far, 1e-6), p.z)); held = {g: own.get(g, 0) * out + c.get(g, 0) * (1 - out) for g in {*own, *c}}
        held = dict(sorted(held.items(), key=lambda h: -h[1])[:4]); t = sum(held.values())
        for g in own: o.vertex_groups[g].remove([i])
        for g, w in held.items(): o.vertex_groups[g].add([i], w / t, 'REPLACE')
        o.data.vertices[i].co = o.matrix_world.inverted() @ sum((pose[g] * (w / t) for g, w in held.items()), Matrix.Diagonal((0, 0, 0, 0))).inverted() @ q
    hidden = {i for i in body if hem + .07 < pts[i].z < rim - .04}; b = bmesh.new(); b.from_mesh(o.data); gone = [f for f in b.faces if all(v.index in hidden for v in f.verts)]; print('UNDER', o.name, len(body), 'faces gone', len(gone)); assert gone
    bmesh.ops.delete(b, geom=gone, context='FACES'); b.to_mesh(o.data); b.free()
    return lambda c: {names[g]: w for g, w in near(c).items()}
def civil(coat, scarf, hair, hat=None, fur=None, cap=None, trim=None):
    """No armour and no pouches: a coat to the thigh and a scarf over the mouth; a woollen hat, a fur hood or an officer's cap if they have a colour."""
    gear = {'Mil_Suit_Pads__R5', 'Mil_Suit_R5_Puches', 'Mil_Suit_R5__Plate', 'GreenCap', 'HeadphonesT'}
    mats = [plain('parka', coat), plain('fur', fur or 0), plain('hat', hat or 0), plain('scarf', scarf), plain('hair', hair, .6), plain('cap', cap or 0, .7), plain('trim', trim or 0, .4), plain('visor', 0x101112, .25)]
    for o in [o for o in bpy.data.objects if o.name.startswith('soldier_lod')]:
        slots = [m.name.split('.')[0] for m in o.data.materials]; b = bmesh.new(); b.from_mesh(o.data)
        bmesh.ops.delete(b, geom=[f for f in b.faces if slots[f.material_index] in gear], context='FACES')
        # A slighter build than the soldiers: the cloth is drawn in, the hands, head and boots stay.
        b.normal_update(); world = o.matrix_world; scale = world.to_scale().x; held = b.verts.layers.deform.active; hands = {g.index for g in o.vertex_groups if 'LeftHand' in g.name or 'RightHand' in g.name}
        for v in b.verts:
            z = (world @ v.co).z
            # The end of the sleeve belongs to the hand by degrees, so no step shows at the wrist.
            if .2 < z < 1.5: v.co -= v.normal * (.017 if z > .95 else .012) / scale * (1 - min(1, sum(w for g, w in v[held].items() if g in hands)))
        b.to_mesh(o.data); b.free()
        # Where the body is: measured, not guessed.
        bpy.context.view_layer.update(); shown = o.evaluated_get(bpy.context.evaluated_depsgraph_get()); pts = [shown.matrix_world @ v.co for v in shown.data.vertices]; head = [p.x for p in pts if p.z > 1.62]; middle = (min(head) + max(head)) / 2; ring = lambda z, w: [p for p in pts if abs(p.z - z) < .02 and abs(p.x - middle) < w]
        size = lambda z, w: (lambda q: ((max(p.x for p in q) + min(p.x for p in q)) / 2, (max(p.y for p in q) + min(p.y for p in q)) / 2, (max(p.x for p in q) - min(p.x for p in q)) / 2, (max(p.y for p in q) - min(p.y for p in q)) / 2))(ring(z, w))
        rows = []
        for z, w, more in ((1.165, .2, .016), (1.12, .2, .016), (1.04, .21, .018), (.97, .23, .022), (.88, .24, .024), (.79, .25, .026), (.775, .25, .012)): x, y, rx, ry = size(z, w); rows.append(((x, y, z), min(max(rx, .15), .205) + more, min(max(ry, .1), .152) + more, 0))
        # Close rings, so that it bends at the hip
        fine = [rows[0]]
        for p, q in zip(rows, rows[1:]):
            n = max(1, round((p[0][2] - q[0][2]) / .03)); fine += [(tuple(a + (b - a) * k / n for a, b in zip(p[0], q[0])), *(a + (b - a) * k / n for a, b in zip(p[1:], q[1:]))) for k in range(1, n + 1)]
        add(o, rings(fine), mats[0], under(o, rows, pts))
        x, y, rx, ry = size(1.77, .2)
        if cap:
            # The band, the stiff crown that rises in front, the peak and the badge
            add(o, rings([((x, y, 1.757), rx + .010, ry + .012, -.014), ((x, y, 1.757), rx + .016, ry + .018, -.014), ((x, y, 1.80), rx + .017, ry + .019, -.016)]), mats[6], 'Head_')
            add(o, rings([((x, y, 1.80), rx + .017, ry + .019, -.016), ((x, y, 1.835), rx + .052, ry + .05, -.03), ((x, y, 1.85), rx + .05, ry + .048, -.032), ((x, y, 1.858), rx * .6, ry * .6, -.02), ((x, y, 1.86), .01, .01, 0)]), mats[5], 'Head_')
            b = bmesh.new(); rows = []
            for r, z in ((0, 1.765), (.03, 1.757), (.055, 1.742), (.056, 1.738), (.0, 1.757)): rows.append([b.verts.new((x + (rx + .012 + r * .5) * math.sin(a), y - (ry + .012 + r) * math.cos(a), z - .006 * math.cos(a))) for a in [math.radians(-62 + k * 124 / 14) for k in range(15)]])
            for p, q in zip(rows, rows[1:]):
                for k in range(14): b.faces.new((p[k], p[k + 1], q[k + 1], q[k]))
            bmesh.ops.recalc_face_normals(b, faces=b.faces); add(o, b, mats[7], 'Head_')
            b = bmesh.new(); bmesh.ops.create_uvsphere(b, u_segments=12, v_segments=8, radius=.016, matrix=Matrix.Translation((x, y - ry - .032, 1.818)) @ Matrix.Diagonal((1, .4, 1.2, 1))); add(o, b, mats[6], 'Head_')
        if hat: add(o, rings([((x, y, 1.752), rx + .012, ry + .010, -.012), ((x, y, 1.758), rx + .021, ry + .02, -.012), ((x, y, 1.792), rx + .02, ry + .019, -.012), ((x, y, 1.797), rx + .011, ry + .011, -.008), ((x, y, 1.83), rx * .95 + .01, ry * .95 + .01, 0), ((x, y, 1.862), rx * .74, ry * .74, 0), ((x, y, 1.88), rx * .4, ry * .4, 0), ((x, y, 1.885), .01, .01, 0)]), mats[2], 'Head_')
        if not hat and not cap:
            # Hair drawn back into a knot
            add(o, rings([((x, y + .012, 1.70), rx + .004, ry + .004, .03), ((x, y + .008, 1.75), rx + .012, ry + .012, .0), ((x, y + .006, 1.80), rx + .012, ry + .012, -.012), ((x, y + .006, 1.84), rx * .92, ry * .92, -.01), ((x, y + .006, 1.868), rx * .66, ry * .66, 0), ((x, y + .006, 1.882), .01, .01, 0)]), mats[4], 'Head_'); b = bmesh.new(); bmesh.ops.create_uvsphere(b, u_segments=14, v_segments=10, radius=.044, matrix=Matrix.Translation((x, y + ry + .03, 1.775)) @ Matrix.Diagonal((1, .8, 1, 1))); add(o, b, mats[4], 'Head_')
        # A scarf wound twice round the neck.
        nx, ny = x, y + .018
        add(o, rings([((nx, ny, 1.515), .085, .085, .0), ((nx, ny, 1.53), .108, .108, .012), ((nx, ny, 1.555), .110, .112, .012), ((nx, ny, 1.57), .095, .1, .01), ((nx, ny - .006, 1.578), .104, .108, -.008), ((nx, ny - .008, 1.60), .102, .108, -.008), ((nx, ny - .01, 1.615), .078, .09, -.006)]), mats[3], 'Neck_')
        if cap:
            # Shoulder boards and a turned-up collar
            b = bmesh.new()
            for s in (-1, 1): bmesh.ops.create_cube(b, size=1, matrix=Matrix.Translation((nx + s * .135, ny + .005, 1.478)) @ Matrix.Rotation(s * .38, 4, 'Y') @ Matrix.Diagonal((.105, .052, .012, 1)))
            add(o, b, mats[6], 'Spine2'); add(o, rings([((nx, ny + .01, 1.47), .10, .10, .02), ((nx, ny + .012, 1.55), .118, .122, .03), ((nx, ny + .012, 1.555), .112, .115, .03), ((nx, ny + .01, 1.48), .09, .09, .02)]), mats[0], 'Neck_')
        # The hood lies on the shoulders behind, with its rim of fur.
        if fur:
            add(o, rings([((nx, ny + .085, 1.38), .10, .05, .02), ((nx, ny + .115, 1.44), .15, .075, .03), ((nx, ny + .10, 1.52), .15, .085, .04), ((nx, ny + .08, 1.54), .12, .07, .04)]), mats[0], 'Spine2')
            b = bmesh.new(); random.seed(3)
            for k in range(44):
                a = math.pi * (-.12 + 1.24 * k / 43); c = Vector((nx + .15 * math.cos(a), ny + .07 + .085 * math.sin(a), 1.535 + .045 * math.sin(a))); bmesh.ops.create_icosphere(b, subdivisions=1, radius=random.uniform(.018, .03), matrix=Matrix.Translation(c + Vector([random.uniform(-.008, .008) for _ in range(3)])))
            add(o, b, mats[1], 'Spine2')
        if hat:
            b = bmesh.new()
            for s in (-1, 1):
                for k in range(5): c = Vector((x + s * (rx + .002 - k * .003), y + .02 + k * .012, 1.735 - k * .024)); bmesh.ops.create_uvsphere(b, u_segments=8, v_segments=6, radius=.02, matrix=Matrix.Translation(c))
            add(o, b, mats[4], 'Head_')
def soren():
    civil(0x17181b, 0x17181a, 0x55524c, cap=0x24262a, trim=0x8e1f1a)
    dress({'Mil_Suit_R5': cloth((.06, .06, .065), (.21, .21, .22)), 'Mil_Suit_R5_Head': face(cloth((.05, .05, .055), (.18, .18, .19)))})
def hale():
    civil(0x343a2b, 0x3a3f33, 0x6b675f, cap=0x3f4636, trim=0xa8873a)
    dress({'Mil_Suit_R5': cloth((.13, .14, .11), (.38, .39, .31)), 'Mil_Suit_R5_Head': face(cloth((.12, .13, .10), (.33, .34, .28)))})

def arctic():
    white = cloth((.50, .54, .58), (.90, .92, .94), (.42, .47, .52), .75)
    dress({'Mil_Suit_R5': white, 'Mil_Suit_R5_Head': face(cloth((.56, .60, .64), (.92, .94, .96))), 'HeadphonesT': cloth((.05, .05, .06), (.25, .27, .29)), '*': cloth((.40, .44, .48), (.84, .87, .90), (.36, .40, .44), .6)})
def seven():
    olive = cloth((.115, .125, .10), (.36, .37, .30))
    dress({'Mil_Suit_R5': olive, 'Mil_Suit_R5_Head': face(cloth((.09, .10, .085), (.25, .26, .22))), 'HeadphonesT': cloth((.03, .03, .03), (.16, .16, .16)), '*': cloth((.085, .09, .08), (.27, .28, .245))})

for name in only:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, 'blend', 'characters_soldier_tac.blend'))
    if name in ('kestrel','tanya','farah','elena'):
        if HERE not in sys.path: sys.path.insert(0,HERE)
        import cast
        cast.build(name,add,plain,dress,cloth)
    else: globals()[name]()
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'blend', f'characters_{name}.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'characters_{name}.glb'), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_yup=True)
    print('PEOPLE', name, [(o.name, len(o.data.vertices)) for o in bpy.data.objects if o.name.startswith('soldier_lod')])
