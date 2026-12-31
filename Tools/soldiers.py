"""Puts an artist-made soldier on the game's skeleton and changes nothing else about him: his shapes, his shading and
his pictures stay as the artist made them. Writes three levels of detail.

blender -b --factory-startup --python Tools/soldiers.py -- <name> <output.glb>

Then run Tools/AssetPipeline, which lists the file. Reads the originals in GameInRust/native/art, which stay as they are. The fitting is the one of its operators.py. What
that did on top spoiled the people: `rounder` blew up pockets and pouches, `weave_normal` stamped a grid on the cloth,
and the pictures were halved. Credits: Assets/CREDITS.txt."""
import sys
from pathlib import Path
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector

ART = Path(__file__).resolve().parents[1] / 'GameInRust' / 'native' / 'art'
# Whose model, materials to leave out, those to rename, whether his night vision stands in front of his eyes, and pictures
# that are larger than what they show deserves.
PEOPLE = {'guard': dict(source='swat4k', skip=('KSVR', 'Eyelashes'), names={'HeadGear': 'Gear', 'Body': 'Body'}, no_goggles=True, sizes={'Gear': 2048})}
DETAIL = (1, .4, .13)
BONES_PER_POINT = 4

def short(bone):
    """mixamorig:LeftArm_012 is LeftArm."""
    return bone.split(':')[-1].rsplit('_', 1)[0]

def fetch(path, arm):
    """The artist's model, stood upright, facing our way and as tall as ours by the two skeletons."""
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=str(path)); came = set(bpy.data.objects) - before
    theirs = next(o for o in came if o.type == 'ARMATURE'); theirs.data.pose_position = 'REST'; bpy.context.view_layer.update()
    spot = lambda a, n: a.matrix_world @ next(b for b in a.data.bones if short(b.name) == n).head_local
    feet = lambda a: (spot(a, 'LeftFoot') + spot(a, 'RightFoot')) / 2
    hips = spot(theirs, 'Hips'); up = (spot(theirs, 'Neck') - hips).normalized()
    side = spot(theirs, 'LeftArm') - spot(theirs, 'RightArm'); side = (side - up * side.dot(up)).normalized()
    size = (spot(arm, 'HeadTop_End') - feet(arm)).z / (spot(theirs, 'HeadTop_End') - feet(theirs)).dot(up)
    root = bpy.data.objects.new('root', None); bpy.context.scene.collection.objects.link(root)
    for o in [o for o in came if not o.parent]: o.parent = root
    root.matrix_world = Matrix.Translation((0, 0, feet(arm).z)) @ Matrix.Scale(size, 4) @ Matrix((side, up.cross(side), up)).to_4x4() \
        @ Matrix.Translation(-(hips - up * (hips - feet(theirs)).dot(up)))
    bpy.context.view_layer.update(); return came | {root}, theirs

def moves_between(ours, theirs):
    """For each bone: where it is on their skeleton, its direction, how much longer ours is, how ours is turned, and where ours is."""
    ends = {}
    for b in ours.data.bones:
        kids = [c for c in b.children if 'Pad' not in c.name and 'Pouch' not in c.name]; name = short(b.name)
        ends[name] = {'Hips': 'Spine', 'Spine2': 'Neck', 'LeftHand': 'LeftHandMiddle1', 'RightHand': 'RightHandMiddle1'}.get(name) or (short(kids[0].name) if kids else None)
    R = {short(b.name): ours.matrix_world @ b.matrix_local for b in ours.data.bones}
    T = {short(b.name): theirs.matrix_world @ b.matrix_local for b in theirs.data.bones}
    if 'Spine2' not in T: T['Spine2'] = Matrix.Translation((T['Neck'].translation - T['Spine1'].translation) * .4) @ T['Spine1']
    T.pop('HeadTop_End', None)  # a head is one stiff piece
    turn = lambda m: Matrix([c.normalized() for c in m.to_3x3().transposed()]).transposed(); moves = {}
    for n in R:
        if n not in T: continue
        end = ends.get(n); k = 1
        if end in T and end in R: k = (R[end].translation - R[n].translation).length / max((T[end].translation - T[n].translation).length, 1e-6)
        q = (turn(R[n]) @ turn(T[n]).transposed()).to_quaternion().normalized()
        moves[n] = (np.array(T[n].translation), np.array(turn(T[n]).col[1]), k, np.array(q), np.array(R[n].translation))
    return moves, T

