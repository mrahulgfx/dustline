"""The M4A1, the AKM and the MP5SD from the models in art/source/guns, and what comes off them: sights, suppressor, angled grip.
Run: blender --background --factory-startup --python native/art/arsenal_light.py -- m4a1 ak mp5 fit, then textures.py"""
import os, sys; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from arsenal_kit import *
asked = sys.argv[sys.argv.index('--') + 1:]
LINE = .262  # the height every fitted sight looks along

# The M4A1: its rail is .191 high, the bore .1195
def dark(c, r, m):
    c, r, m = edges_only(c, r, m)
    # Matte anodized/parkerized metal vs polymer roughness separation with subtle machined breakup
    g = np.random.default_rng(31); micro = g.normal(0, .022, r.shape).astype(np.float32)
    r_metal = np.clip(r * 1.04 + micro, .34, .68); r_poly = np.clip(r * 1.12 + micro, .56, .90)
    r_out = r_metal * m + r_poly * (1 - m)
    return calm(c, .32, .52), r_out, m
def matt(c, r, m):
    c, r, m = dark(c, r, m)
    return c * .74, np.clip(r * 1.15, .44, .88), m * .65
def m4a1():
    hands(); polish_arms(upscale=True); s = {o.name.split('_low')[0]: o for o in m4('')}; bpy.data.objects.remove(s.pop('Handle')); bpy.data.objects.remove(s.pop('Suppressor'))
    [bpy.data.objects.remove(s.pop(n)) for n in list(s) if n.startswith('EOTech') or n == 'Bolt.003']
    for n in list(s):
        if n.startswith(('Scope', 'Switch_scope', 'Glass_scope')): bpy.data.objects.remove(s.pop(n))
    k, r = Kit(), Kit(); irons(k, r, .191, .355, -.6, LINE); hider(k, -.655, .1195, length=.06); k.pin(-.7, -.6, .0125, 0, .1195, 0, 'Z', 'steel')
    cover(k, -.48, -.08, .191, tile='fde')
    kit, leaves = k.done('kit'), r.done('leaves'); sharp = {o: 1.35 for n, o in s.items() if n.startswith(('Frame', 'Upper', 'Charging', 'Switch'))}; sharp |= {o: .7 for n, o in s.items() if n.startswith(('Rail', 'barrel', 'Plank', 'Shutter'))}
    o, glass = holo(); [bpy.data.objects.remove(x) for x in glass]; sharp |= {x: .45 for x in o}; far = [x for n, x in s.items() if n.startswith(('Bolt', 'Pin', 'Gas', 'Glass'))]
    handle = [s.pop('Charging'), s.pop('Charging_middle')]; mag = [s.pop('Mag')]
    finish('m4a1', {'body': [*s.values(), kit], 'sight': [leaves], 'slide': handle, 'magazine': mag}, (0, .1195, -.716), tone=dark, blank=MARKS, weight=sharp, tris=14500, far=[*far, leaves], also=o, relief=1.18, blend='m4a1', small=1, lossless=True)
MARKS = {'texture_set_1': [[v / 2048 for v in b] for b in ((395, 1005, 476, 1111), (338, 969, 373, 1023), (1414, 996, 1511, 1114), (733, 1311, 765, 1365), (818, 598, 834, 650))]}
def black(c, r, m):
    """Wood, bakelite and sand-coloured plastic become black polymer; steel keeps its wear."""
    c, r, m = edges_only(c, r, m, .17); top = c.max(2); k = np.clip(((top - c.min(2)) / np.maximum(top, .02) - .3) / .15, 0, 1) * (top > .1); poly = (.105 + .16 * (top - top.mean()))[..., None] * np.array((1, 1, 1.03))
    c = calm(c, .3, .5) * (1 - k[..., None]) + poly * k[..., None]; return np.clip(c, 0, 1), np.clip(r, .36, 1) * (1 - k) + .68 * k, m * (1 - k)
