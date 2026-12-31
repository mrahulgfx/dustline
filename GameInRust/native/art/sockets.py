"""Puts the named places that hands, sights and reloads are measured from into every gun model: empty nodes under one `WeaponRoot`, in the gun's own space (y up, muzzle towards -z, one unit is 48 cm).
`textures.py` runs it after every export; run it alone after `hands.py ... join`: python art/sockets.py [folder of models]
Palms come from assets/grips.txt, sights and rails from the game's own tables, everything else is measured on each gun. Only the text part of the file changes; the meshes stay byte for byte."""
import json, os, re, struct, sys
import numpy as np
from hands import GRIPS, MODELS, quat, read, spread, unit
HERE = os.path.dirname(os.path.abspath(__file__)); SLOTS = ('m4a1', 'p226', 'ak', 'mp5', 'm110', 'eagle', 'm1014', 'm249')
PALMS = {'Grip_R': 'R', 'Grip_L': 'L', 'ReloadTarget': 'M', 'ForegripSocket': 'V', 'ForegripSocket_A': 'A'}
NAMES = ('WeaponRoot', 'AimPoint', 'Muzzle', 'MagazineSocket', 'BoltSocket', 'ShoulderAnchor', 'ShellEject', 'OpticSocket', *PALMS)
# Height and z of the port the cases leave by, as built in `guns.py` or, for the first two, as their artist marked it.
PORT = {'m4a1': (.128, .09), 'p226': (.118, .04), 'ak': (.127, .09), 'mp5': (.145, .06), 'm110': (.125, .04), 'eagle': (.128, .025), 'm1014': (.138, .045), 'm249': (.13, .02)}
# Empties look along their own -z: a case flies to the right, a little up and back.
OUT = quat(np.stack([unit(np.cross((0, 1, 0), (-.93, -.25, -.25))), unit(np.cross((-.93, -.25, -.25), np.cross((0, 1, 0), (-.93, -.25, -.25)))), unit(np.array((-.93, -.25, -.25)))], 1))

def tables():
    """Height of the sights and where an optic sits, for each gun, from the game."""
    game, attach = (open(os.path.join(HERE, '..', 'src', f), encoding='utf8').read() for f in ('game.rs', 'attach.rs'))
    sights = dict(re.findall(r'model: "fp_(\w+)".*?\bsight: ([\d.]+)', game)); mounts = re.findall(r'mount\(\[(\d).*?\], (Vec2::ZERO|Vec2::new\(.*?\))', attach); assert set(sights) == set(SLOTS) and len(mounts) == len(SLOTS), 'the tables in game.rs or attach.rs look different now'
    return {g: (float(sights[g]), [float(x) for x in re.findall(r'-?\d+\.\d*', at)] or [0, 0] if takes != '0' else None) for g, (takes, at) in zip(SLOTS, mounts)}
def palms():
    out = {}
    for w in map(str.split, open(GRIPS, encoding='utf8')):
        if w and w[0] == 'socket': out[tuple(w[1:4])] = ([float(x) for x in w[4:7]], [float(x) for x in w[7:11]])
    return out
def load(path):
    raw = open(path, 'rb').read(); n = struct.unpack_from('<I', raw, 12)[0]; return json.loads(raw[20:20 + n]), raw[20 + n:]
