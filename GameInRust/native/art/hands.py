"""Hand workshop: puts the hands of both skeletons on every gun the way the game does, measures them and takes close-up pictures.
Run: python art/hands.py <folder> fp|tp gun ... (each run writes its holds into the folder; several may run side by side), then python art/hands.py <folder> join, which leaves holds the folder does not have as they are, and python art/sockets.py. A gun written `m4a1:R` keeps only that hold; `mp5:fingers` only lays the fingers of the left hand anew.
All lengths are in the guns' own space (y up, muzzle towards -z, one unit is 48 cm)."""
import glob, json, math, os, struct, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); MODELS = os.path.join(HERE, '..', 'assets', 'models')
SIZE = .48
# Guns by name: the first-person model, and the model soldiers carry where there is one.
GUNS = {'m4a1': 'rifle', 'p226': None, 'ak': 'gun_ak', 'mp5': 'gun_mp5', 'm110': 'gun_m110', 'eagle': None, 'm1014': None, 'm249': None}
FINGERS = ('thumb', 'index', 'middle', 'ring', 'pinky')

def load(name):
    raw = open(os.path.join(MODELS, name + '.glb'), 'rb').read(); n = struct.unpack_from('<I', raw, 12)[0]; return json.loads(raw[20:20 + n]), raw[28 + n:]
def read(d, b, i):
    a = d['accessors'][i]; v = d['bufferViews'][a['bufferView']]; t = np.dtype({5120: 'i1', 5121: 'u1', 5122: '<i2', 5123: '<u2', 5125: '<u4', 5126: '<f4'}[a['componentType']])
    n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}[a['type']]; o = v.get('byteOffset', 0) + a.get('byteOffset', 0); step = v.get('byteStride') or t.itemsize * n
    out = np.ndarray((a['count'], n), t, b, o, (step, t.itemsize)).astype(float)
    return out / {5121: 255, 5123: 65535}[a['componentType']] if a.get('normalized') else out
def spin(q):
    x, y, z, w = np.array(q) / np.linalg.norm(q); return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
def matrix(n):
    if 'matrix' in n: return np.array(n['matrix']).reshape(4, 4).T
    m = np.eye(4); m[:3, :3] = spin(n.get('rotation', (0, 0, 0, 1))) * n.get('scale', (1, 1, 1)); m[:3, 3] = n.get('translation', (0, 0, 0)); return m
def about(axis, a):
    a = math.radians(a); x, y, z = np.array(axis) / np.linalg.norm(axis); c, s, t = math.cos(a), math.sin(a), 1 - math.cos(a)
    return np.array([[t * x * x + c, t * x * y - s * z, t * x * z + s * y], [t * x * y + s * z, t * y * y + c, t * y * z - s * x], [t * x * z - s * y, t * y * z + s * x, t * z * z + c]])
def spread(d):
    out = {}
    def go(i, above):
        out[i] = above @ matrix(d['nodes'][i])
        for c in d['nodes'][i].get('children', []): go(c, out[i])
    for r in d['scenes'][0]['nodes']: go(r, np.eye(4))
    return out
def unit(v): return v / np.linalg.norm(v)
def frame(x, across): x = unit(x); z = unit(np.cross(x, across)); return np.stack([x, np.cross(z, x), z], 1)

