"""Sounds of the guns and grenades added on 24 December 2026, from the CC0 recordings in source/shots. Writes only its own files.
Run: python native/art/sounds_guns.py"""
import ast, os
HERE = os.path.dirname(os.path.abspath(__file__)); path = os.path.join(HERE, 'sounds.py')
# The tools of sounds.py, but none of its lines that write the approved sounds.
tree = ast.parse(open(path, encoding='utf8').read())
tree.body = [n for n in tree.body if isinstance(n, (ast.Import, ast.ImportFrom, ast.FunctionDef)) or isinstance(n, ast.Assign) and n.targets[0].id in ('HERE', 'OUT', 'RATE', 'rng')]
__file__ = path; exec(compile(tree, path, 'exec'))
OURS = ('shotgun', 'lmg', 'shell_in', 'belt', 'flash', 'smoke'); write = save
def save(name, x, level=None): assert name.rstrip('012') in OURS, name; write(name, x, level)
for k in range(3):
    gun(f'shotgun{k}', f'12gauge_{k % 2}', f'3006_mid_{k % 2}', k, (104 - 5 * k, 32, .95, .2), 1500, .55, (.94, .9, .97)[k])
    gun(f'lmg{k}', f'ar15_{k % 2}', f'3006_mid_{k % 2}', k, (132 - 6 * k, 40, .7, .14), 1500, .4, (.9, .93, .87)[k])
save('shell_in', mix(slide(1500, 900, .3, .1), late(strike(1100, .5, .05, 140), .09), late(strike(2600, .25, .03), .13)), .5)
save('belt', mix(*[late(strike(2300 + 260 * (i % 3), .3, .03), .05 * i) for i in range(6)], late(mix(slide(1600, 900, .3, .15), late(strike(800, .7, .14, 120), .15)), .28)), .6)
# A flash grenade: one hard crack, then a thin whine that dies away. Quieter than the real thing on purpose.
n = int(1.6 * RATE); t = np.arange(n) / RATE; whine = (np.sin(t * math.tau * 3150) + .5 * np.sin(t * math.tau * 3168)) * np.exp(-t * 2.6) * np.minimum(1, t / .08)
finish('flash', add(span(shot('3006_0'), 0, .05, .5), wide(tone(140, 40, .8, .16)), wide(whine) * .07), 1.6, .9)
hissing = passes(rng.normal(0, 1, (int(4 * RATE), 2)), 900, 7000); s = np.arange(len(hissing)) / RATE
save('smoke', hissing * (np.minimum(1, s / .05) * np.exp(-s * .9))[:, None] / np.abs(hissing).max() + 0, .4)
