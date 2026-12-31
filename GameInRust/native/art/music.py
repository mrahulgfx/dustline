"""Composes the game's own menu music: 32 bars at 90 beats a minute in D minor that repeat without a seam. Missions have none.
Only writes its own files. Run: python native/art/music.py"""
import os, subprocess
import numpy as np
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'sounds'); RATE = 44100
BEAT = RATE * 60 // 90; BARS = 32; N = BEAT * 4 * BARS
rng = np.random.default_rng(90)
# Root and notes of the chord of every four bars, as piano keys (60 is middle C).
CHORDS = [(38, (50, 57, 62, 65)), (34, (50, 58, 62, 65)), (31, (50, 55, 58, 62)), (33, (49, 52, 57, 64)), (38, (50, 57, 62, 65)), (29, (48, 53, 57, 65)), (31, (50, 55, 58, 67)), (33, (49, 57, 61, 64))]
def hz(key): return 440 * 2 ** ((key - 69) / 12)
def time(beats): return np.arange(int(beats * BEAT)) / RATE
def layer(): return np.zeros((2, N))
def put(to, beat, sound, loud=1., side=0.):
    """Adds a sound; what runs past the end carries on at the start, so the piece repeats without a seam. side: -1 left, 1 right."""
    at = (int(beat * BEAT) + np.arange(len(sound))) % N
    for c, s in enumerate((-side, side)): np.add.at(to[c], at, sound * loud * np.sqrt((1 + s) / 2))
def shape(x, low, high, steep=2):
    f = np.maximum(np.fft.rfftfreq(x.shape[-1], 1 / RATE), 1e-3)
    return np.fft.irfft(np.fft.rfft(x) / np.sqrt((1 + (f / high) ** (2 * steep)) * (1 + (low / f) ** (2 * steep))), x.shape[-1])
def saw(freq, t, top, drift=0.):
    """A bowed or blown tone out of its overtones, the higher the weaker."""
    turn = 2 * np.pi * freq * (t + drift * np.sin(2 * np.pi * 4.7 * t) / 4000) + rng.uniform(0, 6)
    return sum(np.sin(turn * k) / k / (1 + (freq * k / top) ** 2) for k in range(1, max(2, int(min(24, top * 4 / freq)))))
def swell(t, rise, fall): return np.clip(np.minimum(t / rise, (t[-1] - t) / fall), 0, 1) ** 1.5
def room(x, wet, long=2.6):
    """The hall the players sit in, wrapped round the end like everything else."""
    n = int(long * RATE); tail = shape(rng.normal(0, 1, (2, n)), 180, 4200, 1) * .5 ** (np.arange(n) / RATE / (long / 7)); tail /= np.sqrt((tail ** 2).sum(1, keepdims=True))
    return x + wet * np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(tail, N), N)
def drum(pitch, half, skin, long=1.6):
    t = time(long); body = np.sin(2 * np.pi * np.cumsum(pitch * (1 + 1.3 * .5 ** (t / .022))) / RATE) * .5 ** (t / half)
    return body + shape(rng.normal(0, 1, len(t)), 200, 2600) * .5 ** (t / .018) * skin

def calm():
    y = layer()
    for i, (root, notes) in enumerate(CHORDS):
        t = time(19); env = swell(t, 2.6, 3.4)
        for k, key in enumerate(notes):
            for d in (-.06, .05): put(y, i * 16 - 1, saw(hz(key + d), t, 520, 1) * env, .10, (k - 1.5) / 2.4 + d * 4)
        put(y, i * 16 - 1, (np.sin(2 * np.pi * hz(root) * t) + .35 * np.sin(4 * np.pi * hz(root) * t)) * env, .22)
        # A few distant struck notes, never on every bar.
        for beat, key in ((2, notes[3] + 12), (5.5, notes[2] + 12), (10, notes[1] + 12)) if i % 2 == 0 else ((3, notes[2] + 12), (11, notes[3] + 12)):
            s = time(5); put(y, i * 16 + beat, sum(np.sin(2 * np.pi * hz(key) * m * s) * a * .5 ** (s / h) for m, a, h in ((1, 1, .8), (2, .3, .4), (3.01, .12, .2), (5.4, .05, .06))) * np.minimum(1, s / .004), .10, .5 if beat > 5 else -.4)
    air = shape(rng.normal(0, 1, (2, N)), 300, 1500, 1); air *= .5 + .5 * np.sin(2 * np.pi * 4 * np.arange(N) / N) ** 2
    return room(y + air / np.abs(air).max() * .05, .9, 4.)