def times(a, b):
    """Quaternions multiplied, row by row."""
    aw, ax, ay, az = a.T; bw, bx, by, bz = b.T
    return np.stack([aw * bw - ax * bx - ay * by - az * bz, aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw], 1)

def spun(q, v):
    """Directions turned by quaternions."""
    t = 2 * np.cross(q[:, 1:], v); return v + q[:, :1] * t + np.cross(q[:, 1:], t)

def bent(points, best, share, bones):
    """Moves points from their skeleton to ours: first stretched along the bones, then turned with dual quaternions, which
    keep an elbow round where plain blending makes a spike. Returns the points and how each was turned."""
    at, along, grow, Q, to = (np.array([b[i] for b in bones]) for i in range(5)); out = np.zeros_like(points)
    for k in range(best.shape[1]):
        b = best[:, k]; out += share[:, k:k + 1] * (points + along[b] * (((points - at[b]) * along[b]).sum(1) * (grow[b] - 1))[:, None])
    D = .5 * times(np.c_[np.zeros(len(Q)), to - spun(Q, at)], Q); first = Q[best[:, 0]]; real, dual = np.zeros((len(points), 4)), np.zeros((len(points), 4))
    for k in range(best.shape[1]):
        q = Q[best[:, k]]; sign = np.where((q * first).sum(1) < 0, -1, 1)[:, None] * share[:, k:k + 1]; real += q * sign; dual += D[best[:, k]] * sign
    size = np.linalg.norm(real, axis=1, keepdims=True); real /= size; dual /= size
    return spun(real, out) + 2 * times(dual, real * (1, -1, -1, -1))[:, 1:], real

def pieces(mesh, q):
    """Which loose piece each point belongs to."""
    _, same = np.unique(np.round(q, 5), axis=0, return_inverse=True); same = same.ravel()
    e = same[np.array([e.vertices for e in mesh.edges])]; mark = np.arange(same.max() + 1)
    while True:
        low = mark.copy(); np.minimum.at(low, e[:, 0], mark[e[:, 1]]); np.minimum.at(low, e[:, 1], mark[e[:, 0]]); low = low[low]
        if (low == mark).all(): return mark[same]
        mark = low

def goggles(mesh, q):
    """Points of the night vision: every loose piece in front of the helmet's mount. By day it stands in the sights."""
    piece = pieces(mesh, q); gone = np.zeros(len(q), bool)
    for i in np.unique(piece):
        own = piece == i; lo, hi = q[own].min(0), q[own].max(0)
        gone |= own & (hi[1] < -.112 and lo[2] > 1.69 and (lo[1] < -.155 or hi[2] < 1.785))
    return gone

def with_shading(o):
    """A copy of a mesh that carries the artist's shading as numbers, which survive changes to its shape."""
    mesh = o.data.copy(); lean = np.empty(len(mesh.loops) * 3, np.float32); mesh.corner_normals.foreach_get('vector', lean)
    mesh.attributes.new('lean', 'FLOAT_VECTOR', 'CORNER').data.foreach_set('vector', lean); return mesh