class Hand:
    """One hand of one skeleton: its skin, its bones, and the palm that everything is measured from."""
    def __init__(self, rig, left):
        self.rig, self.left = rig, left; d, b = load('fp_m4a1' if rig == 'fp' else 'characters_soldier_tac'); self.d = d; world = spread(d); names = {i: n.get('name', '') for i, n in enumerate(d['nodes'])}
        side = 'L' if left else 'R'; k = 1. if rig == 'fp' else 1 / SIZE
        if rig == 'fp':
            by = {v: i for i, v in names.items()}; wrist = by[f'Hand_{side}']
            # Thumb, index, middle, ring and little finger, from the knuckle on.
            chains = [[by[f'Bone_{side}.{n:03}'] for n in r] + [by[f'Bone_{side}.{r[-1]:03}_end']] for r in ((20, 21, 22), (5, 6, 7), (9, 10, 11), (13, 14, 15), (17, 18, 19))]
        else:
            by = {v[10:].rsplit('_', 1)[0]: i for i, v in names.items() if v.startswith('mixamorig:')}; full = 'Left' if left else 'Right'; wrist = by[full + 'Hand']
            chains = [[by[f'{full}Hand{f}{j}'] for j in (1, 2, 3, 4)] for f in ('Thumb', 'Index', 'Middle', 'Ring', 'Pinky')]
        self.wrist, self.chains = wrist, chains; up = np.linalg.inv(world[wrist]); self.world = world
        scale = np.diag([k, k, k, 1.])
        # Bones and skin as seen from the wrist, in the guns' units.
        inside = {wrist}; 
        def go(i):
            for c in d['nodes'][i].get('children', []): inside.add(c); go(c)
        go(wrist); self.bones = {i: scale @ up @ world[i] @ np.linalg.inv(scale) for i in inside}
        self.parent = {c: i for i in inside for c in d['nodes'][i].get('children', [])}
        self.order = []
        def walk(i): self.order.append(i); [walk(c) for c in d['nodes'][i].get('children', [])]
        walk(wrist)
        pos, tri, joints, weights = [], [], [], []; base = 0
        for n in d['nodes']:
            if 'skin' not in n or 'mesh' not in n or (rig == 'tp' and not n.get('name', '').startswith('soldier_lod0')): continue
            skin = d['skins'][n['skin']]; self.inverse = read(d, b, skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1); self.joints = skin['joints']
            for p in d['meshes'][n['mesh']]['primitives']:
                a = p['attributes']; v = read(d, b, a['POSITION']); pos.append(v); joints.append(read(d, b, a['JOINTS_0']).astype(int)); weights.append(read(d, b, a['WEIGHTS_0'])); tri.append(read(d, b, p['indices']).astype(int).reshape(-1, 3) + base); base += len(v)
        pos, joints, weights, tri = map(np.concatenate, (pos, joints, weights, tri)); weights = weights / weights.sum(1, keepdims=True)
        mine = np.isin(np.array(self.joints)[joints], list(inside)); keep = (weights * mine).sum(1) > .5
        tri = tri[keep[tri].all(1)]; used = np.unique(tri); renum = np.zeros(len(pos), int); renum[used] = np.arange(len(used))
        self.pos, self.ji, self.w, self.tri = np.c_[pos[used], np.ones(len(used))], joints[used], weights[used], renum[tri]; self.scale = scale; self.inside = inside
        at = lambda i: self.bones[i][:3, 3]
        index, middle, pinky = (at(chains[j][0]) for j in (1, 2, 4)); self.palm = frame(middle, index - pinky)
        # The palm's skin faces -z of that frame on a right hand and +z on a left one; make "out of the palm" explicit.
        self.out = self.palm[:, 2] * (1 if left else -1)
        curled = np.mean([at(c[3]) - at(c[0]) for c in chains[1:]], 0)
        if curled @ self.out < 0: self.out = -self.out
        self.along, self.across = self.palm[:, 0], np.cross(self.out, self.palm[:, 0]) * (1 if np.cross(self.out, self.palm[:, 0]) @ (index - pinky) > 0 else -1)
        self.knuckle = np.mean([at(c[0]) for c in chains[1:]], 0)
        skin = self.skin(self.bones); self.rest = skin; middle_palm = self.knuckle * .62
        thumbs = np.isin(np.array(self.joints)[self.ji[np.arange(len(self.ji)), self.w.argmax(1)]], chains[0]); skin = skin[~thumbs]
        near = skin[np.linalg.norm(np.cross(skin - middle_palm, self.out), axis=1) < .03]; self.thick = ((near - middle_palm) @ self.out).max(); self.centre = middle_palm + self.out * self.thick
        # The palm: x along the fingers, y out of the hand, z across it; its middle lies on the skin.
        self.socket = np.eye(4); y = unit(self.out - self.along * (self.out @ self.along)); self.socket[:3, :3] = np.stack([self.along, y, np.cross(self.along, y)], 1); self.socket[:3, 3] = self.centre
        self.index = {j: n for n, j in enumerate(self.joints)}; main = np.array(self.joints)[self.ji[np.arange(len(self.ji)), self.w.argmax(1)]]
        near = [set(c) | {self.parent[c[0]] for c in chains[1:]} if rig == 'fp' else set(c) for c in chains]
        self.part = [np.flatnonzero(np.isin(main, c[:4])) for c in chains]; self.flat = np.flatnonzero(~np.isin(main, [j for c in chains for j in c]))
        # Every joint where it stands, as one table, so that a pose is quick to try.
        self.fixed = np.stack([self.bones[j] if j in self.inside else self.scale @ up @ world[j] for j in self.joints]); self.back = np.stack([self.scale @ i for i in self.inverse])
    def pose(self, angles):
        """Bones for five fingers of five angles each: spread, three bends and roll, in degrees from straight; None keeps the model's own fingers."""
        out = dict(self.bones)
        if angles is None: return out
        for f, (c, (side, *bends, roll)) in enumerate(zip(self.chains, angles)):
            if f: ahead, inwards = self.along, self.out
            else:
                # The thumb starts out towards the index side; `side` brings it round in front of the palm.
                ahead = unit(self.along * .62 + self.across * .78); inwards = unit(self.out * .8 - self.across * .6 + self.along * .1)
                ahead = about(self.along, side * (1 if np.cross(self.along, self.across) @ self.out > 0 else -1)) @ ahead; inwards = unit(inwards - ahead * (inwards @ ahead))
            axis = np.cross(ahead, inwards); at = out[c[0]][:3, 3].copy(); total = 0
            if f: ahead = about(self.out, side) @ ahead; axis = about(self.out, side) @ axis
            axis = about(ahead, roll) @ axis
            for j in range(3):
                was = self.bones[c[j]]; step = self.bones[c[j + 1]][:3, 3] - was[:3, 3]; total += bends[j]
                a, b = unit(step), ahead; v = np.cross(a, b); s = np.linalg.norm(v); arc = about(v, math.degrees(math.atan2(s, a @ b))) if s > 1e-6 else np.eye(3)
                turn = about(axis, total) @ arc; m = np.eye(4); m[:3, :3] = turn @ was[:3, :3]; m[:3, 3] = at; out[c[j]] = m; at = at + turn @ step
            end = self.bones[c[3]].copy(); end[:3, :3] = turn @ end[:3, :3]; end[:3, 3] = at; out[c[3]] = end
        return out
    def some(self, bones, which):
        """The same as `skin`, for part of the points."""
        m = self.fixed.copy()
        for n, j in enumerate(self.joints):
            if j in self.inside: m[n] = bones[j]
        m = m @ self.back; ji, w = self.ji[which], self.w[which]
        return np.einsum('vs,vsij,vj->vi', w, m[ji], self.pos[which])[:, :3]
    def skin(self, bones):
        """Every point of the hand's skin for these bones, seen from the wrist."""
        out = np.zeros((len(self.pos), 3)); up = np.linalg.inv(self.world[self.wrist])
        for n, (j, inv) in enumerate(zip(self.joints, self.inverse)):
            m = bones[j] @ self.scale @ inv if j in self.inside else self.scale @ up @ self.world[j] @ inv
            for s in range(4):
                hit = (self.ji[:, s] == n) & (self.w[:, s] > 0)
                if hit.any(): out[hit] += self.w[hit, s:s + 1] * (self.pos[hit] @ m.T)[:, :3]
        return out
def gun(name):
    """The gun's triangles, by part."""
    d, b = load(name); world = spread(d); out = []
    for i, n in enumerate(d['nodes']):
        if 'mesh' not in n or 'skin' in n: continue
        for p in d['meshes'][n['mesh']]['primitives']:
            v = read(d, b, p['attributes']['POSITION']); out.append(((np.c_[v, np.ones(len(v))] @ world[i].T)[:, :3], read(d, b, p['indices']).astype(int).reshape(-1, 3), n['name']))
    return out
