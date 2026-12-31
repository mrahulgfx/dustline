"""Turns the source models into editable .blend files and game-ready .glb files with detail levels.
Run: blender --background --factory-startup --python native/art/convert.py -- [name ...]"""
import bpy, sys, os, math
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE, BLEND = os.path.join(HERE, 'source'), os.path.join(HERE, 'blend')
# textures.py finishes what lies here and moves it to assets/models, so the game never meets a half-finished model.
OUT = os.path.join(HERE, 'staged'); os.makedirs(OUT, exist_ok=True)
# The jeep was modelled in centimetres-like units; the browser game scaled it by this much.
SCALE = {'jeep': .0082}
only = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []

def triangles(o):
    o.data.calc_loop_triangles()
    return len(o.data.loop_triangles)

def round_tyres(o):
    """Replace the eight-sided wheels with turned tyres of the same size and place."""
    boxes = []
    for v in o.data.vertices:
        p = o.matrix_world @ v.co
        lo, hi = p.copy(), p.copy()
        for b in boxes[:]:
            if all(b[0][k] - .3 <= p[k] <= b[1][k] + .3 for k in range(3)):
                boxes.remove(b)
                lo = Vector(map(min, lo, b[0])); hi = Vector(map(max, hi, b[1]))
        boxes.append((lo, hi))
    material, made = o.data.materials[0], []
    profile = [(.56, -.8), (.72, -1), (.9, -.94), (.98, -.74), (1, -.5), (.955, -.46), (.955, -.38), (1, -.34), (1, -.06), (.955, -.04)]
    profile += [(r, -w) for r, w in reversed(profile)]
    for lo, hi in boxes:
        size, mid = hi - lo, (lo + hi) / 2
        axis = min(range(3), key=lambda k: size[k])
        radius, half = size.z / 2, size[axis] / 2
        verts, faces, n, m = [], [], 40, len(profile)
        for i in range(n):
            a = 2 * math.pi * i / n
            for r, w in profile:
                p = [0, 0, 0]; p[axis] = w * half; p[1 - axis] = math.cos(a) * r * radius; p[2] = math.sin(a) * r * radius
                verts.append(mid + Vector(p))
        for i in range(n):
            for j in range(m):
                faces.append((i * m + j, i * m + (j + 1) % m, (i + 1) % n * m + (j + 1) % m, (i + 1) % n * m + j))
        mesh = bpy.data.meshes.new('tyre'); mesh.from_pydata(verts, [], faces); mesh.materials.append(material)
        import bmesh
        bm = bmesh.new(); bm.from_mesh(mesh); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(mesh); bm.free()
        mesh.shade_smooth()
        t = bpy.data.objects.new('tyre', mesh); bpy.context.collection.objects.link(t); made.append(t)
    print('  tyres', len(boxes)); bpy.data.objects.remove(o)
    return made

def close_cuffs(o):
    """The end of the sleeve goes all the way with the hand: it went two thirds, and a bent wrist showed the dark inside of the cuff."""
    arm = o.find_armature(); names = {g.index: g.name for g in o.vertex_groups}
    for side in ('Left', 'Right'):
        fore, hand = (next(g for g in o.vertex_groups if f'{side}{part}_' in g.name) for part in ('ForeArm', 'Hand'))
        elbow, wrist = (arm.matrix_world @ arm.data.bones[g.name].head_local for g in (fore, hand)); along = (wrist - elbow).normalized(); moved = 0
        for v in o.data.vertices:
            held = {g.group: g.weight for g in v.groups if g.weight > 0}
            if fore.index not in held or any(f'{side}ForeArm' not in names[g] and f'{side}Hand' not in names[g] for g in held): continue
            t = min(max(((o.matrix_world @ v.co - wrist).dot(along) + .05) / .05, 0), 1); t = t * t * (3 - 2 * t)
            if t > held.get(hand.index, 0): hand.add([v.index], t, 'REPLACE'); fore.add([v.index], 1 - t, 'REPLACE'); moved += 1
        print('CUFF', side, moved)
        assert moved, f'no {side} sleeve found'
