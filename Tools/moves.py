"""Retarget the local rifle pack for offline comparison. No game files are replaced.

blender -b --factory-startup --python Tools/moves.py -- D:/path/new.bin
Append --audit for just the three forward clips and eight sprint directions.
Use "-" for a base64 stream instead of a file. Audit data is not a runtime asset.
"""
import base64
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
args = sys.argv[sys.argv.index('--') + 1:]
if len(args) not in (1, 2) or (len(args) == 2 and args[1] != '--audit'):
    raise ValueError('Expected a new output path or - and optionally --audit')
target = None if args[0] == '-' else Path(args[0]).resolve()
if target and (target.is_relative_to(root) or target.exists()):
    raise ValueError('Use a new file outside the project')

import bpy, json, os, struct
import numpy as np
from mathutils import Matrix, Quaternion, Vector

HERE = root / 'GameInRust' / 'native' / 'art'
PACK = os.path.join(HERE, 'source', 'mixamo', 'pack')
BONES = ['Hips', 'Spine', 'Spine1', 'Spine2', 'Neck', 'Head', 'LeftShoulder', 'LeftArm', 'LeftForeArm', 'LeftHand', 'RightShoulder', 'RightArm', 'RightForeArm', 'RightHand',
         'LeftUpLeg', 'LeftLeg', 'LeftFoot', 'LeftToeBase', 'RightUpLeg', 'RightLeg', 'RightFoot', 'RightToeBase']
CHILD = {'Hips': 'Spine', 'Spine2': 'Neck', 'Head': 'HeadTop_End', 'LeftHand': 'LeftHandMiddle1', 'RightHand': 'RightHandMiddle1', 'LeftToeBase': 'LeftToe_End', 'RightToeBase': 'RightToe_End'}
for a, b in zip(BONES, BONES[1:]): CHILD.setdefault(a, b)
CHILD['LeftFoot'], CHILD['RightFoot'] = 'LeftToeBase', 'RightToeBase'
WAYS = ['forward', 'forward left', 'left', 'backward left', 'backward', 'backward right', 'right', 'forward right']
# The order is the one of `Clip` in src/moves.rs.
CLIPS = ['relaxed idle', 'idle', 'idle aiming', 'idle crouching', 'idle crouching aiming', 'turn 90 left', 'turn 90 right', 'relaxed walk'] \
    + ['walk ' + w for w in WAYS] + ['run ' + w for w in WAYS] + ['walk crouching ' + w for w in WAYS] \
    + ['death from the front', 'death from front headshot', 'death from the back', 'death from back headshot', 'death from right', 'death crouching headshot front']
if '--audit' in args:
    CLIPS = ['relaxed walk', 'walk forward', 'run forward'] + ['sprint ' + w for w in WAYS]
UP = Matrix(((1, 0, 0), (0, 0, 1), (0, -1, 0)))  # Blender's z up to the game's y up

def ours():
    raw = open(root / 'Assets/Models/Characters/characters_guard.glb', 'rb').read()
    n = struct.unpack_from('<I', raw, 12)[0]; d = json.loads(raw[20:20 + n]); data = raw[28 + n:]
    skin = d['skins'][0]; acc = d['accessors'][skin['inverseBindMatrices']]; view = d['bufferViews'][acc['bufferView']]
    m = np.frombuffer(data, '<f4', acc['count'] * 16, view.get('byteOffset', 0) + acc.get('byteOffset', 0)).reshape(-1, 4, 4).transpose(0, 2, 1)
    out = {}
    for j, i in zip(skin['joints'], m):
        name = d['nodes'][j].get('name', '')
        if name.startswith('mixamorig:'):
            b = Matrix(np.linalg.inv(i).tolist()); out[name[10:].rsplit('_', 1)[0]] = (b.to_quaternion().normalized(), b.translation.copy())
    return out

def load(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(PACK, name + '.fbx'))
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    return arm, {b.name.split(':')[1]: b for b in arm.pose.bones}

def turn(arm, m):
    return (UP @ (arm.matrix_world @ m).to_3x3().normalized()).to_quaternion()