def now(hand, name):
    """Where the game puts this hand before this work: the wrist in the gun's space."""
    m = np.eye(4)
    if hand.rig == 'fp':
        d, _ = load('fp_' + name); world = spread(d); i = next(i for i, n in enumerate(d['nodes']) if n.get('name') == ('Hand_L' if hand.left else 'Hand_R')); return world[i], {j: np.linalg.inv(world[i]) @ world[j] for j in hand.inside}
    m[:3, 3] = (-.11, -.06, -.02) if hand.left else (.08, -.09, .48)
    grip = frame((.75, .3, -.7), (-.6, 0, -.7)) if hand.left else frame((-.1, .16, -1), (0, 1, 0)); m[:3, :3] = grip @ hand.palm.T
    return m, hand.bones

class Solid:
    """How far any place near `middle` is from the outside of the gun; negative inside it."""
    CELL = .005
    def __init__(self, parts, middle, half=.34):
        from scipy.ndimage import distance_transform_edt
        self.low = np.array(middle) - half; n = int(2 * half / self.CELL); wind = np.zeros((n, n, n + 1), np.int16)
        for v, t, *_ in parts:
            a, b, c = (((v[t[:, k]] - self.low) / self.CELL) - .5 for k in range(3))
            lo, hi = np.minimum(np.minimum(a, b), c), np.maximum(np.maximum(a, b), c); keep = np.flatnonzero((hi > 0).all(1) & (lo < n).all(1))
            # Along x, every triangle a line passes through takes it into the solid or out of it.
            for i in keep:
                p, q, s = a[i], b[i], c[i]; y0, z0 = np.maximum(np.ceil(lo[i, 1:]), 0).astype(int); y1, z1 = np.minimum(np.floor(hi[i, 1:]), n - 1).astype(int)
                if y1 < y0 or z1 < z0: continue
                area = (q[1] - p[1]) * (s[2] - p[2]) - (s[1] - p[1]) * (q[2] - p[2])
                if abs(area) < 1e-9: continue
                y, z = np.meshgrid(np.arange(y0, y1 + 1), np.arange(z0, z1 + 1), indexing='ij'); y = y + 1e-4; z = z + 1.7e-4
                u = ((y - p[1]) * (s[2] - p[2]) - (s[1] - p[1]) * (z - p[2])) / area; w = ((q[1] - p[1]) * (z - p[2]) - (y - p[1]) * (q[2] - p[2])) / area
                hit = (u >= 0) & (w >= 0) & (u + w <= 1)
                if hit.any():
                    x = np.clip(np.ceil(p[0] + u[hit] * (q[0] - p[0]) + w[hit] * (s[0] - p[0])), 0, n).astype(int); yy, zz = np.nonzero(hit); np.add.at(wind, (yy + y0, zz + z0, x), -1 if area > 0 else 1)
        full = (np.cumsum(wind, 2)[:, :, :n] > 0).transpose(2, 0, 1); self.full = full
        self.far = (distance_transform_edt(~full) - distance_transform_edt(full)) * self.CELL
    def __call__(self, p):
        from scipy.ndimage import map_coordinates
        return map_coordinates(self.far, ((p - self.low) / self.CELL - .5).T, order=1, mode='nearest')

DEEP = .005  # a glove gives by 2.4 mm
def on(m, p): return p @ m[:3, :3].T + m[:3, 3]
def rigid(v):
    a = np.linalg.norm(v[3:]); m = np.eye(4); m[:3, 3] = v[:3]
    if a > 1e-9: m[:3, :3] = about(v[3:], math.degrees(a))
    return m
# What a hand can do: spread, three bends and roll of the thumb, then of a finger.
LOW, HIGH = np.array([[-40, -45, -5, -5, -70]] + [[-12, -8, 0, 0, -14]] * 4, float), np.array([[125, 60, 50, 65, 70]] + [[12, 92, 105, 72, 14]] * 4, float)
def artist(fp, model):
    """The hand its artist put on the M4A1 or the P226: the palm in the gun's space and the angles of every finger."""
    from scipy.optimize import least_squares
    d, _ = load(model); world = spread(d); names = {n.get('name'): i for i, n in enumerate(d['nodes'])}; mine = lambda i: names[fp.d['nodes'][i]['name']]; wrist = world[mine(fp.wrist)]; out = []
    for f, c in enumerate(fp.chains):
        want = np.array([(np.linalg.inv(wrist) @ world[mine(j)])[:3, 3] for j in c]); want -= want[0]
        def miss(v):
            a = [[0, 0, 0, 0, 0]] * 5; a[f] = v; b = fp.pose(a); p = np.array([b[j][:3, 3] for j in c]); return np.r_[(p - p[0] - want)[1:].ravel(), (v - first) * 6e-5]
        first = np.array([60, 0, 20, 20, 0] if f == 0 else [0, 40, 40, 20, 0], float); tries = [first] if f else [np.array([s, u, 20, 20, o], float) for s in (0, 60, 100) for u in (-20, 20) for o in (-40, 0, 40)]
        def one(v): nonlocal first; first = v; return least_squares(miss, v, diff_step=1e-3, bounds=(LOW[f], HIGH[f]))
        out.append(min((one(v) for v in tries), key=lambda x: x.cost).x)
    return wrist @ fp.socket, np.array(out), world[mine(fp.chains[1][3])][:3, 3]
