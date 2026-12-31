"""Builds the sounds of the world: footsteps by ground, bodies falling and the air of each place.
Only writes its own files, so the gun and grenade sounds of sounds.py stay as they are. Run: python native/art/sounds_world.py"""
import os, subprocess
import numpy as np
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'sounds'); RATE = 44100
rng = np.random.default_rng(23)
def count(s): return int(s * RATE)
def noise(s, low, high, steep=4):
    """Noise between two frequencies, about 1 loud. Repeats without a seam."""
    n = count(s); f = np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1e-3)
    x = np.fft.irfft(np.fft.rfft(rng.normal(0, 1, n)) / np.sqrt((1 + (f / high) ** (2 * steep)) * (1 + (low / f) ** (2 * steep))), n)
    return x / np.abs(x).max()
def dying(s, half, attack=.0008): t = np.arange(count(s)) / RATE; return .5 ** (t / half) * np.minimum(1, t / attack)
def hit(s, low, high, half): return noise(s, low, high) * dying(s, half)
def ring(s, freq, half, bend=1.): t = np.arange(count(s)) / RATE; return np.sin(2 * np.pi * np.cumsum(freq * bend ** (t / s)) / RATE + rng.uniform(0, 6)) * dying(s, half)
def put(s, *parts):
    y = np.zeros(count(s))
    for at, p in parts: i = count(at); p = p[:len(y) - i]; y[i:i + len(p)] += p
    return y
def grains(s, many, spread, low, high, size):
    """Many small bits moving against each other: gravel, snow, falling dirt."""
    parts = []
    for _ in range(many):
        long = rng.uniform(.3, 1) * size; top = rng.uniform(low, high); parts.append((min(s * .95, rng.gamma(2, spread / 2)), hit(max(long * 4, .004), top * .5, top * 1.5, long) * rng.uniform(.15, 1) ** 2))
    return put(s, *parts)
def save(name, x, peak, loop=False):
    if not loop: x[-count(.01):] *= np.linspace(1, 0, count(.01))
    x = np.tanh(x / np.abs(x).max() * 1.3); x = (x * peak / np.abs(x).max() * 32767).astype('<i2')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '6', os.path.join(OUT, name + '.ogg')], input=x.tobytes(), check=True)

# A step is a heel, then the sole rolling over whatever lies on the ground.
for k in range(4):
    by = rng.uniform(.9, 1.1); heel = hit(.12, 45, 260 * by, .016)
    save(f'step_sand{k}', put(.32, (0, heel), (.004, grains(.3, 60, .05, 1100, 4200, .0025) * .5), (.09, grains(.2, 45, .045, 1500, 5000, .002) * .38)), .5)
    save(f'step_snow{k}', put(.4, (0, heel * .7), (.01, grains(.38, 190, .1, 700, 2600, .003) * .5), (.02, noise(.3, 500, 2200) * np.hanning(count(.3)) * .28)), .5)
    save(f'step_grass{k}', put(.34, (0, heel * .9), (.005, noise(.24, 1400, 6500, 2) * np.hanning(count(.24)) ** 1.5 * .3), (.06, noise(.2, 2200, 8000, 2) * np.hanning(count(.2)) * .16)), .45)
for k in range(2):  # knees, then body and kit, then the rifle
    save(f'fall{k}', put(.9, (0, hit(.2, 45, 300, .022) * .7), (.03, noise(.3, 500, 2500, 2) * np.hanning(count(.3)) * .16), (.17 + .04 * k, hit(.35, 38, 210, .04) * 1.2), (.19 + .04 * k, grains(.4, 50, .09, 900, 3500, .003) * .3), *[(.24 + .05 * k, ring(.14, f * (1 + .06 * k), .014) * .13) for f in (840, 1910, 3150)]), .85)
# Air: loops of whole seconds, so that nothing jumps where they start again.
def waves(s, *cycles): t = np.arange(count(s)) / count(s) * 2 * np.pi; return sum(a * np.sin(n * t + p) for n, a, p in cycles)
s = 24
surge = np.clip(.42 + waves(s, (3, .38, 0), (5, .2, 1), (2, .12, 2)), .05, 1)
save('air_coast', noise(s, 60, 500, 1) * surge * .9 + noise(s, 900, 5000, 1) * np.roll(surge, count(.7)) ** 2.2 * .5 + noise(s, 40, 260, 1) * .25, .45, True)
gust = np.clip(.5 + waves(s, (2, .24, 0), (5, .16, 2), (7, .1, 1)), .1, 1); t = np.arange(count(s)) / RATE
def howl(f, width): x = noise(s, f - width, f + width, 6); return x * gust ** 2
save('air_snow', noise(s, 50, 480, 1) * gust + howl(430, 25) * .34 + np.roll(howl(640, 30), count(3)) * .2 + noise(s, 2500, 8000, 1) * gust ** 2 * .1, .45, True)
print(len(os.listdir(OUT)), 'sounds')