def curved(o, longest=.05, soft=.9):
    """Divides long edges and lets the new points stand out as far as the artist's shading says the surface curves there:
    sleeves and knees get round outlines, and the flat side of a pouch stays flat because it is shaded flat."""
    mesh = with_shading(o); size = o.matrix_world.to_scale().x
    b = bmesh.new(); b.from_mesh(mesh); layer = b.loops.layers.float_vector['lean']; spot = lambda v: tuple(np.round(v, 5))
    for _ in range(2):
        # Both sides of a seam in the pictures are looked at together, or it would open.
        ends = {}
        for e in b.edges:
            if e.calc_length() * size <= longest: continue
            key = tuple(sorted(spot(v.co) for v in e.verts)); seen = ends.setdefault(key, ([], [], [])); seen[2].append(e)
            for f in e.link_faces:
                for l in f.loops:
                    if l.vert in e.verts: seen[key.index(spot(l.vert.co))].append(l[layer].normalized())
        if not ends: break
        stands = {}
        for (a, c), (na, nc, _) in ends.items():
            a, c = Vector(a), Vector(c); middle = (a + c) / 2
            if na and nc and all(n.dot(na[0]) > soft for n in na) and all(n.dot(nc[0]) > soft for n in nc):
                n, m = sum(na, Vector()).normalized(), sum(nc, Vector()).normalized(); out = (n * (a - c).dot(n) + m * (c - a).dot(m)) / 8
                stands[spot(middle)] = middle + out * min(1, .15 * (c - a).length / max(out.length, 1e-9))
        came = bmesh.ops.subdivide_edges(b, edges=[e for _, _, same in ends.values() for e in same], cuts=1, use_grid_fill=False, use_single_edge=True)
        for v in (g for g in came['geom_inner'] if isinstance(g, bmesh.types.BMVert)): v.co = stands.get(spot(v.co), v.co)
        bmesh.ops.triangulate(b, faces=[f for f in b.faces if len(f.verts) > 3])
    b.to_mesh(mesh); b.free(); return mesh

def fit(o, arm, theirs, moves, T, names, want):
    """One of their meshes on our skeleton, with their own weights."""
    kinds = sorted(moves); column = {n: i for i, n in enumerate(kinds)}; mesh = curved(o) if o.data.materials[0].name.startswith('Body') else with_shading(o); n = len(mesh.vertices); world = arm.matrix_world
    def home(bone):
        """The column of a bone, or of the nearest one above it that we have."""
        b = theirs.data.bones.get(bone)
        while b and short(b.name) not in column: b = b.parent
        return column[short(b.name)] if b else column['Hips']
    q = np.array([o.matrix_world @ v.co for v in mesh.vertices]); w = np.zeros((n, len(kinds))); homes = [home(g.name) for g in o.vertex_groups]
    for v in mesh.vertices:
        for g in v.groups: w[v.index, homes[g.group]] += g.weight
    if want.get('no_goggles') and o.data.materials[0].name.startswith('HeadGear') and (gone := goggles(mesh, q)).any():
        b = bmesh.new(); b.from_mesh(mesh); b.verts.ensure_lookup_table()
        bmesh.ops.delete(b, geom=[b.verts[i] for i in np.flatnonzero(gone)], context='VERTS'); b.to_mesh(mesh); b.free(); q, w, n = q[~gone], w[~gone], int((~gone).sum())
    if not any(short(b.name) == 'Spine2' for b in theirs.data.bones):
        # Their chest is one bone where ours has two.
        t = np.clip((q[:, 2] - T['Spine2'].translation.z + .06) / .12, 0, 1); a, b = column['Spine1'], column['Spine2']; w[:, b] = w[:, a] * t; w[:, a] *= 1 - t
    assert (w.sum(1) > .5).all(), (o.name, 'has points on no bone')
    best = np.argsort(-w, 1)[:, :BONES_PER_POINT]; share = np.take_along_axis(w, best, 1); share /= share.sum(1, keepdims=True)
    rest, spin = bent(q, best, share, [moves[k] for k in kinds])
    # The artist's own shading goes along: a direction turns with the inverse of what moves the points.
    lean = np.empty(len(mesh.loops) * 3, np.float32); mesh.attributes['lean'].data.foreach_get('vector', lean); mesh.attributes.remove(mesh.attributes['lean']); at = np.empty(len(mesh.loops), np.int32); mesh.loops.foreach_get('vertex_index', at)
    lean = spun(spin[at], lean.reshape(-1, 3) @ np.array(o.matrix_world.to_3x3().inverted().transposed()).T) @ np.array(world.to_3x3()); lean /= np.linalg.norm(lean, axis=1, keepdims=True)
    mesh.vertices.foreach_set('co', (np.c_[rest, np.ones(n)] @ np.array(world.inverted()).T)[:, :3].ravel().astype(np.float32)); mesh.update(); mesh.normals_split_custom_set([tuple(v) for v in lean])
    p = bpy.data.objects.new('part', mesh); bpy.context.scene.collection.objects.link(p); p.parent = arm; p.matrix_world = world; p.vertex_groups.clear()
    full = {short(b.name): b.name for b in arm.data.bones}
    for k in kinds: p.vertex_groups.new(name=full[k])
    for i in range(n):
        for b, s in zip(best[i], share[i]):
            if s > .001: p.vertex_groups[b].add([i], float(s), 'REPLACE')
    for name in [a.name for a in mesh.color_attributes]: mesh.color_attributes.remove(mesh.color_attributes[name])
    material = o.data.materials[0]; material.name = next(ours for word, ours in names.items() if word in material.name); return p

