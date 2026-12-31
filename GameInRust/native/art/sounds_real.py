"""Builds every sound that is not a gunshot, a blast, a voice or music from recordings (source/recorded, all CC0): reloads, steps, falls, hits, vehicles, weather.
It writes only its own files, so the approved gunshots stay as they are. Loudness comes from source/recorded/levels.txt: no sound is louder than the one it replaced.
In the reload sounds the moment of contact lies LEAD seconds after the start; `LEAD` in game.rs has to be the same. Run: python native/art/sounds_real.py [names]"""
import fnmatch, functools, os, subprocess, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); FROM = os.path.join(HERE, 'source', 'recorded'); OUT = os.path.join(HERE, '..', 'assets', 'sounds'); RATE = 44100; LEAD = .06
MW, BF, RE, SH = '100-cc0-metal-and-wood-sfx/', '75-cc0-breaking-falling-hit-sfx/bfh1_', 'gun-reload-sounds/', 'shotgun-reload-sound-effects/'
PING, SNOW, STEP, OWL = '31-pings-and-metal-filing-sounds/pings and scrapes - Marker #', '42-snow-and-gravel-footsteps/Corsica_S-Walking_on_snow_covered_gravel_', 'fantozzis-footsteps-grasssand-stone/Fantozzi-', 'sound-effects-pack/'
HAND, CLICKS = 'handgun-reload-sound-effect/reload.wav', 'equipment-clicks-iii/equipment_clicks3.wav'
KEEP = 'rifle* ak* marksman* pistol* eagle* smg* lmg* shotgun* boom* siren* say_* talk* music* flash* beep* spotted*'.split()

def count(s): return int(round(s * RATE))
def passes(x, low=None, high=None, steep=3):
    """Lets through what lies between two frequencies."""
    n = len(x) + 4096; f = np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1e-3); g = np.ones(len(f))
    if low: g = g / np.sqrt(1 + (low / f) ** (2 * steep))
    if high: g = g / np.sqrt(1 + (f / high) ** (2 * steep))
    return np.fft.irfft(np.fft.rfft(x, n) * g, n)[:len(x)]
