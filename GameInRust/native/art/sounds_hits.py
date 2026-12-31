"""Builds what a bullet sounds like when it strikes: a body, a helmet, steel, concrete, dirt, glass, and the odd one flying on.
Only writes its own files. Run: python native/art/sounds_hits.py"""
import os, subprocess
import numpy as np
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'sounds'); RATE = 44100
rng = np.random.default_rng(556)
def count(s): return int(s * RATE)
def time(s): return np.arange(count(s)) / RATE
def noise(s, low, high, half, steep=2, attack=.0004):
    n = count(s) * 2; f = np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1e-3); t = time(s)
    x = np.fft.irfft(np.fft.rfft(rng.normal(0, 1, n)) / np.sqrt((1 + (f / high) ** (2 * steep)) * (1 + (low / f) ** (2 * steep))), n)[:count(s)]
    return x / np.sqrt((x ** 2).mean()) / 3 * .5 ** (t / half) * np.minimum(1, t / attack)
def thump(s, start, end, half): t = time(s); return np.sin(2 * np.pi * np.cumsum(end + (start - end) * .5 ** (t / .008)) / RATE) * .5 ** (t / half) * np.minimum(1, t / .0008)
def ring(s, many, low, high, half):
    """A struck thing rings at many unrelated pitches at once, the high ones dying first. A few pitches alone would sound like a bell."""
    t = time(s); y = np.zeros(len(t))
    for f in low * (high / low) ** rng.random(many): y += np.sin(2 * np.pi * f * t + rng.uniform(0, 6)) * .5 ** (t / (half * rng.uniform(.4, 1.3) * (low / f) ** .55)) * rng.uniform(.2, 1)
    return y / np.sqrt(many)
def put(s, *parts):
    y = np.zeros(count(s))
    for at, p in parts: i = count(at); p = p[:len(y) - i] * np.minimum(1, np.arange(len(p), 0, -1) / count(.006))[:len(y) - i]; y[i:i + len(p)] += p
    return y
def bits(s, many, after, spread, low, high, half):
    """Chips and dirt coming down again."""
    return put(s, *[(min(s * .9, after + rng.gamma(1.6, spread)), (ring(.03, 4, low, high, half * rng.uniform(.4, 1.4)) + noise(.03, low, high, half * .6)) * rng.uniform(.1, 1) ** 2) for _ in range(many)])
def outside(x, wet):
    """The short answer of the ground and walls around."""
    n = count(.35); tail = noise(.35, 250, 3500, .05, 1) ; tail[:count(.012)] = 0; tail /= np.sqrt((tail ** 2).sum()); y = np.convolve(x, tail)[:len(x)]
    return x + y * wet
def save(name, x, peak):
    x = np.tanh(x / np.abs(x).max() * 1.6); x[-count(.02):] *= np.linspace(1, 0, count(.02)); x = (x * peak / np.abs(x).max() * 32767).astype('<i2')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '6', os.path.join(OUT, name + '.ogg')], input=x.tobytes(), check=True)
def body(by, heavy=1.):
    # A dull blow, the slap of cloth and the wet part, nothing that rings.
    return put(.42, (0, thump(.2, 210 * by, 72 * by, .030 * heavy) * 1.1), (0, noise(.12, 180, 900 * by, .014 * heavy) * 1.2), (.001, noise(.06, 1100, 3800, .005) * .55), (.012, noise(.16, 350, 1700, .020) * .35), (.028, bits(.2, 9, 0, .02, 500, 2200, .003) * .25))
for k in range(3):
    by = (1, .9, 1.12)[k]
    save(f'hit_body{k}', body(by, (1, 1.25, .9)[k]), .85)
    save(f'hit_metal{k}', outside(put(.6, (0, noise(.03, 1800, 13000, .0025) * 1.5), (0, thump(.12, 420 * by, 170 * by, .016) * .9), (0, noise(.1, 300, 1500, .010) * .8), (.0005, ring(.5, 46, 480 * by, 8500, .050) * .75), (.045, ring(.2, 14, 1500, 7000, .012) * .12)), .5), .85)
    save(f'hit_stone{k}', outside(put(.85, (0, noise(.04, 1300, 12000, .0035) * 1.5), (0, noise(.12, 160, 1000 * by, .013) * 1.3), (0, thump(.1, 260, 110, .014) * .7), (.004, noise(.4, 1800, 7000, .038) * .22), (0, bits(.8, 38, .02, .075, 1700, 6500, .0035) * .5)), .6), .85)
    save(f'hit_earth{k}', put(.8, (0, thump(.2, 170 * by, 58 * by, .034)), (0, noise(.16, 120, 750 * by, .020) * 1.3), (.001, noise(.09, 800, 4200, .010) * .5), (.01, noise(.4, 500, 2600, .055) * .16), (0, bits(.75, 46, .06, .09, 500, 2600, .004) * .4)), .85)
for k in range(2):
    save(f'hit_head{k}', put(.4, (0, noise(.03, 1500, 9000, .003) * 1.2), (0, ring(.1, 18, 700, 4200, .011) * .9), (.001, body((1.15, 1.)[k]) * .9)), .9)
    # Tumbling away: air torn by an uneven spinning thing, falling in pitch as it leaves.
    t = time(.75); wobble = .55 + .45 * np.sin(2 * np.pi * np.cumsum((115, 88)[k] * .55 ** (t / .75)) / RATE); pitch = 2 * np.pi * np.cumsum((2350, 1800)[k] * (.52, .6)[k] ** (t / .75) * (1 + .012 * np.sin(2 * np.pi * 31 * t))) / RATE
    save(f'ricochet{k}', put(.75, (0, noise(.03, 1800, 12000, .003)), (.004, (np.sin(pitch) * .22 + np.sin(pitch * 2.03) * .06 + noise(.75, 1200, 5200, .5, 1) * .35) * wobble * .5 ** (t / .13) * np.minimum(1, t / .02))), .5)
save('hit_glass0', put(.95, (0, noise(.05, 2500, 14000, .004) * 1.3), (0, noise(.1, 400, 1800, .008) * .5), (0, ring(.3, 30, 2300, 11000, .035) * .5), (0, bits(.9, 46, .03, .11, 3200, 10500, .014) * .7)), .75)
