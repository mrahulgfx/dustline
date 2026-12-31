"""Puts an artist-made soldier on the game's skeleton and changes nothing else about him: his shapes, his shading and
his pictures stay as the artist made them. Writes three levels of detail.

blender -b --factory-startup --python Tools/soldiers.py -- <name> <output.glb>

Then run Tools/AssetPipeline, which lists the file. Reads the originals in GameInRust/native/art, which stay as they are. The fitting is the one of its operators.py. What
that did on top spoiled the people: `rounder` blew up pockets and pouches, `weave_normal` stamped a grid on the cloth,
and the pictures were halved. Credits: Assets/CREDITS.txt."""
import re, sys
from pathlib import Path
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ART = Path(__file__).resolve().parents[1] / 'GameInRust' / 'native' / 'art'
# source: whose body. names: which of their materials to take and what we call them; the rest is left out. sizes: pictures that
# are larger than what they show deserves. head: whose scanned head sits on it, and lift how much higher, in meters.
PEOPLE = {
    'guard': dict(source='swat4k', names={'HeadGear': 'Gear', 'Body': 'Body'}, no_goggles=True, sizes={'Gear': 2048}),
    'kestrel': dict(source='swat', names={'uniform': 'Body', 'pouch': 'Pouches', 'gloves': 'Gloves', 'boots': 'Boots'}, sizes={'Pouches': 1024, 'Gloves': 1024, 'Boots': 1024},
        head='eric', lift=.015, panels=((.18, .145, .105), (.48, .405, .305)),
        dyes={'Body': ((.09, .095, .085), (.28, .285, .24)), 'Pouches': ((.13, .105, .078), (.44, .365, .27)), 'Boots': ((.13, .105, .078), (.44, .365, .27)), 'Gloves': ((.07, .068, .064), (.22, .20, .175))}),
}
# How far the corners of a mouth go down and in, in meters: he smiled at the scanner.
SOBER = {'eric': (.008, .002)}
# The scans' bones in Mixamo's words.
WORDS = dict(jaw='Jaw', eyelid_l='LeftLid', eyelid_r='RightLid', hip='Hips', spine_01='Spine', spine_02='Spine1', spine_03='Spine2', neck='Neck', head='Head', head_end='HeadTop_End')
for s, side in (('l', 'Left'), ('r', 'Right')):
    WORDS.update({f'{a}_{s}': side + b for a, b in dict(shoulder='Shoulder', upperarm='Arm', lowerarm='ForeArm', hand='Hand', upperleg='UpLeg', lowerleg='Leg', foot='Foot', ball='ToeBase', foot_end='Toe_End').items()})
    WORDS.update({f'{f}_{e}_{s}': f'{side}Hand{f.title()}{i}' for f in ('thumb', 'index', 'middle', 'ring', 'pinky') for i, e in ((1, '01'), (2, '02'), (3, '03'), (4, 'end'))})
DETAIL = (1, .4, .13)
BONES_PER_POINT = 4

def short(bone):
    """mixamorig:LeftArm_012 is LeftArm, and so is a scan's upperarm_l_012."""
    name = bone.split(':')[-1].rsplit('_', 1)[0]; return WORDS.get(name, name)

def fetch(source, arm):
    """The artist's model, stood upright, facing our way and as tall as ours by the two skeletons."""
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=str(ART / 'source' / 'people' / source / 'model.glb')); came = set(bpy.data.objects) - before
    theirs = next(o for o in came if o.type == 'ARMATURE'); theirs.data.pose_position = 'REST'; bpy.context.view_layer.update()
    spot = lambda a, n: a.matrix_world @ next(b for b in a.data.bones if short(b.name) == n).head_local
    feet = lambda a: (spot(a, 'LeftFoot') + spot(a, 'RightFoot')) / 2
    hips = spot(theirs, 'Hips'); up = (spot(theirs, 'Neck') - hips).normalized()
    side = spot(theirs, 'LeftArm') - spot(theirs, 'RightArm'); side = (side - up * side.dot(up)).normalized()
    top = 'HeadTop_End' if any(b.name.startswith('mixamorig') for b in theirs.data.bones) else 'Neck'  # a scan's last head bone is not at the top
    size = (spot(arm, top) - feet(arm)).z / (spot(theirs, top) - feet(theirs)).dot(up)
    root = bpy.data.objects.new('root', None); bpy.context.scene.collection.objects.link(root)
    for o in [o for o in came if not o.parent]: o.parent = root
    root.matrix_world = Matrix.Translation((0, 0, feet(arm).z)) @ Matrix.Scale(size, 4) @ Matrix((side, up.cross(side), up)).to_4x4() \
        @ Matrix.Translation(-(hips - up * (hips - feet(theirs)).dot(up)))
    bpy.context.view_layer.update(); return came | {root}, theirs