def tense():
    y = layer(); pluck = time(.9)
    for i, (root, notes) in enumerate(CHORDS):
        for n in range(32):
            # Low muted strings in eighths, leaning on the off beats.
            loud = (1, .45, .6, .8, .5, .7, .45, .75)[n % 8]; put(y, i * 16 + n / 2, saw(hz(root + 12 + (12 if n % 16 == 14 else 0)), pluck, 420) * np.minimum(1, pluck / .004) * .5 ** (pluck / .075), .30 * loud, -.15)
        for bar in range(4):
            put(y, i * 16 + bar * 4, drum(48, .16, .10), .5); put(y, i * 16 + bar * 4 + .5, drum(46, .12, .05), .28)
        t = time(17); high = saw(hz(notes[3] + 12), t, 1900, 2) * swell(t, 5, 2) * (.6 + .4 * np.sin(2 * np.pi * 12 * t)); put(y, i * 16, high, .045, .5)
    tick = time(.2); click = shape(rng.normal(0, 1, len(tick)), 3500, 9000) * .5 ** (tick / .008)
    for n in range(BARS * 8): put(y, n / 2, click, .05 if n % 2 else .09, .6)
    return room(y, .32, 1.6)
def theme():
    # Horn first, violins joining halfway.
    y = layer(); tune = [(0, 3, 62), (3, 1, 65), (4, 6, 69), (12, 3, 67), (15, 1, 65), (16, 7, 65), (24, 3, 62), (28, 4, 58), (32, 3, 58), (35, 1, 62), (36, 6, 67), (44, 3, 65), (47, 1, 62), (48, 8, 64), (58, 5, 61)]
    for half in (0, 64):
        for at, long, key in tune:
            if half and at >= 48: key = {64: 64, 61: 69}[key]
            elif half and 16 <= at < 32: key = {65: 69, 62: 65, 58: 60}[key]
            t = time(long + 1.2); env = swell(t, .22, .9); put(y, half + at, saw(hz(key - 12), t, 700, 2) * env, .24, -.3)
            if half: put(y, half + at, saw(hz(key), t, 1700, 3) * env, .10, .4); put(y, half + at, saw(hz(key + .07), t, 1700, 3) * env, .08, .15)
    for i in range(0, 8, 2): put(y, i * 16, drum(50, .3, .06, 3), .42)
    return room(y, .75, 3.4)

def level(x, loud): x = shape(x, 32, 15000); return x * 10 ** (loud / 20) / np.sqrt((x ** 2).mean())
# The pulse creeps in over the second quarter and leaves before the piece begins again.
beat = np.arange(N) / BEAT; pulse = np.clip((beat - 28) / 16, 0, 1) * np.clip((126 - beat) / 10, 0, 1)
x = level(calm(), -22) + level(theme(), -20.5) + level(tense(), -26) * pulse
x = np.tanh(x * 1.5) / 1.1; path = os.path.join(OUT, 'music_menu.ogg')
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '2', '-i', '-', '-c:a', 'libvorbis', '-q:a', '5', path], input=(x.T * 32767).astype('<i2').tobytes(), check=True)
print(f'{N / RATE:.1f} s, peak {np.abs(x).max():.2f}, average {20 * np.log10(np.sqrt((x ** 2).mean())):.1f} dB, step over the seam {np.abs(x[:, 0] - x[:, -1]).max():.4f}')