def loud(x, s=.005): n = count(s); return np.sqrt(np.maximum(np.convolve(x ** 2, np.ones(n) / n, 'same'), 0))
def quiet(x, size=1024, hop=256):
    """Takes the steady noise of the recorder away: what the quietest moments hold, in each band."""
    w = np.hanning(size + 1)[:-1]; y = np.concatenate([np.zeros(size), x, np.zeros(size * 2)]); at = range(0, len(y) - size, hop)
    F = np.array([np.fft.rfft(y[i:i + size] * w) for i in at]); m = np.abs(F); live = m.sum(1) > 1e-4
    noise = np.sort(m[live], 0)[:max(1, live.sum() // 10)].mean(0) * 2.5; g = np.clip(1 - (noise / np.maximum(m, 1e-9)) ** 2, .06, 1)
    g = (g + np.roll(g, 1, 0) + np.roll(g, -1, 0) + np.roll(g, 1, 1) + np.roll(g, -1, 1)) / 5; out = np.zeros(len(y))
    for i, f in zip(at, F * g): out[i:i + size] += np.fft.irfft(f) * w
    return out[size:size + len(x)] / 1.5
@functools.cache
def heard(name):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', os.path.join(FROM, name), '-f', 'f32le', '-ac', '1', '-ar', str(RATE), '-'], capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).astype(float); x = passes(x - x.mean(), 30); return quiet(x) if 1 < len(x) / RATE < 30 else x
def paced(x, by):
    """Plays it faster or slower, so higher or lower; `by` may change on the way."""
    if np.ndim(by) == 0 and by == 1: return x
    if np.max(by) > 1: x = passes(x, high=20000 / np.max(by))
    at = np.arange(0, len(x) - 1, by) if np.ndim(by) == 0 else np.cumsum(np.interp(np.arange(len(x) * 3), np.linspace(0, len(x), len(by)), by))
    return np.interp(at[at < len(x) - 1], np.arange(len(x)), x)
def fades(x, start, end):
    x = x.copy(); a, b = min(len(x), count(start)), min(len(x), count(end))
    if a: x[:a] *= np.sin(np.linspace(0, np.pi / 2, a)) ** 2
    if b: x[-b:] *= np.cos(np.linspace(0, np.pi / 2, b)) ** 2
    return x
def hit(name, lo=0, hi=None, long=.3, db=0, at=0, by=1, low=None, high=None, before=.004):
    """The hardest contact between lo and hi, placed with its first instant at `at`."""
    x = heard(name); a = count(lo); y = x[a:count(hi) if hi else None]; e = loud(y, .001); top = int(e.argmax()); i = top
    while i and e[i] > e[top] * .2 and top - i < count(.02): i -= 1
    i += a; b = min(i, count(before)); y = fades(x[i - b:i + count(long * by)], min(before, .002), long * by * .5)
    y = paced(passes(y, low, high), by); return at - b / by / RATE, y / np.abs(y).max() * 10 ** (db / 20)
def part(name, lo=0, hi=None, db=0, at=0, by=1, low=None, high=None, start=.03, end=.08, trim=False):
    """A stretch of a recording as it is: cloth, scraping, air."""
    y = passes(heard(name)[count(lo):count(hi) if hi else None], low, high)
    if trim: e = loud(y); on = np.flatnonzero(e > e.max() * .1); y = y[max(0, on[0] - count(.004)):on[-1]]
    y = fades(paced(y, by), start, end); return at, y / np.abs(y).max() * 10 ** (db / 20)
def mix(*parts):
    first = min(0, min(a for a, _ in parts)); y = np.zeros(max(count(a - first) + len(p) for a, p in parts))
    for a, p in parts: i = count(a - first); y[i:i + len(p)] += p
    return y
def ear(x):
    """How the ear weighs it (A-weighting)."""
    f2 = np.fft.rfftfreq(len(x), 1 / RATE) ** 2; g = 1.2589 * 12194 ** 2 * f2 ** 2 / ((f2 + 20.6 ** 2) * np.sqrt((f2 + 107.7 ** 2) * (f2 + 737.9 ** 2)) * (f2 + 12194 ** 2)); return np.fft.irfft(np.fft.rfft(x) * g, len(x))
def levels(x):
    """Peak, loudest 50 ms, the same for the ear, and the whole."""
    top = lambda y: np.sqrt(max((b ** 2).mean() for b in np.split(y, np.arange(2205, len(y), 1102)) if len(b) > 200)); x = np.concatenate([x, np.zeros(max(0, 2205 - len(x)))])
    return np.array([np.abs(x).max(), top(x), top(ear(x)), np.sqrt((x ** 2).mean())])
WAS = {l.split()[0]: np.array(l.split()[1:], float) for l in open(os.path.join(FROM, 'levels.txt'))}
def save(name, x, like=None, loop=False):
    if len(sys.argv) > 1 and not any(fnmatch.fnmatch(name, a) for a in sys.argv[1:]): return
    assert not any(fnmatch.fnmatch(name, k) for k in KEEP), name
    x = x if loop else passes(x, 35)  # a filter here would pull the matched ends of a loop apart
    was, now = WAS[like or name], levels(x); k = 4 if loop else 3
    if not loop:  # peaks far above the rest are rounded off, so that the body of the sound is not lost under them
        room = now[0] / now[1] * was[1] / was[0]
        if room > 1: top = now[0] / min(room, 2.); x = np.tanh(x / top) * top; now = levels(x)
        x[-count(.004):] *= np.linspace(1, 0, count(.004))
    x = x * (was[:k] / now[:k]).min() * .97
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-map_metadata', '-1', '-c:a', 'libvorbis', '-q:a', '10' if loop and len(x) < 10 * RATE else '6', os.path.join(OUT, name + '.ogg')], input=(np.clip(x, -1, 1) * 32767).astype('<i2').tobytes(), check=True)
def takes(name, rows, like):
    """Numbered takes, as loud as one old sound or as that many old takes in turn."""
    for k, row in enumerate(rows): save(f'{name}{k}', mix(*row), like if isinstance(like, str) else f'{name}{k % like}')

# Reloads. Rifles are steel and heavy, pistols light, the shotgun takes one shell after the other, the machine gun a box and a belt.
R = RE + 'assaultriflereload1_0.wav'; G = RE + 'gunreload1.wav'
save('mag_release', mix(hit(HAND, .05, .2, .09)))
save('mag_out', mix(part(R, .12, .27, -4, 0, start=.02, end=.02), hit(R, .22, .34, .25, 0, LEAD), hit(G, .1, .3, .2, -5, LEAD)))
save('mag_in', mix(part(R, .14, .2, -16, 0), hit(R, 1.02, 1.12, .14, 0, LEAD), hit(MW + 'metal_hit_01.ogg', 0, None, .12, -7, LEAD, high=2500)))
save('bolt_pull', mix(part(R, .16, .22, -10, 0), hit(R, 1.17, 1.25, .08, 0, LEAD), hit(HAND, 1.06, 1.15, .09, -4, LEAD)), 'bolt')
save('bolt', mix(hit(R, 1.26, 1.34, .27, 0, LEAD), hit(G, 1.26, 1.36, .2, -5, LEAD)))
save('clip_out', mix(hit(HAND, .56, .63, .07, -4, LEAD), part(HAND, .6, .67, -6, LEAD + .01)), 'mag_out')
save('clip_in', mix(part(HAND, .56, .6, -12, .01), hit(HAND, .66, .72, .22, 0, LEAD)), 'mag_in')
save('slide_home', mix(hit(HAND, 1.17, 1.26, .3, 0, LEAD)), 'bolt')
takes('shell_in', [[part(SH + f, a - .13, a - .06, -8, 0, start=.01, end=.02), hit(SH + f, a - .05, a + .05, .1, 0, LEAD)] for f, a in (('4 Shell Reload.mp3', 1.64), ('4 Shell Reload.mp3', 2.68), ('4 Shell Reload.mp3', 3.75), ('5 Shell Reload.mp3', 2.43))], 'shell_in')
save('shell_bolt', mix(hit(SH + 'Shell in Chamber.mp3', 1.08, 1.3, .3, 0, LEAD), hit(R, 1.26, 1.34, .2, -8, LEAD)), 'bolt')
save('belt', mix(hit(MW + 'metal_close_01.ogg', 0, None, .25, 0, LEAD), hit(R, 1.02, 1.12, .14, -4, LEAD), *[part(MW + f'keys_0{k}.ogg', 0, None, -5, at, .8) for k, at in ((5, .2), (6, .55), (4, .95))]))
save('cover', mix(hit(MW + 'metal_sheet_05.ogg', 0, None, .22, 0, LEAD), hit(G, 1.26, 1.36, .2, -3, LEAD)), 'bolt')
save('empty', mix(hit(CLICKS, 6, 7, .07), hit(HAND, .05, .2, .05, -5)))
save('draw', mix(part(OWL + 'blanket-movement-6.wav', .3, .75, 0, 0, 1.6, 150), hit(CLICKS, 2, 3, .08, -4, .12), hit(MW + 'keys_01.ogg', 0, None, .1, -8, .2)))

# Steps: heel and sole on the ground of the place, with the weight of a boot under them.
def boot(k, db): return hit(OWL + f'step{k % 4 + 1}.wav', 0, None, .16, db, high=350)
feet = ('L1', 'R1', 'L2', 'R2', 'L3', 'R3')
takes('step', [[part(STEP + f'Stone{f}.flac', trim=True, start=.002), boot(k, -7)] for k, f in enumerate(feet)], 4)
takes('step_sand', [[part(STEP + f'Sand{f}.flac', trim=True, start=.004), boot(k, -9)] for k, f in enumerate(feet)], 4)
takes('step_snow', [[part(SNOW + f'{f}.flac', trim=True, low=70, start=.006), boot(k, -14)] for k, f in enumerate(('and_ice_03', 'and_ice_04', 'and_ice_05', 'and_ice_07', 'and_ice_09', 'and_ice_21'))], 4)
takes('step_grass', [[part(OWL + f, lo, hi, low=130, trim=True, start=.01), boot(k, -13)] for k, (f, lo, hi) in enumerate((('gassy-footstep1.wav', 0, None), ('grassy-footstep2.wav', 0, .19), ('grassy-footstep3.wav', 0, None), ('grassy-footstep4.wav', 0, None), ('grass_footsteps.wav', 1., 1.55), ('grass_footsteps.wav', 2.1, 2.65)))], 4)
takes('rung', [[hit(MW + f, 0, None, .22), boot(k, -6)] for k, f in enumerate(('wood_hit_04.ogg', 'wood_hit_08.ogg', 'wood_hammer_01.ogg', 'wood_misc_04.ogg'))], 'step1')
cloth = OWL + 'blanket-movement-6.wav'
save('land', mix(hit(BF + 'hit_02.ogg', 0, None, .2, 0, high=600), part(STEP + 'StoneL1.flac', trim=True, start=.002, db=-3), part(cloth, .35, .75, -9, .02, 1.5, 200)))
takes('fall', [[hit(OWL + 'fruit1.wav', 0, None, .2, -7), part(cloth, .25, .8, -9, 0, low=200), hit(BF + a, 0, None, .4, 0, .18), hit(OWL + 'hit.wav', 0, None, .25, -3, .19), part(STEP + f'Sand{f}.flac', db=-9, at=.2), hit(MW + b, 0, None, .3, -13, .27)] for a, f, b in (('hit_07.ogg', 'L1', 'keys_03.ogg'), ('hit_02.ogg', 'R1', 'keys_02.ogg'), ('hit_06.ogg', 'L2', 'metal_hit_03.ogg'))], 2)
save('slide', mix(part(OWL + 'blanket-movement-4.wav', .3, 1.1, -3, 0, 1.2, 150), *[part(STEP + f'Sand{f}.flac', db=-2 - 1.5 * k, at=.09 * k, by=.9) for k, f in enumerate(feet)]))
save('vault', mix(hit(OWL + 'slap2.wav', 0, None, .12, -4, 0, high=2500), hit(BF + 'wood_hit_01.ogg', 0, None, .15, -3), part(cloth, .3, .8, -5, .05, 1.4, 150), hit(BF + 'hit_02.ogg', 0, None, .16, 0, .34, high=500), part(STEP + 'StoneR1.flac', db=-3, at=.34, trim=True)))
save('knife', mix(part(cloth, .3, .7, 0, 0, 2.2, 250, start=.05), part(PING + '26.wav', .05, .25, -14, .02, 1.3), hit(OWL + 'fruit2.wav', 0, None, .1, -4, .09)))
save('thud', mix(hit(OWL + 'hit.wav', 0, None, .22), hit(BF + 'wood_hit_02.ogg', 0, None, .2, -2), hit(OWL + 'fruit1.wav', 0, None, .16, -6)))

# Grenades and brass.
save('pin', mix(hit(CLICKS, 12.5, 14, .08, -3), part(MW + 'keys_01.ogg', .08, .27, -4, .07), hit(MW + 'metal_spring_01.ogg', 0, None, .3, 0, .27)))
takes('bounce', [[hit(MW + a, 0, None, .16, 0, by=.8, high=5000), hit(BF + b, 0, None, .2, -3)] for a, b in (('hammer_04.ogg', 'rock_falling_08.ogg'), ('metal_hit_01.ogg', 'rock_hit_01.ogg'), ('hammer_02.ogg', 'rock_falling_02.ogg'))], 'bounce')
takes('pebble', [[hit(BF + f'rock_falling_0{a}.ogg', 0, None, .3), hit(BF + 'rock_hit_01.ogg', 0, None, .08, -4)] for a in (2, 8)], 'bounce')
takes('shell', [[hit(PING + f'{a}.wav', 0, None, long, db, at * (1 + k / 12), b, 1500) for long, db, at in ((.14, 0, 0), (.1, -9, .085), (.07, -15, .14))] for k, (a, b) in enumerate(((11, 1.5), (7, 1.7), (12, 1.6), (5, 1.8)))], 'shell')
save('smoke', mix(hit(MW + 'metal_spring_02.ogg', 0, None, .1, -2), hit(OWL + 'spray-bottle.wav', 5.6, 6.3, .2, -2, .03), (.03, fades(passes(heard(OWL + 'kettle-boil.wav')[count(30):count(34)], 1500) * np.exp(-np.arange(count(4)) / RATE * .9), .05, .5) * 3)))

# Bullets: the blow first, then what the thing struck gives back. Bodies are cloth and flesh, and nothing in them rings.
takes('hit_body', [[hit(OWL + f'fruit{a}.wav', 0, None, .2, 0, by=b), hit(BF + c, 0, None, .16, -3, high=700), hit(OWL + 'slap2.wav', 0, None, .05, -9, high=4000), part(cloth, .42, .56, -14, .015, 1.3, 300)] for a, b, c in ((1, 1.2, 'wood_hit_01.ogg'), (2, 1., 'hit_02.ogg'), (3, 1.1, 'wood_hit_01.ogg'), (1, .9, 'wood_hit_02.ogg'))], 3)
takes('hit_head', [[hit(MW + a, 0, None, .07, 0, by=b, high=4500), hit(OWL + f'fruit{c}.wav', 0, None, .18, -2), hit(BF + 'wood_hit_01.ogg', 0, None, .12, -4)] for a, b, c in (('wood_hit_04.ogg', 1., 3), ('wood_slam_03.ogg', 1.1, 2), ('wood_hammer_02.ogg', 1.2, 1))], 2)
crack = lambda db: hit(BF + 'hit_05.ogg', 0, None, .04, db, low=1200)
takes('hit_metal', [[crack(-3), hit(a, 0, None, .3, 0), hit(b, 0, None, .4, -8, by=c)] for a, b, c in ((BF + 'metal_hit_04.ogg', PING + '3.wav', 1.1), (BF + 'metal_hit_03.ogg', PING + '10.wav', .9), (MW + 'metal_sheet_05.ogg', PING + '13.wav', 1.), (BF + 'metal_hit_02.ogg', PING + '12.wav', .85), (BF + 'metal_hit_05.ogg', PING + '3.wav', .8))], 3)
takes('hit_stone', [[crack(-2), hit(BF + a, 0, None, .3), hit(BF + b, 0, None, .12, -3, high=1200), part(BF + c, 0, None, -13, .05)] for a, b, c in (('rock_breaking_01.ogg', 'hit_08.ogg', 'rock_falling_03.ogg'), ('rock_breaking_03.ogg', 'hit_06.ogg', 'rock_falling_09.ogg'), ('rock_falling_06.ogg', 'hit_08.ogg', 'rock_breaking_02.ogg'), ('rock_falling_05.ogg', 'hit_06.ogg', 'rock_falling_03.ogg'))], 3)
takes('hit_earth', [[hit(BF + a, 0, None, .2, 0, high=900), part(STEP + f'Sand{f}.flac', trim=True, start=.001, db=-3), crack(-14), part(BF + 'rock_falling_03.ogg', db=-19, at=.06, by=.8, high=4000)] for a, f in (('wood_hit_01.ogg', 'R2'), ('hit_02.ogg', 'L3'), ('hit_07.ogg', 'R3'), ('wood_hit_02.ogg', 'L2'))], 3)
takes('hit_glass', [[crack(-3), hit('glass-break/glass_breaking.wav', 0, .3, .9)], [crack(-3), hit(BF + 'glass_breaking_01.ogg', 0, None, .7), part(BF + 'glass_falling_02.ogg', db=-9, at=.12)], [crack(-3), hit(BF + 'glass_breaking_06.ogg', 0, None, .8), part(BF + 'glass_falling_03.ogg', db=-9, at=.15)]], 1)
# A bullet that glances off: steel struck and scraped, its pitch falling as it flies away.
takes('ricochet', [[crack(-2), hit(PING + f'{a}.wav', 0, None, .1, -4), (.004, fades(paced(heard(PING + f'{b}.wav')[count(.05):count(.6)], np.linspace(c, c * .55, 8)), .02, .4) * d)] for a, b, c, d in ((9, 25, 1.25, 1.6), (12, 26, 1.1, 1.3), (6, 25, .95, 1.6))], 2)
# One that passes: the small crack of a shot heard from the side, and air torn past the ear.
save('whiz', mix(hit('../shots/3006_mid_0.flac', 0, None, .012, 0, low=1800), (.002, fades(paced(heard(OWL + 'spray-bottle.wav')[count(4.2):count(4.55)], np.linspace(1.3, .5, 8)), .015, .2) * 2)))

# Jeep, helicopters, radio and what breaks.
save('door', mix(hit(MW + 'door_open_01.ogg', 0, None, .3, -4), hit(MW + 'metal_slam_01.ogg', 0, None, .4, 0, .16)), 'bolt')
save('skid', mix(*[part(STEP + f'Sand{f}.flac', .03, None, -k, .07 * k, .75, start=.05, end=.15) for k, f in enumerate(feet)], part('car-1-1/car1.wav', 8., 8.7, -8, 0, low=1500)))
save('crash', mix(hit(MW + 'metal_slam_01.ogg', 0, None, .4), hit(BF + 'metal_falling_01.ogg', 0, None, .6, -3, .02), hit(MW + 'metal_sheet_03.ogg', 0, None, .4, -4), part('glass-break/glass_breaking.wav', db=-9, at=.04)))
save('camera_off', mix(hit(OWL + 'plugpull.wav', 0, None, .14), hit(BF + 'glass_hit_01.ogg', 0, None, .2, -5, .01), hit(OWL + 'plugpull.wav', 0, None, .08, -6, .13, 1.4)))
save('radio', mix(hit(CLICKS, 6, 7, .05, -2), part('radio-noise-1/radio_noise_loop.wav', 10, 10.36, -3, .02, start=.004, end=.02), hit(CLICKS, 2, 3, .06, -4, .37)))
def round_and_round(x, n, over):
    """Repeats without a seam: the end runs over into what came before the start."""
    k = count(over); y = x[k:k + n].copy(); t = np.linspace(0, np.pi / 2, k); a, b = x[k + n - k:k + n], x[:k]
    alike = np.clip((a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum()), 0, 1); u, v = np.cos(t), np.sin(t)
    y[-k:] = (a * u + b * v) / np.sqrt(u * u + v * v + 2 * alike * u * v); return y
def even(x, s): e = loud(x, s); return x / (e + e.max() * .02)
def alike(x, near, wide, over):
    """The length near this one after which the recording is most like itself."""
    k, best = count(over), (-1, 0)
    for n in range(count(near - wide), count(near + wide), 2):
        a, b = x[n:n + k], x[:k]; r = (a * b).sum() / np.sqrt((a * a).sum() * (b * b).sum()); best = max(best, (r, n))
    return best[1]
def motor():
    # A car driving up: its speed is taken out again, so that every firing is as long as the next, 36 in a second.
    x = heard('car-1-1/car1.wav')[count(3.8):count(6.3)]; y = passes(x, 30, 400); w = count(.16); marks, last = [], 41.
    for i in range(0, len(y) - w, count(.05)):
        b = y[i:i + w] * np.hanning(w); r = np.fft.irfft(np.abs(np.fft.rfft(b, 2 * w)) ** 2); lags = np.arange(int(RATE / (last + 4)), int(RATE / (last - 3))); last = RATE / lags[(r[lags] / r[0]).argmax()]; marks.append(last)
    marks = np.convolve(np.pad(marks, 4, 'edge'), np.ones(9) / 9, 'valid'); x = even(paced(x, 36 / marks), .2); x = x + passes(x, 450) * 2.5; long = alike(x, 1.9, .03, .2); return round_and_round(x, long, .2)
save('engine', motor(), loop=True)
x = heard('helicopter-sfx/heli_0.ogg')[count(11):count(17.5)]; x = even(x, 1.3); x = x + passes(x, 40, 260) * 1.5
save('rotor', round_and_round(x, alike(x, 5.2716, .01, .5), .5), loop=True)
gale = lambda a, s: passes(heard('storm-arwen-2022/storm.flac')[count(a):count(a + s + 3)], 45)
save('wind', round_and_round(gale(8, 32), count(32), 3), loop=True)
save('air_snow', round_and_round(gale(48, 40) + passes(gale(48, 40), 350) * .8, count(40), 3), loop=True)
sea = passes(heard('sea-and-river-wave-sounds/vistula.mp3')[count(150):count(193)], 60, 6000, 1); far = gale(100, 40)
save('air_coast', round_and_round(sea / sea.std() + far / far.std() * .5, count(40), 3), loop=True)