def moves_between(ours, theirs, pattern=None):
    """For each bone: where it is on their skeleton, its direction, how much longer ours is, how ours is turned, and where ours is.
    A scan's bones have other axes and hang in an A. With the pattern of a Mixamo skeleton they are first brought to its T, bone by bone."""
    ends = {}
    for b in ours.data.bones:
        kids = [c for c in b.children if 'Pad' not in c.name and 'Pouch' not in c.name]; name = short(b.name)
        ends[name] = {'Hips': 'Spine', 'Spine2': 'Neck', 'LeftHand': 'LeftHandMiddle1', 'RightHand': 'RightHandMiddle1'}.get(name) or (short(kids[0].name) if kids else None)
    R = {short(b.name): ours.matrix_world @ b.matrix_local for b in ours.data.bones}
    T = {short(b.name): theirs.matrix_world @ b.matrix_local for b in theirs.data.bones}
    if 'Spine2' not in T: T['Spine2'] = Matrix.Translation((T['Neck'].translation - T['Spine1'].translation) * .4) @ T['Spine1']
    T.pop('HeadTop_End', None)  # a head is one stiff piece
    turn = lambda m: Matrix([c.normalized() for c in m.to_3x3().transposed()]).transposed(); moves = {}; swing = {}
    parent = {short(b.name): b.parent and short(b.parent.name) for b in ours.data.bones}
    M = pattern and {short(b.name): pattern.matrix_world @ b.matrix_local for b in pattern.data.bones}
    for n in R:
        if n not in T or M and n not in M and not parent[n]: continue
        end = ends.get(n); k = 1; known = end in T and end in R
        if known: k = (R[end].translation - R[n].translation).length / max((T[end].translation - T[n].translation).length, 1e-6)
        along = turn(T[n]).col[1]; q = turn(R[n]) @ turn(T[n]).transposed()
        if M:
            up = swing.get(parent[n], Matrix.Identity(3)); along = (T[end].translation - T[n].translation).normalized() if known else Vector((0, 0, 1))
            swing[n] = (up @ along).rotation_difference(M[end].translation - M[n].translation).to_matrix() @ up if known and end in M and n in M else up
            like = n if n in M else parent[n]; q = turn(R[like]) @ turn(M[like]).transposed() @ swing[n]
            if n == 'Head': k = 1  # a face is never stretched
        moves[n] = (np.array(T[n].translation), np.array(along), k, np.array(q.to_quaternion().normalized()), np.array(R[n].translation))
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

def drop_unseen(mesh, material, black=.15):
    """Takes away what the artist left in the dark, such as the jacket under the vest. On our skeleton it could look out."""
    image = picture(material, 'Roughness'); size = image.size[0]; p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p); dark = p.reshape(size, size, 4)[..., 0]
    if dark.mean() < .3: return  # a picture without this channel
    uv = np.empty(len(mesh.loops) * 2, np.float32); mesh.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(-1, 2) % 1; gone = []
    for f in mesh.polygons:
        own = uv[list(f.loop_indices)]; spots = np.concatenate((own * .8 + own.mean(0) * .2, own.mean(0)[None])); at = np.minimum((spots * size).astype(int), size - 1)
        if dark[at[:, 1], at[:, 0]].mean() < black: gone.append(f.index)
    b = bmesh.new(); b.from_mesh(mesh); b.faces.ensure_lookup_table(); bmesh.ops.delete(b, geom=[b.faces[i] for i in gone], context='FACES'); b.to_mesh(mesh); b.free()
    print('UNSEEN', material.name, len(gone), 'faces')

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