def finish(material, size):
    """Nothing on a soldier glows by day, and a picture that only paints a helmet need not be as large as the whole uniform's."""
    shader = material.node_tree.nodes['Principled BSDF']; shader.inputs['Emission Strength'].default_value = 0
    for link in list(shader.inputs['Emission Color'].links): material.node_tree.links.remove(link)
    for node in material.node_tree.nodes:
        if size and node.type == 'TEX_IMAGE' and node.image and node.image.size[0] > size: node.image.scale(size, size); node.image.pack()

def level(parts, arm, ratio, title):
    """All parts as one mesh with this share of the triangles."""
    copies = []
    for p in parts:
        c = p.copy(); c.data = p.data.copy(); bpy.context.scene.collection.objects.link(c); bpy.ops.object.select_all(action='DESELECT'); c.select_set(True); bpy.context.view_layer.objects.active = c
        if ratio < 1: c.modifiers.new('fewer', 'DECIMATE').ratio = ratio; bpy.ops.object.modifier_apply(modifier='fewer')
        copies.append(c)
    bpy.ops.object.select_all(action='DESELECT')
    for c in copies: c.select_set(True)
    bpy.context.view_layer.objects.active = copies[0]
    if len(copies) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active; o.name = o.data.name = title; o.modifiers.new('Armature', 'ARMATURE').object = arm; o.data.calc_loop_triangles(); return len(o.data.loop_triangles)

def build(name, target):
    want = PEOPLE[name]; bpy.ops.wm.open_mainfile(filepath=str(ART / 'blend' / 'characters_soldier_tac.blend')); arm = bpy.data.objects['soldier_lod0'].find_armature()
    for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o)
    came, theirs = fetch(ART / 'source' / 'people' / want['source'] / 'model.glb', arm); moves, T = moves_between(arm, theirs)
    parts = [fit(o, arm, theirs, moves, T, want['names'], want) for o in sorted((o for o in came if o.type == 'MESH' and o.vertex_groups), key=lambda o: o.name)
             if not any(s in o.data.materials[0].name for s in want['skip'])]
    for o in came: bpy.data.objects.remove(o)
    print('LEVELS', name, [level(parts, arm, r, f'soldier_lod{i}') for i, r in enumerate(DETAIL)])
    for p in parts: bpy.data.objects.remove(p)
    for m in {m for o in bpy.data.objects if o.type == 'MESH' for m in o.data.materials}: finish(m, want['sizes'].get(m.name))
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.ops.export_scene.gltf(filepath=str(target), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_yup=True)

if __name__ == '__main__':
    name, target = sys.argv[sys.argv.index('--') + 1:][:2]; target = Path(target).resolve()
    if ART.parents[1] in target.parents: sys.exit('GameInRust is read-only.')
    if name not in PEOPLE: sys.exit(f'Unknown soldier. Known: {", ".join(PEOPLE)}.')
    build(name, target)