def convert(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(SOURCE, name + '.glb'), guess_original_bind_pose=False)
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    rigged = any(o.type == 'ARMATURE' for o in bpy.context.scene.objects)
    if not rigged:
        k = SCALE.get(name, 1)
        for o in meshes:
            world = o.matrix_world.copy(); o.parent = None; o.data = o.data.copy()
            o.data.transform(world); o.data.transform(__import__('mathutils').Matrix.Scale(k, 4)); o.matrix_world.identity()
        for o in [o for o in bpy.context.scene.objects if o.type != 'MESH']: bpy.data.objects.remove(o)
        if name == 'jeep':
            # A wheel's rubber and hub are one object: split by material so only the rubber is replaced.
            bpy.ops.object.select_all(action='DESELECT')
            for o in meshes: o.select_set(True)
            bpy.context.view_layer.objects.active = meshes[0]
            bpy.ops.object.join(); bpy.ops.mesh.separate(type='MATERIAL')
            meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
            for o in [o for o in meshes if o.data.materials[0].name.startswith('wheel rubber')]: meshes.remove(o); meshes += round_tyres(o)
            # The browser game's repaint: sand-green body and dark tinted glass.
            for m in bpy.data.materials:
                b = m.node_tree and m.node_tree.nodes.get('Principled BSDF')
                look = next((v for k, v in {'paint': ((.205, .181, .095, 1), .52, .15), 'fake glass': ((.023, .042, .054, 1), .06, .9), 'rubber': ((.018, .016, .014, 1), .95, 0)}.items() if k in m.name), None)
                if b and look:
                    for key, value in zip(('Base Color', 'Roughness', 'Metallic'), look): b.inputs[key].default_value = value
        # One object with its origin on the ground at the centre, so the game can place it directly.
        bpy.context.view_layer.update()
        points = [v.co for o in meshes for v in o.data.vertices]
        lo, hi = [Vector([f(p[k] for p in points) for k in range(3)]) for f in (min, max)]
        shift = Vector((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))
        for o in meshes: o.data.transform(__import__('mathutils').Matrix.Translation(shift))
        bpy.ops.object.select_all(action='DESELECT')
        for o in meshes: o.select_set(True)
        bpy.context.view_layer.objects.active = meshes[0]
        if len(meshes) > 1: bpy.ops.object.join()
        full = bpy.context.view_layer.objects.active; full.name = full.data.name = name + '_lod0'
        levels = [full]
        if triangles(full) > 400:
            for i, ratio in ((1, .3), (2, .08)):
                o = full.copy(); o.data = full.data.copy(); o.name = o.data.name = f'{name}_lod{i}'
                bpy.context.collection.objects.link(o); bpy.context.view_layer.objects.active = o
                d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = ratio
                bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.ops.object.modifier_apply(modifier='fewer')
                levels.append(o)
        print(f'{name}: size {tuple(round(x, 2) for x in hi - lo)} triangles {[triangles(o) for o in levels]} materials {len(full.data.materials)}')
    elif name == 'characters_soldier_tac':
        # The exported headset floats above the hood: lower it, tighten it and pin it to the head.
        phones = bpy.data.objects['Object_111']; world = phones.matrix_world.copy(); back = world.inverted()
        phones.data = phones.data.copy()
        for v in phones.data.vertices:
            q = world @ v.co; q.z = 1.62 + (q.z - .195 - 1.62) * .88
            # It also sat 2.5 cm to one side and too wide: centre it across the head and close the cups on the ears.
            side = Vector((1.08513, 0.06674, -0.11843)); off = side.dot(q) + -0.00261
            v.co = back @ (q + side * (((off - .0255) * .82 - off) / side.length_squared))
        head = next(g for g in phones.vertex_groups if 'Head_' in g.name) if any('Head_' in g.name for g in phones.vertex_groups) else phones.vertex_groups.new(name='mixamorig:Head_06')
        for g in phones.vertex_groups: g.remove(range(len(phones.data.vertices)))
        head.add(range(len(phones.data.vertices)), 1, 'REPLACE')
        skins = [o for o in meshes if o.vertex_groups]
        bpy.ops.object.select_all(action='DESELECT')
        for o in skins: o.select_set(True)
        bpy.context.view_layer.objects.active = skins[0]; bpy.ops.object.join()
        full = bpy.context.view_layer.objects.active; full.name = full.data.name = 'soldier_lod0'; levels = [full]
        close_cuffs(full)
        for i, ratio in ((1, .42), (2, .14)):
            o = full.copy(); o.data = full.data.copy(); o.name = o.data.name = f'soldier_lod{i}'
            bpy.context.collection.objects.link(o); bpy.ops.object.select_all(action='DESELECT'); o.select_set(True)
            bpy.context.view_layer.objects.active = o
            d = o.modifiers.new('fewer', 'DECIMATE'); d.ratio = ratio
            while o.modifiers[0] != d: bpy.ops.object.modifier_move_up(modifier='fewer')
            bpy.ops.object.modifier_apply(modifier='fewer'); levels.append(o)
        print(f'{name}: rigged, triangles {[triangles(o) for o in levels]}, materials {len(full.data.materials)}, loose {[o.name for o in meshes if o not in skins]}')
    else: print(f'{name}: rigged, {len(meshes)} meshes, triangles {sum(map(triangles, meshes))}, bones {[len(o.data.bones) for o in bpy.context.scene.objects if o.type == "ARMATURE"]}, actions {[a.name for a in bpy.data.actions]}')
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLEND, name + '.blend'), compress=True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_yup=True)

for f in sorted(os.listdir(SOURCE)):
    # The jeep of the game now comes from machines.py.
    if f.endswith('.glb') and f != 'jeep.glb' and (not only or f[:-4] in only):
        try: convert(f[:-4])
        except Exception as e: print('FAILED', f, str(e)[:300])