def add_face_bones(arm, moves, T):
    """Jaw and eyelids of our own, where the head puts theirs, for speaking and blinking."""
    at, _, _, q, to = moves['Head']; ours = arm.matrix_world.inverted(); bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
    bones = arm.data.edit_bones; head = next(b for b in bones if short(b.name) == 'Head')
    for n in ('Jaw', 'LeftLid', 'RightLid'):
        p = Vector(Quaternion(q) @ (T[n].translation - Vector(at)) + Vector(to)); b = bones.new(f'mixamorig:{n}_00'); b.head, b.tail = ours @ p, ours @ (p + Vector((0, -.03, 0))); b.parent = head
    bpy.ops.object.mode_set(mode='OBJECT'); bpy.context.view_layer.update()

def below_the_neck(o, mesh, q, w, column, T):
    """Points that do not belong to a scanned head: his own body, and the pale shirt and dark tie round the neck."""
    n = len(q); image = picture(o.data.materials[0], 'Base Color'); width, height = image.size; p = np.empty(width * height * 4, np.float32); image.pixels.foreach_get(p); p = p.reshape(height, width, 4)
    at = np.empty(len(mesh.loops), np.int32); mesh.loops.foreach_get('vertex_index', at); uv = np.empty(len(at) * 2, np.float32); mesh.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(-1, 2) % 1
    color = np.zeros((n, 3), np.float32); color[at] = p[(uv[:, 1] * height).astype(int), (uv[:, 0] * width).astype(int), :3]
    white = color.min(1) > .55; cloth = (color.max(1) < .24) | (color[:, 0] - color[:, 2] < .035)
    face = w[:, [column[c] for c in ('Head', 'Jaw', 'LeftLid', 'RightLid')]].sum(1); low = q[:, 2] < T['Neck'].translation.z + .018
    return (face + w[:, column['Neck']] < .35) | (white & (face < .6)) | (cloth & low & (face < .75))

def fit(o, arm, theirs, moves, T, want, scan=None):
    """One of their meshes on our skeleton, with their own weights."""
    kind = 'Head' if scan else o.data.materials[0].name
    kinds = sorted(moves); column = {n: i for i, n in enumerate(kinds)}; mesh = curved(o) if kind == 'Body' else with_shading(o)
    if kind == 'Body': drop_unseen(mesh, o.data.materials[0])
    n = len(mesh.vertices); world = arm.matrix_world
    def home(bone):
        """The column of a bone, or of the nearest one above it that we have."""
        b = theirs.data.bones.get(bone)
        while b and short(b.name) not in column: b = b.parent
        return column[short(b.name)] if b else column['Hips']
    q = np.array([o.matrix_world @ v.co for v in mesh.vertices]); w = np.zeros((n, len(kinds))); homes = [home(g.name) for g in o.vertex_groups]
    corner = np.zeros((n, 3))
    for v in mesh.vertices:
        for g in v.groups:
            w[v.index, homes[g.group]] += g.weight; m = scan and re.search(r'mouth_([lr])_', o.vertex_groups[g.group].name)
            if m: down, inwards = SOBER[scan]; corner[v.index] += g.weight * np.array((-inwards if m[1] == 'l' else inwards, 0, -down))
    gone = below_the_neck(o, mesh, q, w, column, T) if scan else goggles(mesh, q) if want.get('no_goggles') and kind == 'Gear' else np.zeros(n, bool)
    if gone.any():
        b = bmesh.new(); b.from_mesh(mesh); b.verts.ensure_lookup_table()
        bmesh.ops.delete(b, geom=[b.verts[i] for i in np.flatnonzero(gone)], context='VERTS'); b.to_mesh(mesh); b.free(); q, w, corner, n = q[~gone], w[~gone], corner[~gone], int((~gone).sum())
    if not any(short(b.name) == 'Spine2' for b in theirs.data.bones):
        # Their chest is one bone where ours has two.
        t = np.clip((q[:, 2] - T['Spine2'].translation.z + .06) / .12, 0, 1); a, b = column['Spine1'], column['Spine2']; w[:, b] = w[:, a] * t; w[:, a] *= 1 - t
    if kind == 'Pouches':
        # Hard gear does not bend: every loose pouch follows the one joint it hangs on most.
        piece = pieces(mesh, q)
        for i in np.unique(piece):
            own = piece == i
            if np.ptp(q[own], 0).max() <= .35: j = int(w[own].sum(0).argmax()); w[own] = 0; w[own, j] = 1
    eyes = np.zeros(n, bool)
    if scan:
        piece = pieces(mesh, q)
        for i in np.unique(piece):
            own = piece == i; eyes |= own & (np.ptp(q[own], 0).max() < .04 and min((Vector(q[own].mean(0)) - T[lid].translation).length for lid in ('LeftLid', 'RightLid')) < .03)
        print('EYES', int(eyes.sum()), 'points')
    assert (w.sum(1) > .5).all(), (o.name, 'has points on no bone')
    best = np.argsort(-w, 1)[:, :BONES_PER_POINT]; share = np.take_along_axis(w, best, 1); share /= share.sum(1, keepdims=True)
    rest, spin = bent(q, best, share, [moves[k] for k in kinds]); rest += corner
    if scan: rest[:, 2] += want.get('lift', 0)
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
    if scan:
        material = o.data.materials[0]; material.name = kind
        # Eyes are wet and the rest is not. Both share the pictures of the scan.
        shine = material.copy(); shine.name = 'Eyes'; mesh.materials.append(shine)
        for m, rough in ((material, .72), (shine, .12)): m.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = rough
        mesh.polygons.foreach_set('material_index', [int(eyes[list(f.vertices)].all()) for f in mesh.polygons]); spread(material, mesh)
    return p