def fit(hand, palm, angles, solid, trigger=None, free=.6, goals=(), ways=((0, 0, 0), (0, .03, 0), (0, -.03, 0)), fence=None, rest=5., lid=None, stay=False):
    """Moves and closes a hand from a first pose until it lies on this gun: the forefinger of the right hand goes to the `trigger`.
    `goals` are places for single joints (finger, joint, place, weight), `ways` are shifts to start from, some with another turn of the thumb, `fence` is a trigger whose guard keeps the fingers out, `rest` is how much the palm wants to touch, `lid` a height the hand stays under, `stay` leaves the palm and the thumb and only lays the four fingers side by side."""
    from scipy.optimize import least_squares
    rng = np.random.default_rng(3); some = lambda a, n: a if len(a) <= n else rng.choice(a, n, False)
    main = np.array(hand.joints)[hand.ji[np.arange(len(hand.ji)), hand.w.argmax(1)]]; pads = [[some(np.flatnonzero(main == c[j]), 70) for j in (1, 2)] for c in hand.chains]; flat = some(hand.flat, 160)
    # The skin that should touch, and skin from everywhere else, the root of the thumb too, that only has to stay outside.
    groups = [flat] + [g for p in pads for g in p]; cuts = np.cumsum([len(g) for g in groups]); bulk = np.concatenate([some(np.flatnonzero(main == j), 24) for j in np.unique(main)]); back = np.linalg.inv(hand.socket); turn = lambda v: palm @ rigid(v[:6]) @ back
    first = np.isin(main, [*hand.chains[1], hand.parent[hand.chains[1][0]]]) if trigger is not None else np.zeros(len(main), bool)
    def far(p, who):
        """The wire of a trigger guard is too thin to push anything out: the forefinger stays inside it, the others outside."""
        d = solid(p)
        if lid is not None: d = np.minimum(d, lid - p[:, 1])
        if fence is None: return d
        q = p - fence; box = lambda y0, y1, z0, z1: (lambda e: np.minimum(e.max(1), 0) + np.linalg.norm(np.maximum(e, 0), axis=1))(np.stack([abs(p[:, 0]) - .013, np.maximum(y0 - q[:, 1], q[:, 1] - y1), np.maximum(z0 - q[:, 2], q[:, 2] - z1)], 1))
        return np.minimum(d, np.where(first[who], np.minimum(box(-.08, .03, -.07, -.026), box(-.08, -.038, -.07, .068)), box(-.046, .03, -.03, .068)))
    move = np.zeros((5, 5), bool); move[:, 1:4] = True; move[0, :] = not stay; low, high = LOW[move] / 60, HIGH[move] / 60; start = np.r_[np.zeros(6), np.clip(angles[move] / 60, low + 1e-3, high - 1e-3)]
    def full(v): a = angles.copy(); a[move] = v[6:] * 60; return a
    def cost(v, every):
        a = full(v); m = turn(v); bones = hand.pose(a); d = far(on(m, hand.some(bones, every)), every); parts = np.split(d[:cuts[-1]], cuts[:-1]); touch = [np.sort(p)[:6].mean() for p in parts]
        pull = [max(touch[0] + .002, 0) * rest] + [0 if f == 1 and trigger is not None else max(touch[1 + 2 * f + j] + .002, 0) * (2.5 if f else 1.5) for f in range(5) for j in (0, 1)]
        aim = [(on(m, bones[hand.chains[f][j]][:3, 3]) - at) * weight for f, j, at, weight in goals]
        # The last two joints of a finger share one tendon, and neighbours stay together.
        limit = np.r_[(a[1:, 3] - a[1:, 2] * .65) * (3e-3 if stay else 2.5e-4), np.diff(a[2 if trigger is not None else 1:, 1:3], axis=0).ravel() * (3e-3 if stay else 7e-4)]
        return np.r_[np.maximum(-d - DEEP * .6, 0) * 5, pull, np.ravel(aim), v[:3] * free, v[3:6] * .1, (v[6:] - start[6:]) * .016, limit]
    reach = [1e-4] * 6 if stay else [.2] * 3 + [.6] * 3; bounds = np.r_[np.negative(reach), low], np.r_[reach, high]; every = np.concatenate(groups + [bulk]); found = []
    for push in ways:
        at = start.copy(); at[:3] = palm[:3, :3].T @ np.array(push[:3], float); at[6] = np.clip(at[6] + sum(push[3:]) / 60, low[0] + 1e-3, high[0] - 1e-3); found.append(least_squares(cost, at, diff_step=2e-3, max_nfev=22, bounds=bounds, args=(every,)))
    # The two best ones again, now with every place where the skin is still in the gun.
    best = []
    for r in sorted(found, key=lambda r: r.cost)[:2]:
        seen = every
        for _ in range(3):
            d = far(on(turn(r.x), hand.some(hand.pose(full(r.x)), np.arange(len(main)))), np.arange(len(main))); worst = np.argsort(d)[:150]; seen = np.unique(np.r_[seen[cuts[-1]:], worst[d[worst] < 0]]); seen = np.r_[every[:cuts[-1]], seen]
            r = least_squares(cost, np.clip(r.x, bounds[0] + 1e-6, bounds[1] - 1e-6), diff_step=2e-3, max_nfev=12, bounds=bounds, args=(seen,))
        best.append(r)
    best = min(best, key=lambda r: r.cost); return palm @ rigid(best.x[:6]), full(best.x)
# Where the tip of the forefinger belongs: just in front of the trigger, a little past the middle (z and height as in `guns.py`).
ARTIST = (-.012, -.003, .148)  # where the trigger was on the gun the artist's hands were made for
TRIGGER = {'m4a1': (-.012, -.02, .197), 'p226': (-.012, .009, -.014), 'ak': (-.012, .005, .198), 'mp5': (-.012, 0, .198), 'm110': (-.012, -.008, .198), 'm1014': (-.012, -.004, .198), 'm249': (-.012, -.012, .2), 'eagle': (-.012, -.006, -.012)}
# Where the foregrips go on the rifles that take one (height and z, as in `attach.rs`).
MOUNT = {'m4a1': (.056, -.4), 'ak': (.026, -.29), 'mp5': (.056, -.29)}
def facing(along, out, at):
    """A palm facing `out` with its fingers along `along`, its middle at `at`."""
    m = np.eye(4); y = unit(np.array(out, float)); x = np.array(along, float); x = unit(x - y * (x @ y)); m[:3, :3] = np.stack([x, y, np.cross(x, y)], 1); m[:3, 3] = at; return m