def charcoal(c, r, m): c, r, m = dark(c, r, m); top = c.max(2); k = np.clip(((top - c.min(2)) / np.maximum(top, .02) - .12) / .1, 0, 1)[..., None]; return c * (1 - k) + (.13 + .3 * (top - .4).clip(-.2, .3))[..., None] * k, r, m
# The AKM: its side mount carries a rail .216 high, the bore is at .118
OPTIC = {'accessories': [(.52, .55, .63, .59), (.875, .548, .97, .575), (.87, .495, .985, .537)]}
def ak():
    hands(); polish_arms(); stock = shift(m4('Stock', 'Buffer_tube', 'Buttpad', 'Castle_nut', 'Bolt.001', 'Bolt.002'), Matrix.Translation((0, -.032, .045))); s = source('ak', .312, (0, .013, -.062)); s = {k: o for k, o in s.items() if '_low' not in k}
    gone = [f'accessories_{c}' for c in 'abcdefghijq'] + [f'buttstock_{c}' for c in 'cdefgh'] + [f'upperReceiver_{c}' for c in 'ijk']
    for n in gone: bpy.data.objects.remove(s.pop(n))
    k, r = Kit(), Kit(); line = LINE + .024; z0, z1 = -.4, -.052
    # The railed handguard: a frame of ribs around barrel and gas tube.
    k.pin(-.45, -.06, .0155, 0, .118, 0, 'Z', 'steel'); k.pin(-.4, -.1, .0185, 0, .172, 0, 'Z', 'black'); k.box(0, .052, (z0 + z1) / 2, .062, .012, z1 - z0, 'black', .003)
    for x in (-1, 1):
        k.plate([(z0, .046), (z1, .046), (z1, .068), (z0, .068)], .009, x * .036); k.plate([(z0, .112), (z1, .112), (z1, .136), (z0, .136)], .009, x * .04); k.plate([(z0, .182), (-.16, .182), (-.16, .203), (z0, .203)], .009, x * .03)
        for i in range(7): z = z0 + .008 + i * (z1 - z0 - .016) / 6; k.plate([(z - .008, .06), (z + .008, .06), (z + .008, .118), (z - .008, .118)], .008, x * .038)
        for i in range(5): z = z0 + .008 + i * .056; k.box(x * .036, .159, z, .009, .052, .014, 'black', .002, roll=x * 14)
        for z in (z0 + .02, z1 - .02): k.screw(x * .0445, .124, z, .0065, out=x)
        rail(k, z0 + .006, -.27, .124, x * .067, -x * 90); cover(k, -.255, -.1, .1, x * .047, -x * 90)
    k.box(0, .125, z0 + .004, .078, .02, .01); k.box(0, .09, z1 - .005, .074, .09, .012)
    rail(k, z0, -.15, .216); rail(k, z0 + .012, -.11, .026, roll=180)
    irons(k, r, .216, .315, -.375, line); hider(k, -.842, .118, .0195, .062)
    # What holds the new stock to the old receiver.
    k.box(0, .087, .468, .06, .084, .03, 'black', .005); k.pin(.45, .52, .034, 0, .087, 0, 'Z', 'knurl', 28); [k.screw(x * .031, y, .468, .006, out=x) for x in (-1, 1) for y in (.063, .11)]
    kit, leaves = k.done('kit'), r.done('leaves'); mag = [s.pop('lowerReceiver_h')]; bolt = [s.pop('buttstock_j')]; also = shift(shut(aimpoint()), Matrix.Translation((0, .024, .13)))
    sharp = {o: 1.35 for n, o in s.items() if n in ('buttstock_a', 'lowerReceiver_c', 'lowerReceiver_d', 'upperReceiver_p', 'upperReceiver_o', 'upperReceiver_r')} | {o: .8 for o in stock} | {o: .4 for o in also}; far = [o for n, o in s.items() if n in ('upperReceiver_d', 'upperReceiver_q', 'lowerReceiver_g', 'accessories_m', 'accessories_n', 'accessories_o', 'buttstock_b')]
    finish('ak', {'body': [*s.values(), *stock, kit], 'sight': [leaves], 'slide': bolt, 'magazine': mag}, (0, .118, -.906), tone={'texture_set_1': charcoal, 'accessories': black, 'buttstock': black, 'lowerReceiver': black, 'upperReceiver': black}, blank=MARKS | OPTIC, weight=sharp, tris=14500, far=[*far, leaves], also=also, relief=1.18, small=1, lossless=True)