def measure(gun, sight, optic, folder):
    """Everything but the palms, from the first-person model, whose moving parts are apart."""
    d, rest = load(os.path.join(folder, f'fp_{gun}.glb')); b = rest[8:]; world = spread(d); above = {c: i for i, n in enumerate(d['nodes']) for c in n.get('children', [])}; parts = []
    for i, n in enumerate(d['nodes']):
        if 'mesh' not in n or 'skin' in n: continue
        home = i
        while home in above and d['nodes'][home].get('name') not in ('Magazine', 'ChargingHandle'): home = above[home]
        for p in d['meshes'][n['mesh']]['primitives']: v = read(d, b, p['attributes']['POSITION']); parts.append((n['name'], d['nodes'][home].get('name'), (np.c_[v, np.ones(len(v))] @ world[i].T)[:, :3]))
    pick = lambda test: np.concatenate([v for name, home, v in parts if test(name, home)] or [np.zeros((0, 3))]); every = pick(lambda *_: True); middle = lambda v: (v.min(0) + v.max(0)) / 2
    # What the hand takes to work the action: the knob of a side handle, or else the back of the slide.
    bolt = pick(lambda _, home: home == 'ChargingHandle'); side = bolt[:, 0].max() + bolt[:, 0].min(); knob = middle(bolt[abs(bolt[:, 0]) > abs(bolt[:, 0]).max() - .015] if abs(side) > .02 else bolt[bolt[:, 2] > bolt[:, 2].max() - .02])
    # The upper end of what is loaded, where it meets the gun; the M249's belt is no part of its box. A shell lies in its port.
    box = pick(lambda name, home: home == 'Magazine' and not (gun == 'm249' and 'steel' in name)); seat = middle(box[box[:, 1] > box[:, 1].max() - .02]); seat[1] = box[:, 1].max()
    if gun == 'm1014': seat = middle(box)
    leaf = pick(lambda name, _: name == 'RearIronSightGeometry' or '_sight_' in name or 'glass' in name)
    if not len(leaf): leaf = every[(abs(every[:, 1] - sight) < .015) & (abs(every[:, 0]) < .03)]
    aim = np.array([0, sight, leaf[:, 2].max()]); butt = every[every[:, 2] > every[:, 2].max() - .02]; shoulder = middle(butt); shoulder[[0, 2]] = 0, every[:, 2].max()
    y, z = PORT[gun]; near = every[(abs(every[:, 1] - y) < .03) & (abs(every[:, 2] - z) < .09) & (every[:, 0] < .045)]; muzzle = next(world[i][:3, 3] for i, n in enumerate(d['nodes']) if n.get('name') == 'MuzzleSocket')
    # An optic's own middle is .262 under its lens; a gun without a rail has it where its lens would be on the line of the sights.
    seen = np.array([0, *optic]) if optic else np.array([0, sight - .262, aim[2]]); level = (0, 0, 0, 1)
    return {'AimPoint': (aim, level), 'Muzzle': (muzzle, level), 'MagazineSocket': (seat, level), 'BoltSocket': (knob, level), 'ShoulderAnchor': (shoulder, level), 'ShellEject': (np.array([near[:, 0].max(), y, z]), OUT), 'OpticSocket': (seen, level)}
def write(folder=MODELS):
    known, held = tables(), palms()
    for gun in SLOTS:
        places = measure(gun, *known[gun], folder)
        for body, name in (('fp', f'fp_{gun}'), ('tp', 'rifle' if gun == 'm4a1' else f'gun_{gun}')):
            path = os.path.join(folder, name + '.glb')
            if not os.path.exists(path): continue
            d, rest = load(path); before = json.dumps(d); nodes, scene = d['nodes'], d['scenes'][d.get('scene', 0)]; mine = {i for i, n in enumerate(nodes) if n.get('name') in NAMES and 'mesh' not in n}
            # Ours are always the last ones, so taking them out moves no other number.
            assert mine == set(range(len(nodes) - len(mine), len(nodes))), f'{name}: a node of the model has the name of a socket'
            del nodes[len(nodes) - len(mine):]
            for n in [*nodes, scene]:
                key = 'nodes' if n is scene else 'children'
                if key in n: n[key] = [i for i in n[key] if i not in mine]
                if not n.get(key, 1): del n[key]
            all_of = dict(places)
            for node, hold in PALMS.items():
                # A gun nobody but the player carries has the player's holds, and one without a foregrip the support hand's.
                at = held.get((body, gun, hold)) or held.get(('fp', gun, hold)) or (held[body if (body, gun, 'L') in held else 'fp', gun, 'L'] if hold == 'V' else None)
                if at: all_of[node] = at
            root = {'name': 'WeaponRoot', 'children': list(range(len(nodes) + 1, len(nodes) + 1 + len(all_of)))}; top = scene['nodes']
            if len(top) == 1:
                assert np.allclose(spread(d)[top[0]], np.eye(4)), f'{name}: its root is not the gun\'s origin'
                nodes[top[0]].setdefault('children', []).append(len(nodes))
            else: top.append(len(nodes))
            nodes.append(root); nodes += [{'name': k, 'translation': [round(float(x), 5) for x in p], 'rotation': (np.array(q, float) / np.linalg.norm(q)).tolist()} for k, (p, q) in sorted(all_of.items())]
            if json.dumps(d) == before: continue
            text = json.dumps(d, separators=(',', ':')).encode(); text += b' ' * (-len(text) % 4)
            with open(path + '.new', 'wb') as f: f.write(struct.pack('<4sIIII', b'glTF', 2, 20 + len(text) + len(rest), len(text), 0x4E4F534A) + text + rest)
            os.replace(path + '.new', path); print(name + ':', len(all_of), 'sockets')
if __name__ == '__main__': write(*sys.argv[1:])