def shut(v, tri):
    """A hand closed at the wrist, so that it can be told what is inside it."""
    _, same = np.unique(v.round(5), axis=0, return_inverse=True); same = same.ravel(); edges = np.concatenate([tri[:, (a, b)] for a, b in ((0, 1), (1, 2), (2, 0))]); have = {(same[a], same[b]) for a, b in edges}
    rim = np.array([(b, a) for a, b in edges if (same[b], same[a]) not in have]); return np.r_[v, [v[rim[:, 0]].mean(0)]], np.r_[tri, np.c_[rim, np.full(len(rim), len(v))]]
def hull(v):
    """The convex body around some points."""
    from scipy.spatial import ConvexHull
    h = ConvexHull(v); t = h.simplices.copy(); a, b, c = (v[t[:, k]] for k in range(3)); wrong = (np.cross(b - a, c - a) * h.equations[:, :3]).sum(1) < 0; t[wrong] = t[wrong][:, ::-1]; return v, t, 'hull'
KNIFE, FURTHER = 25, 35  # degrees between the handle and the line of the knuckles, and how much further round it the fingertips close
DRAPE = (-.03, .01, .01)  # where the end of the thumb lies, from the second bone of the middle finger
WRAP = np.array([[95, 0, 20, 25, 0]] + [[0, 35, 45, 28, 0]] * 4, float)
# The M4A1's handguard and magazine are open shells: filled, so that they can push a hand out.
FILL = {'m4a1': lambda parts: [hull(np.concatenate([v[(v[:, 2] > -.47) & (v[:, 2] < -.2) & (v[:, 1] < .19)] for v, _, n in parts if 'agazine' not in n])), hull(np.concatenate([v[v[:, 1] < -.03] for v, _, n in parts if 'agazine' in n]))]}
def solve(name, rig, hands):
    """Every hold of one gun: the palm in the gun's space, the fingers, and how deep the skin is in the gun.
    R and L are the two hands on it, M is the left hand on its magazine, V and A on a vertical or angled foregrip."""
    if name == 'knife':
        # A fist round the handle, which runs slantwise over the roots of the fingers. The left hand strikes with it.
        from scipy.optimize import least_squares
        h = hands[rig, True]; parts = gun('knife'); slant = math.radians(KNIFE); solid = Solid(parts, (0, 0, 0)); palm = facing((0, -math.cos(slant), math.sin(slant)), (-1, 0, 0), (.03, .03, .012))
        palm, angles = fit(h, palm, np.array([[80, 0, 20, 25, 0]] + [[0, 60, 65, 35, 0]] * 4, float), solid, free=.4, ways=((-.02, 0, 0), (-.03, 0, 0)))
        # From there the fingertips go on round the handle until they press on it from the far side.
        bones = h.pose(angles); tips = []
        for f in range(1, 5):
            x, y, z = on(palm @ np.linalg.inv(h.socket), bones[h.chains[f][3]][:3, 3]); turned = math.atan2(y, x) - math.radians(FURTHER); tips.append((f, 3, np.array([.036 * math.cos(turned), .036 * math.sin(turned), z]), 1.2))
        palm, angles = fit(h, palm, angles, solid, free=.6, goals=tips, ways=((0, 0, 0), (0, .01, 0)))
        # Then the thumb, laid over the ends of the first two fingers.
        m = palm @ np.linalg.inv(h.socket); own = np.array(h.joints)[h.ji[np.arange(len(h.ji)), h.w.argmax(1)]]; skin = on(m, h.skin(h.pose(angles))); lumps = [skin[own == h.chains[f][j]] for f in (1, 2) for j in (0, 1, 2)]
        full = Solid(parts + [hull(q) for q in lumps if len(q) > 8], (0, 0, 0)); mine = np.flatnonzero(np.isin(own, h.chains[0])); joint = own[mine]; pads = [joint == h.chains[0][j] for j in (1, 2)]; over = lumps[4].mean(0) + DRAPE
        low, high = np.array([-20, -45, 0, 0, -70.]), np.array([125, 60, 50, 65, 70.])
        def cost(v):
            a = angles.copy(); a[0] = v; b = h.pose(a); d = full(on(m, h.some(b, mine))); d = np.where(joint == h.chains[0][0], np.maximum(d, -.004), d)
            return np.r_[np.maximum(-d - .003, 0) * 5, [max(np.sort(d[q])[:8].mean(), 0) * 5 for q in pads], (on(m, b[h.chains[0][3]][:3, 3]) - over) * 1.2, (v - (70, 0, 15, 20, 0)) * (3e-5, 5e-5, 8e-5, 8e-5, 5e-5)]
        best = min((least_squares(cost, np.array([x, y, 15, 20, z], float), diff_step=2e-3, max_nfev=20, bounds=(low, high)) for x in (30, 70, 110) for y in (-15, 25) for z in (-30, 30)), key=lambda r: r.cost); angles[0] = best.x
        return {'L': (palm, angles, solid(on(m, h.skin(h.pose(angles)))))}
    pistol = name in ('p226', 'eagle'); parts = gun('fp_' + name if rig == 'fp' else GUNS[name]); parts += FILL.get(name, lambda p: [])(parts); out = {}; size = .4 if rig == 'tp' else .34
    def lay(key, palm, angles, solid, trigger=None, free=.6, **more):
        h = hands[rig, key != 'R']; palm, angles = fit(h, palm, angles, solid, trigger, free, **more); skin = on(palm @ np.linalg.inv(h.socket), h.some(h.pose(angles), np.arange(len(h.pos)))); out[key] = (palm, angles, solid(skin)); return skin
    pull = np.array(TRIGGER[name]); at = lambda *v: pull + v; reach = [(1, 3, pull, 2.5), (1, 2, at(.048, .003, .008), np.array([.2, .5, .3]))]; bend = lambda thumb, *fingers: np.array([thumb, *fingers], float)
    # The slide of the P226 comes back right over its beavertail: the web of the hand belongs under that.
    lid = {'p226': .05, 'm4a1': .06}.get(name)
    if pistol:
        # Both thumbs forward: the web of the right hand high on the back, the left palm on the free side of the grip, its fingers over the right ones and under the guard.
        right = lay('R', facing((0, -.12, -1), (-.97, 0, -.25), at(.05, -.03, .187)), bend([95, 0, 10, 10, 0], [0, 15, 40, 30, 0], *[[0, 40, 60, 35, 0]] * 3), Solid(parts, at(0, 0, .15), size), pull, goals=reach + [(0, 3, at(-.04, .035, .045), .5)], ways=((0, 0, 0), (.02, 0, .02), (0, .02, 0), (0, -.02, -.01)), fence=pull, lid=lid)
        skin, tri = shut(right, hands[rig, False].tri)
        lay('L', facing((.15, -.42 if name == 'p226' else -.25, -.9), (.95, .1, -.1), at(-.05, -.055, .155)), bend([70, 0, 5, 5, 0], *[[0, 45, 55, 30, 0]] * 4), Solid(parts + [(skin, tri, 'hand')], at(0, 0, .15), size), goals=[(0, 3, at(-.042, .012, -.04), .5)], ways=((0, 0, 0), (-.03, 0, 0), (-.02, -.03, 0)), fence=pull, lid=lid)
    else:
        palm, angles, _ = artist(hands['fp', False], 'fp_m4a1'); palm[:3, 3] += pull - np.array(ARTIST); lay('R', palm, angles, Solid(parts, palm[:3, 3], size), pull, goals=reach + [(0, 3, at(-.038, -.035, .09), .4)] + [(2, 3, at(-.03, -.06, .08), .8)] * (name in ('m4a1', 'ak')), ways=((0, 0, 0), (0, 0, .03), (.02, .02, .015), (.02, .03, .03), (.02, 0, .03, 30), (0, -.03, .02, -25)), fence=pull, lid=lid)
        palm, angles, _ = artist(hands['fp', True], 'fp_m4a1'); lay('L', palm, angles, Solid(parts, palm[:3, 3], size), goals=[(0, 3, np.array([-.065, .135, -.35]), np.array([.15, .3, .3]))])
        # The M249 has an upright grip of its own under the handguard.
        if name == 'm249' and rig == 'fp': lay('L', facing((.2, .25, -.95), (.95, .05, .3), (-.036, -.115, -.235)), WRAP, Solid(parts, np.array((-.036, -.115, -.235)), size), free=.3, ways=((0, 0, 0), (0, 0, .03), (-.03, 0, .02), (0, -.03, 0)))
    # The magazine is a node of the first-person models and a mesh of the soldiers' ones.
    d, b = load('fp_' + name if rig == 'fp' else GUNS[name]); world = spread(d); nodes = d['nodes']; under = set()
    def go(i): under.add(i); [go(c) for c in nodes[i].get('children', [])]
    [go(i) for i, n in enumerate(nodes) if n.get('name') in ('Magazine', 'rifle_magazine')]
    v = np.concatenate([(np.c_[read(d, b, q['attributes']['POSITION']), np.ones(d['accessors'][q['attributes']['POSITION']]['count'])] @ world[i].T)[:, :3] for i in under if 'mesh' in nodes[i] for q in d['meshes'][nodes[i]['mesh']]['primitives']])
    low, high = v.min(0), v.max(0); y = low[1] + (high[1] - low[1]) * .3; ring = v[abs(v[:, 1] - y) < .06]; ring = ring if len(ring) else v
    more = {'ways': ((0, 0, 0), (0, 0, .03), (-.03, 0, .02), (0, -.03, 0), (-.02, 0, .03, -35), (-.03, .02, .02, 30))}; under = np.array([[60, 0, 10, 10, 0]] + [[0, 20, 25, 15, 0]] * 4, float)
    # A pistol's magazine and the big box of the M249 are pushed up from below; a shell lies between the thumb and two fingers, and goes into the port with their tips.
    if name == 'm249': palm, angles = facing((.45, .1, -.9), (.15, .97, .1), ((low[0] + high[0]) / 2, low[1], (low[2] + high[2]) / 2)), under
    elif pistol:
        # The palm under the edge of the base plate, the thumb up one side and the fingers up the other; pointing upwards spares the wrist, whose arm comes from below. The grip is no part of it: it closes round the magazine only when the hand lets go.
        w, z = high[0], (ring[:, 2].min() + ring[:, 2].max()) / 2; side = lambda s, up, z1: np.array([s * (w + .016), low[1] + up, z + z1]); parts = [q for q in parts if 'agazine' in q[2]]
        palm, angles = facing((.2, .65, -.73), (.7, .6, .35), (-w - .02, low[1] + .01, z + .035)), np.array([[24, 9, 8, 42, 50]] + [[0, 45, 35, 20, 0]] * 4, float)
        more = {'goals': [(0, 3, side(-1, .1, .005), .8), (1, 3, side(1, .1, -.02), .8), (2, 3, side(1, .08, 0), .8), (3, 3, side(1, .06, .015), .8)], 'ways': ((0, 0, 0), (0, 0, .03), (-.03, 0, .02), (0, -.03, 0), (0, 0, 0, 30))}
    elif name == 'm1014':
        c = (low + high) / 2; port = min(v[:, 1].min() for v in [np.concatenate([v[(abs(v[:, 2] + .02) < .12) & (abs(v[:, 0]) < .03)] for v, _, n in parts if 'body' in n])])
        palm, angles = facing((.35, .35, -.87), (.2, .93, .3), c + (-.045, -.1, .1)), np.array([[60, 0, 20, 20, 0]] + [[0, 45, 45, 25, 0]] * 4, float); more = {'rest': 0, 'goals': [(0, 3, c + (-.026, -.004, -.012), 2), (1, 3, c + (.026, -.004, -.022), 2), (2, 3, c + (.026, -.006, .014), 2)], 'ways': ((0, 0, 0), (0, -.03, 0), (.03, 0, -.03), (0, 0, 0, 40))}; parts = [(v if 'magazine' in n else v + (0, high[1] - port, 0), t, n) for v, t, n in parts]
    else: palm, angles = facing((.2, .3, -.93), (.95, .1, .25), (ring[:, 0].min(), y, (ring[:, 2].min() + ring[:, 2].max()) / 2 + .02)), WRAP
    lay('M', palm, angles, Solid(parts, palm[:3, 3], size), free=.3, **more)
    if name in MOUNT and rig == 'fp':
        up, z = MOUNT[name]
        for key, model in (('V', 'grip_v'), ('A', 'grip_a')):
            fitted = [(v + (0, up, z), t, n) for v, t, n in gun(model)]; v = np.concatenate([f[0] for f in fitted]); low, high = v.min(0), v.max(0); mid = (low + high) / 2
            palm = facing((.2, .05, -.98), (.95, .05, .3), (low[0], low[1] + (high[1] - low[1]) * .34, mid[2] + .03)) if key == 'V' else out['L'][0].copy(); angles = WRAP if key == 'V' else out['L'][1]
            if key == 'A': palm[:3, 3] += (0, (low[1] - up) * .5, mid[2] - palm[2, 3] + .02)
            lay(key, palm, angles, Solid(parts + fitted, palm[:3, 3], size), free=.3, ways=((0, 0, 0), (0, 0, .03), (-.03, 0, .02), (0, -.03, 0)), lid=up - .005 if key == 'V' else None)
    return out