def picture(material, socket):
    """The picture behind one input of a material."""
    link = material.node_tree.nodes['Principled BSDF'].inputs[socket].links; node = link[0].from_node if link else None
    while node and node.type != 'TEX_IMAGE': node = next((i.links[0].from_node for i in node.inputs if i.links), None)
    return node and node.image

def spread(material, mesh, rings=12):
    """The colour at the rim of every patch runs on outwards, or the ground of the picture would shine through at the seams."""
    image = picture(material, 'Base Color'); size = image.size[0]; mesh.calc_loop_triangles(); data = mesh.uv_layers.active.data
    uv = np.empty(len(data) * 2, np.float32); data.foreach_get('uv', uv); uv = uv.reshape(-1, 2) * size - .5; inner = np.zeros((size, size), bool)
    for t in mesh.loop_triangles:
        a, b, c = uv[list(t.loops)]; lo = np.maximum(np.ceil(np.minimum(np.minimum(a, b), c)), 0).astype(int); hi = np.minimum(np.floor(np.maximum(np.maximum(a, b), c)), size - 1).astype(int)
        area = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
        if (hi < lo).any() or abs(area) < 1e-6: continue
        x, y = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
        u = ((x - a[0]) * (c[1] - a[1]) - (y - a[1]) * (c[0] - a[0])) / area; v = ((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (x - a[0])) / area; inner[y, x] |= (u >= 0) & (v >= 0) & (u + v <= 1)
    p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p); p = p.reshape(size, size, 4)
    # The outermost ring of a patch is already mixed with the ground.
    for _ in range(2): inner &= np.roll(inner, 1, 0) & np.roll(inner, -1, 0) & np.roll(inner, 1, 1) & np.roll(inner, -1, 1)
    for _ in range(rings):
        total = np.zeros((size, size, 3), np.float32); count = np.zeros((size, size, 1), np.float32)
        for step, axis in ((1, 0), (-1, 0), (1, 1), (-1, 1)): near = np.roll(inner, step, axis)[..., None]; total += np.roll(p[..., :3], step, axis) * near; count += near
        new = ~inner & (count[..., 0] > 0); p[new, :3] = total[new] / count[new]; inner |= new
    image.pixels.foreach_set(p.ravel()); image.update(); image.pack()