T = ours()
arm, bones = load('idle')
rest = {n: (turn(arm, b.bone.matrix_local), UP @ (arm.matrix_world @ b.bone.head_local)) for n, b in bones.items()}
FIX = {}
for b in BONES:
    c = CHILD[b]
    mine = T[b][0].inverted() @ (T[c][1] - T[b][1]); theirs = rest[b][0].inverted() @ (rest[c][1] - rest[b][1])
    # Both skeletons turn their bones the same way; the hands only differ in shape.
    FIX[b] = Quaternion() if b in ('LeftHand', 'RightHand') else mine.rotation_difference(theirs)
    print('FIX', b, 'degrees', round(np.degrees(FIX[b].angle), 1), [round(v, 2) for v in mine.normalized()], [round(v, 2) for v in theirs.normalized()])
leg = lambda S: (S['LeftUpLeg'][1] - S['LeftLeg'][1]).length + (S['LeftLeg'][1] - S['LeftFoot'][1]).length
size = leg(T) / leg(rest)
drop = lambda S: S['Hips'][1].y - (S['LeftUpLeg'][1].y + S['RightUpLeg'][1].y) / 2
ankle = 0.128
print('SIZE', round(size, 3))

out = [struct.pack('<4sHH', b'MOVE', len(CLIPS), len(BONES))]
for name in CLIPS:
    arm, bones = load(name)
    first, last = (int(v) for v in arm.animation_data.action.frame_range)
    loops, death = not name.startswith(('death', 'turn')), name.startswith('death')
    hips, turns, feet = [], [], []
    for f in range(first, last + 1):
        bpy.context.scene.frame_set(f)
        p = UP @ (arm.matrix_world @ bones['Hips'].head)
        hips.append([p.x * size, (p.y - drop(rest) - rest['LeftFoot'][1].y) * size + drop(T) + ankle, p.z * size])
        turns.append([(turn(arm, bones[b].matrix) @ FIX[b]).normalized() for b in BONES])
        feet.append([list(UP @ (arm.matrix_world @ bones[b].head) - p) for b in ('LeftFoot', 'RightFoot')])
    hips, feet = np.array(hips), np.array(feet); n = len(hips) - 1
    travel = hips[-1] - hips[0]; travel[1] = 0
    if not death:
        hips -= np.linspace(0, 1, n + 1)[:, None] * travel
        hips[:, [0, 2]] -= hips[:, [0, 2]].mean(0)
    else:
        hips[:, [0, 2]] -= hips[0, [0, 2]]
        # Lying down, the hips rest on the ground and not on top of the boots.
        hips[:, 1] -= 0.09 * np.clip((0.55 - hips[:, 1]) / 0.3, 0, 1)
    if name.startswith('turn'):
        # The body's own turning is taken out: the game turns the soldier.
        for i in range(n + 1): 
            back = Quaternion((0, 1, 0), (-1 if 'left' in name else 1) * np.pi / 2 * i / n)
            turns[i] = [back @ q for q in turns[i]]
            hips[i] = back @ Vector(hips[i])
    if loops:
        shift = 0
        if 'walk' in name or 'run' in name or 'sprint' in name:
            way = travel / np.linalg.norm(travel)
            shift = int(np.argmax((feet[:n, 0] - feet[:n, 1]) @ way))
        order = [(i + shift) % n for i in range(n)] + [shift]
        hips, turns = hips[order], [turns[i] for i in order]
    print('CLIP', name, 'frames', len(hips), 'travel', travel.round(2), 'speed', round(float(np.linalg.norm(travel)) * 30 / n, 2), 'hips', hips[:, 1].min().round(2), hips[:, 1].max().round(2), 'shift', shift if loops else '-')
    out.append(struct.pack('<Hff', len(hips), travel[0], travel[2]))
    for h, q in zip(hips, turns):
        out.append(struct.pack('<3f', *h))
        for r in q: out.append(struct.pack('<4h', *(round(v * 32767) for v in (r.x, r.y, r.z, r.w))))
data = b''.join(out)
if target:
    with target.open('xb') as stream:
        stream.write(data)
    print('WROTE', len(data), target)
else:
    print('MOVE64', base64.b64encode(data).decode('ascii'))