def tidy(name, rig, hands):
    """The left hand where grips.txt has it, with its fingers laid side by side round the gun."""
    row = {w[0]: np.array(w[4:], float) for w in map(str.split, open(GRIPS, encoding='utf8')) if w[1:4] == [rig, name, 'L']}; palm = np.eye(4); palm[:3, 3] = row['socket'][:3]; palm[:3, :3] = spin(row['socket'][3:]); angles = row['fingers'].reshape(5, 5); mean = angles[1:, 1:4].mean(0)
    h = hands[rig, True]; parts = gun('fp_' + name if rig == 'fp' else GUNS[name]); solid = Solid(parts + FILL.get(name, lambda p: [])(parts), palm[:3, 3], .4 if rig == 'tp' else .34); tries = []
    # The most bent fingers that stay out of the gun (7 mm at most, for a soldier): one that starts inside may not find its way out.
    for much in ((1, 1, 1), (1, .6, .6), (.7, .6, .6), (.8, .4, .4), (1, .3, .3), (.6, .2, .2)):
        start = angles.copy(); start[1:, 1:4] = mean * much; _, a = fit(h, palm, start, solid, ways=((0, 0, 0),), stay=True); tries.append((palm, a, solid(on(palm @ np.linalg.inv(h.socket), h.skin(h.pose(a))))))
    return {'L': next((t for t in tries if t[2].min() * SIZE > -.007), max(tries, key=lambda t: t[2].min()))}