# The MP5SD: a rail of ours on top, .222 high, the bore at .1275
def dull(c, r, m): c, r, m = edges_only(c, r, m, .2); return calm(c, .3, .45) * .82, np.clip(r * 1.1, .4, 1), m
def mp5():
    hands(); polish_arms(); s = source('mp5', 2.083, (0, .17, 0), 180); a, b = s['Object_2'], s['Object_3']
    cut_out = cut(a, lambda c, lo, hi: c.z > .3 and lo.y > .183 and hi.z < .38); bpy.data.objects.remove(cut_out); slide = cut(a, lambda c, lo, hi: lo.x < -.03 and hi.x < .025 and lo.z < -.2 and hi.z < -.05 and lo.y > .14)
    mag = cut(b, lambda c, lo, hi: c.z < .1 and (lo.y < -.24 or (abs(c.x) < .012 and hi.y < .11 and lo.y > .06 and hi.z < .085 and lo.z > .01))); stock = cut(b, lambda c, lo, hi: lo.z > .5); shift([stock], Matrix.Translation((0, 0, .19)))
    k, r = Kit(), Kit(); line = LINE + .031; rail(k, -.33, .31, .222); [k.box(0, .2, z, .036, .012, .05, 'black', .003) for z in (-.29, -.12, .06, .25)]
    for x in (-1, 1):
        k.plate([(.42, .112), (.7, .112), (.7, .134), (.42, .134)], .009, x * .036); [k.plate([(z - .022, .15), (z + .022, .15), (z + .016, .208), (z - .016, .208)], .007, x * .034) for z in (.04, .24)]; [k.screw(x * .0375, .172, z, .0065, out=x) for z in (.04, .24)]
    irons(k, r, .222, .28, -.302, line)
    # Rails round the ribbed handguard, held by two bands.
    for z in (-.375, -.12): k.turn([(-.011, .0535), (.011, .0535)], 0, .1235, z, 'black', 28)
    rail(k, -.386, -.1, .056, roll=180); [rail(k, -.388, -.29, .1235, x * .075, -x * 90) for x in (-1, 1)]; [cover(k, -.27, -.14, .1235, x * .056, -x * 90) for x in (-1, 1)]
    kit, leaves = k.done('kit'), r.done('leaves'); also = shift(shut(aimpoint()), Matrix.Translation((0, .031, .11)))
    finish('mp5', {'body': [a, b, stock, kit], 'sight': [leaves], 'slide': [slide], 'magazine': [mag]}, (0, .1275, -.702), tone={'blue': dull, 'material': dull, 'accessories': black}, blank=OPTIC, weight={a: 1.15, b: 1.15} | {o: .4 for o in also}, tris=14500, far=[leaves], also=also, relief=1.18, small=1, lossless=True)
def fit():
    fresh(); o, glass = aimpoint(); fitting('reddot', o, lens=glass, tone=black, blank=OPTIC, relief=1.2, small=1, lossless=True)
    fresh(); o, glass = holo(); fitting('optic', o, lens=glass, tone=matt, relief=1.25, small=1, lossless=True)
    fresh(); fitting('grip_a', shift(angled(), Matrix.Translation((0, -.041, .375))), 512, tone=dark, relief=1.2, small=1, lossless=True)
    fresh(); o = can(); lo, hi = corners(o[0]); fitting('suppressor', shift(o, Matrix.Diagonal((.92, .92, .72, 1)) @ Matrix.Translation((0, -(lo[1] + hi[1]) / 2, -hi[2] + .012))), 512, tone=dark, relief=1.2, small=1, lossless=True)
    for name, build in (('light', lamp), ('laser', pointer), ('grip_v', stubby)): fresh(); fitting(name, [build(Kit()).done(name)], 512, small=1, lossless=True)
for name in ('m4a1', 'ak', 'mp5', 'fit'):
    if name in asked: globals()[name]()