def dye(material, tones, panels=None):
    """New colours from dark to light, with the folds, seams and wear of the old ones. What the artist made lighter as a whole,
    such as the plate carrier and the knee pads, takes the colours of the panels; a bright thread does not."""
    image = picture(material, 'Base Color'); size = image.size[0]; p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p); p = p.reshape(size, size, 4)
    # His black is a grey picture with a factor that darkens it. The new colours are meant as they are.
    tree = material.node_tree; tree.links.new(next(n for n in tree.nodes if n.type == 'TEX_IMAGE' and n.image == image).outputs['Color'], tree.nodes['Principled BSDF'].inputs['Base Color'])
    grey = p[..., :3] @ np.array((.3, .59, .11), np.float32); lo, hi = np.percentile(grey, (4, 96)); v = np.clip((grey - lo) / max(hi - lo, .05), 0, 1)
    ramp = lambda t, x: np.array(t[0], np.float32) * (1 - x[..., None]) + np.array(t[1], np.float32) * x[..., None]; color = ramp(tones, v)
    if panels:
        cell = size // 128; broad = v.reshape(128, cell, 128, cell).mean((1, 3)); at = (np.arange(size) + .5) / cell - .5
        a = np.clip(np.floor(at).astype(int), 0, 127); b = np.minimum(a + 1, 127); f = np.clip(at - a, 0, 1).astype(np.float32)
        rows = broad[a] * (1 - f)[:, None] + broad[b] * f[:, None]; broad = rows[:, a] * (1 - f) + rows[:, b] * f
        share = np.clip((broad - .60) / .12, 0, 1)[..., None]; color = color * (1 - share) + ramp(panels, v) * share
    p[..., :3] = color; image.pixels.foreach_set(p.ravel()); image.update(); image.pack()

def matt(material, least=.72):
    """The artist's black kit has the sheen of nylon. Cotton in lighter colours has none."""
    image = picture(material, 'Roughness'); size = image.size[0]; p = np.empty(size * size * 4, np.float32); image.pixels.foreach_get(p)
    p[1::4] = least + (1 - least) * p[1::4]; image.pixels.foreach_set(p); image.update(); image.pack()

def finish(material, want):
    """Nothing on a soldier glows by day, and a picture that only paints a helmet need not be as large as the whole uniform's."""
    shader = material.node_tree.nodes['Principled BSDF']; shader.inputs['Emission Strength'].default_value = 0; size = want['sizes'].get(material.name)
    for link in list(shader.inputs['Emission Color'].links): material.node_tree.links.remove(link)
    if tones := want.get('dyes', {}).get(material.name): dye(material, tones, want['panels'] if material.name == 'Body' else None); matt(material)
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
    came, theirs = fetch(want['source'], arm); moves, T = moves_between(arm, theirs)
    for m in {m for o in came if o.type == 'MESH' for m in o.data.materials}: m.name = next((ours for word, ours in want['names'].items() if word in m.name), 'left out')
    parts = [fit(o, arm, theirs, moves, T, want) for o in sorted((o for o in came if o.type == 'MESH' and o.vertex_groups), key=lambda o: o.name)
             if o.data.materials[0].name in want['names'].values()]
    if 'head' in want:
        scan, person = fetch(want['head'], arm); add_face_bones(arm, *moves_between(arm, person, theirs)); moves, T = moves_between(arm, person, theirs)
        parts += [fit(o, arm, person, moves, T, want, want['head']) for o in scan if o.type == 'MESH' and o.vertex_groups]; came |= scan
    for o in came: bpy.data.objects.remove(o)
    print('LEVELS', name, [level(parts, arm, r, f'soldier_lod{i}') for i, r in enumerate(DETAIL)])
    for p in parts: bpy.data.objects.remove(p)
    for m in {m for o in bpy.data.objects if o.type == 'MESH' for m in o.data.materials}: finish(m, want)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.ops.export_scene.gltf(filepath=str(target), export_format='GLB', export_image_format='AUTO', export_tangents=True, export_yup=True)

if __name__ == '__main__':
    name, target = sys.argv[sys.argv.index('--') + 1:][:2]; target = Path(target).resolve()
    if ART.parents[1] in target.parents: sys.exit('GameInRust is read-only.')
    if name not in PEOPLE: sys.exit(f'Unknown soldier. Known: {", ".join(PEOPLE)}.')
    build(name, target)