def thumbs(name, rig, hands):
    """Holds from grips.txt whose thumb is bent like a hook get a natural one: its last joints nearly straight, its end on the gun. All else stays."""
    from scipy.optimize import least_squares
    rows = {(w[0], w[3]): np.array(w[4:], float) for w in map(str.split, open(GRIPS, encoding='utf8')) if w[1:3] == [rig, name]}; out = {}
    parts = gun('fp_' + name if rig == 'fp' else GUNS[name]); parts += FILL.get(name, lambda p: [])(parts)
    for key in 'RLVA':
        if ('fingers', key) not in rows: continue
        angles = rows['fingers', key].reshape(5, 5); s = rows['socket', key]
        if angles[0, 2] <= 25 and angles[0, 3] <= 30: continue
        palm = np.eye(4); palm[:3, 3] = s[:3]; palm[:3, :3] = spin(s[3:]); h = hands[rig, key != 'R']; m = palm @ np.linalg.inv(h.socket)
        extra = [(v + (0, *MOUNT[name]), t, n) for v, t, n in gun('grip_v' if key == 'V' else 'grip_a')] if key in 'VA' else []
        solid = Solid(parts + extra, palm[:3, 3], .4 if rig == 'tp' else .34); own = np.array(h.joints)[h.ji[np.arange(len(h.ji)), h.w.argmax(1)]]
        mine = np.flatnonzero(np.isin(own, h.chains[0])); end = np.isin(own[mine], h.chains[0][2:]); near = np.flatnonzero(np.isin(own, h.chains[1])); other = on(m, h.some(h.pose(angles), near))[::3]
        low, high = np.array([-40, -30, 0, 0, -50.]), np.array([125, 45, 22, 26, 50.]); easy = np.array([70, 0, 10, 12, 0.])
        def cost(v):
            a = angles.copy(); a[0] = v; skin = on(m, h.some(h.pose(a), mine)); d = solid(skin); gap = np.linalg.norm(skin[end][::4, None] - other[None], axis=2).min(1)
            return np.r_[np.maximum(-d - .004, 0) * 5, max(d[end].min(), 0) * 6, np.maximum(.012 - gap, 0) * 2, (v - easy) * (1e-4, 2e-4, 4e-4, 4e-4, 2e-4)]
        tries = [least_squares(cost, np.array([x, y, 8, 10, z], float), diff_step=2e-3, max_nfev=14, bounds=(low, high)) for x in (15, 55, 100) for y in (-15, 20) for z in (-25, 15)]
        best = min(tries, key=lambda r: r.cost); angles[0] = best.x; d = solid(on(m, h.some(h.pose(angles), mine))); print(name, key, np.round(best.x), f'cost {best.cost:.2e} deepest {-d.min() * SIZE * 1000:.1f} mm, end {d[end].min() * SIZE * 1000:.1f} mm off'); out[key] = (palm, angles, d)
    return out

def stage():
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True); s = bpy.context.scene
    for name, c, rough in (('gun', (.09, .1, .11), .45), ('hand', (.55, .4, .24), .8), ('mark', (.9, .1, .05), .5)):
        m = bpy.data.materials.new(name); m.use_nodes = True; n = m.node_tree.nodes['Principled BSDF']; n.inputs['Base Color'].default_value = (*c, 1); n.inputs['Roughness'].default_value = rough
    s.world = bpy.data.worlds.new('w'); s.world.use_nodes = True; s.world.node_tree.nodes['Background'].inputs[0].default_value = (.6, .65, .72, 1)
    for turned, power in (((.7, .3, .6), 3.2), ((-.9, -.5, 2.5), 1.6)): sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = power; sun.rotation_euler = turned; s.collection.objects.link(sun)
    s.render.engine = 'BLENDER_EEVEE'; s.eevee.taa_render_samples = 8; s.render.image_settings.file_format = 'JPEG'
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.clip_start = .01
def show(name, v, tri, kind, smooth=True):
    import bpy
    me = bpy.data.meshes.new(name); me.from_pydata([(x, -z, y) for x, y, z in v], [], [tuple(map(int, t)) for t in tri]); me.materials.append(bpy.data.materials[kind]); smooth and me.shade_smooth()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); return o
def snap(path, eye, at, fov=30, size=(480, 400)):
    import bpy
    from mathutils import Vector
    s = bpy.context.scene; up = lambda p: Vector((p[0], -p[2], p[1])); c = s.camera; c.location = up(eye); c.rotation_euler = (up(at) - c.location).to_track_quat('-Z', 'Y').to_euler(); c.data.angle = math.radians(fov)
    s.render.resolution_x, s.render.resolution_y = size; s.render.filepath = path; bpy.ops.render.render(write_still=True)

GRIPS = os.path.join(HERE, '..', 'assets', 'grips.txt')
def quat(m):
    w = math.sqrt(max(0, 1 + m[0, 0] + m[1, 1] + m[2, 2])) / 2
    if w > .1: return np.array([m[2, 1] - m[1, 2], m[0, 2] - m[2, 0], m[1, 0] - m[0, 1], 4 * w * w]) / (4 * w)
    i = int(np.argmax(np.diag(m[:3, :3]))); j, k = (i + 1) % 3, (i + 2) % 3; s = math.sqrt(1 + m[i, i] - m[j, j] - m[k, k]) * 2; q = np.zeros(4); q[i] = s / 4; q[j] = (m[j, i] + m[i, j]) / s; q[k] = (m[k, i] + m[i, k]) / s; q[3] = (m[k, j] - m[j, k]) / s; return q
NAMED = {
    'open': [[45, -5, 5, 8, 0], [5, 8, 12, 8, 0], [1, 6, 10, 7, 0], [-2, 8, 12, 8, 0], [-6, 10, 14, 10, 0]], 'relaxed': [[55, 0, 15, 20, 0], [3, 22, 28, 16, 0], [1, 28, 34, 20, 0], [-1, 32, 38, 22, 0], [-4, 36, 42, 24, 0]],
    'grenade': [[100, 0, 25, 30, 0], [5, 38, 48, 28, 0], [1, 40, 50, 30, 0], [-3, 42, 50, 30, 0], [-7, 44, 48, 28, 0]]}
if __name__ == '__main__' and 'bpy' not in sys.modules:
    folder, rig, *names = sys.argv[1:]
    if rig != 'join':
        hands = {(r, l): Hand(r, l) for r in {rig, 'fp'} for l in (True, False)}
        for name in names:
            name, _, only = name.partition(':')
            with open(f'{folder}/{rig}_{name}.json', 'w') as f: json.dump({k: [m.tolist(), a.tolist(), float(-d.min() * SIZE * 1000), float((abs(d) < .012).mean())] for k, (m, a, d) in {'fingers': tidy, 'thumb': thumbs}.get(only, solve)(name, rig, hands).items() if only in ('fingers', 'thumb') or k in (only or k)}, f)
    else:
        row = lambda v, n: ' '.join(f'{x:.{n}f}'.replace('-0.' + '0' * n, '0.' + '0' * n) for x in np.ravel(v))
        lines = ['# How hands hold the guns. Written by art/hands.py; the calibration mode adds "nudge" lines and changes "fingers".', '# socket <body> <gun> <hold>: middle of the palm in the gun\'s space, and its turn (x along the fingers, y out of the palm).', '# fingers <body> <gun> <hold>: spread, three bends and roll in degrees, for the thumb and four fingers.', '# Holds: R and L on the gun, M on the magazine, V and A on a vertical or angled foregrip.']
        lines += [f'pose {n} {row(a, 0)}' for n, a in NAMED.items()]
        old = [l.split() for l in open(GRIPS, encoding='utf8')] if os.path.exists(GRIPS) else []; held = {tuple(w[:4]): ' '.join(w) for w in old if w and w[0] in ('socket', 'fingers', 'nudge')}
        for path in sorted(glob.glob(f'{folder}/*.json')):
            who, name = os.path.basename(path)[:-5].split('_')
            for k, (m, a, deep, touch) in json.load(open(path)).items():
                m = np.array(m); held['socket', who, name, k] = f'socket {who} {name} {k} {row(m[:3, 3], 4)} {row(quat(m), 5)}'; held['fingers', who, name, k] = f'fingers {who} {name} {k} {row(a, 0)}'; held.pop(('nudge', who, name, k), None); print(f'{who} {name} {k}: deepest {deep:.1f} mm, {touch * 100:.0f}% touching')
        order = lambda k: (*k[1:3], 'RLMVA'.index(k[3]), ('socket', 'fingers', 'nudge').index(k[0])); lines += [held[k] for k in sorted(held, key=order)]
        # In one go: the game's build reads this file.
        with open(GRIPS + '.new', 'w', encoding='utf8', newline='\n') as f: f.write('\n'.join(lines) + '\n')
        os.replace(GRIPS + '.new', GRIPS)
