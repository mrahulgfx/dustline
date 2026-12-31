"""Builds the game's sound effects: real recorded gunshots (source/shots, CC0) mixed in layers, and synthesised steps, metal and impacts. Run: python native/art/sounds.py"""
import math, os, subprocess, tempfile, wave
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'sounds'); RATE = 44100
rng = np.random.default_rng(7)
def band(kind, start, end, q, seconds):
    """White noise through a filter whose frequency glides from start to end."""
    n = int(seconds * RATE); x = rng.uniform(-1, 1, n); y = np.zeros(n); x1 = x2 = y1 = y2 = 0.
    f = start * (end / start) ** (np.arange(n) / n)
    for i in range(n):
        w = 2 * np.pi * min(f[i], RATE * .45) / RATE; c, a = np.cos(w), np.sin(w) / (2 * q)
        b = ((1 - c) / 2, 1 - c, (1 - c) / 2) if kind == 'low' else ((1 + c) / 2, -1 - c, (1 + c) / 2) if kind == 'high' else (a, 0, -a)
        y[i] = (b[0] * x[i] + b[1] * x1 + b[2] * x2 + 2 * c * y1 - (1 - a) * y2) / (1 + a)
        x2, x1, y2, y1 = x1, x[i], y1, y[i]
    return y
def fall(n, peak): return peak * (.0001 / peak) ** (np.arange(n) / n) * np.minimum(1, np.arange(n) / (.0015 * RATE))
def burst(start, end, peak, seconds, kind='low', q=.7): y = band(kind, start, end, q, seconds); return y * fall(len(y), peak)
def tone(start, end, peak, seconds):
    n = int(seconds * RATE); f = start * (end / start) ** (np.arange(n) / n); return np.sin(2 * np.pi * np.cumsum(f) / RATE) * fall(n, peak)
def slide(start, end, peak, seconds): y = band('band', start, end, 2.5, seconds); n = len(y); return y * peak * np.sin(np.pi * np.arange(n) / n) ** .5 * np.interp(np.arange(n), np.linspace(0, n, 24), rng.uniform(.45, 1, 24))
def strike(freq, peak, ring=.07, knock=0):
    parts = [burst(freq * 1.6, freq * 1.6, peak * .8, .012, 'high')] + [tone(freq * r, freq * r, peak * l * .3, ring * d) for r, l, d in ((1, 1, 1), (2.32, .55, .6), (4.25, .32, .35), (6.63, .18, .2))]
    return mix(*parts, *([tone(knock, knock * .55, peak * .9, .06)] if knock else []))
def mix(*parts):
    out = np.zeros(max(len(p) for p in parts))
    for p in parts: out[:len(p)] += p
    return out
def late(p, seconds): return np.concatenate([np.zeros(int(seconds * RATE)), p])
def echo(x, wet, seconds=1.6):
    n = int(seconds * RATE); tail = rng.normal(0, 1, n) * np.exp(-np.arange(n) / RATE * 4.2); tail[:int(.03 * RATE)] = 0
    tail = np.convolve(tail, np.ones(9) / 9, 'same'); size = len(x) + n
    y = np.fft.irfft(np.fft.rfft(x, size) * np.fft.rfft(tail, size), size); y *= wet * np.abs(x).max() / np.abs(y).max()
    return mix(x, y)
def save(name, x, level=None):
    if level: x = x * level / np.abs(x).max()
    path = os.path.join(tempfile.gettempdir(), name + '.wav')
    with wave.open(path, 'wb') as w: w.setnchannels(x.ndim); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', path, '-c:a', 'libvorbis', '-q:a', '5', os.path.join(OUT, name + '.ogg')], check=True)
for i in range(4): save(f'step{i}', burst(700 + 130 * i, 220, .7, .09), .5)
save('land', burst(420, 120, .9, .14), .7)
save('shell', mix(burst(6000, 6000, .4, .006, 'high'), *[tone(2900 * r, 2900 * r, .3 * l, d) for r, l, d in ((1, 1, .16), (2.76, .7, .1), (5.4, .45, .06))]), .3)
save('whiz', echo(burst(3800, 700, .8, .2, 'band', 3), .2), .6); save('thud', mix(tone(95, 45, .55, .2), burst(500, 150, .3, .12)), .9)
save('mag_release', strike(2800, .5, .03), .35); save('mag_out', slide(1300, 700, .5, .2), .4)
save('mag_in', mix(slide(900, 1800, .3, .18), late(mix(strike(950, .5, .09, 110), late(strike(3000, .2, .03), .025)), .2)), .6)
save('bolt', mix(slide(2000, 1100, .3, .17), late(strike(1250, .6, .12, 130), .17)), .65)
save('empty', burst(2600, 2600, .5, .025, 'band', 8), .3); save('draw', strike(1300, .4, .09), .3)
n = 9 * RATE; air = np.fft.irfft(np.fft.rfft(rng.normal(0, 1, n)) * (1 / (1 + (np.fft.rfftfreq(n, 1 / RATE) / 260) ** 2)), n); t = np.arange(n) / n * 2 * np.pi
save('wind', air * (.6 + .25 * np.sin(t) + .15 * np.sin(3 * t + 1)), .35)  # whole cycles only, so it loops without a seam
save('knife', mix(slide(5200, 2600, .3, .09), late(burst(700, 160, .8, .11), .07)), .5); save('slide', mix(burst(1500, 380, .5, .6), slide(900, 500, .4, .55)), .5)
save('vault', mix(burst(380, 140, .8, .1), late(slide(1400, 900, .2, .2), .06), late(burst(420, 130, .7, .1), .34)), .5); save('pin', mix(strike(4200, .4, .05), late(slide(3800, 5200, .25, .07), .05), late(strike(3100, .3, .06), .14), late(strike(5200, .35, .22), .3)), .5)
save('bounce', mix(strike(1150, .5, .06, 170), burst(900, 250, .6, .07), late(burst(3000, 1500, .12, .1), .02)), .5)
save('beep', np.sin(np.arange(int(.09 * RATE)) / RATE * math.tau * 2200) * np.hanning(int(.09 * RATE)) ** .3, .35)
n = int(.5 * RATE); t = np.arange(n) / RATE; gate = ((t % .125) < .075) * 1.; save('spotted', np.sign(np.sin(t * math.tau * 980)) * .4 * gate * np.exp(-t * 2) + np.sin(t * math.tau * 1960) * .3 * gate, .4)
save('camera_off', mix(*[late(burst(5200, 1500, .7, .05, 'band', 3), k) for k in (0, .06, .15, .21)], tone(3000, 90, .4, .3)), .5)
save('radio', mix(burst(1900, 1900, .3, .07, 'band', 3), late(sum(np.sin(np.arange(int(.32 * RATE)) / RATE * math.tau * f * (1 + .06 * np.sin(np.arange(int(.32 * RATE)) / RATE * 38))) * .2 for f in (420, 860, 1290)) * (.4 + .6 * (np.sin(np.arange(int(.32 * RATE)) / RATE * 70) > -.2)), .06), late(burst(1900, 1900, .25, .06, 'band', 3), .4)), .4)
save('skid', slide(1500, 900, .6, .5), .4); save('crash', mix(burst(1800, 90, 1, .35), tone(80, 34, .8, .3), strike(620, .8, .3), late(strike(1500, .4, .2), .05), late(slide(2400, 1200, .3, .3), .08)), .9)
# Loops hold a whole number of cycles, so they repeat without a seam. The game changes their speed with the engine's.
def loop(seconds, *layers): n = int(seconds * RATE); t = np.arange(n) / n * math.tau; return sum(f(t) for f in layers)
def hiss(n, low, high): f = np.fft.rfftfreq(n, 1 / RATE); return np.fft.irfft(np.fft.rfft(rng.normal(0, 1, n)) * np.exp(-(f / high) ** 2) * (1 - np.exp(-(f / low) ** 2)), n)
n = 2 * RATE; rough = hiss(n, 60, 900); rough /= np.abs(rough).max(); knock = hiss(n, 700, 3200); knock /= np.abs(knock).max()
fire = lambda t: np.maximum(0, np.sin(t * 58)) ** 3  # 29 firings a second at idle speed
save('engine', loop(2, lambda t: .5 * np.sin(t * 58 + .3 * np.sin(t * 14)) + .32 * np.sin(t * 116) + .2 * np.sin(t * 29) + .12 * np.sin(t * 174 + 1), lambda t: rough * (.25 + .8 * fire(t)), lambda t: knock * fire(t + .02) * .35), .6)
n = 3 * RATE; wash = hiss(n, 40, 420); wash /= np.abs(wash).max(); air = hiss(n, 500, 4000); air /= np.abs(air).max(); slap = lambda t: np.maximum(0, np.cos(t * 50)) ** 14  # 16.7 blade slaps a second
save('rotor', loop(3, lambda t: slap(t) * (np.sin(t * 50 * 4.6) * .4 + 1.6 * wash), lambda t: .3 * wash + air * (.05 + .16 * slap(t + .01)), lambda t: .035 * np.sin(t * 3 * 1240) + .02 * np.sin(t * 3 * 2210), lambda t: .22 * np.sin(t * 50) + .14 * np.sin(t * 100)), .8)
# One wail of the recorded civil-defence siren, 575,984 samples at 48 kHz, which repeats without a seam.
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-ss', '20', '-i', os.path.join(HERE, 'source', 'siren.bin'), '-t', str(575984 / 48000), '-ac', '1', '-c:a', 'libvorbis', '-q:a', '4', os.path.join(OUT, 'siren.ogg')], check=True)

# Gunshots. Each is a close recording for the crack and body, a distant one for the tail, a low punch and the gun's moving parts.
def shot(name):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', os.path.join(HERE, 'source', 'shots', name + '.flac'), '-f', 'f32le', '-'], capture_output=True, check=True).stdout
    x = np.frombuffer(raw, np.float32).reshape(-1, 2).astype(float); return x / np.abs(x).max()
def passes(x, low, high):
    f = np.fft.rfftfreq(len(x), 1 / RATE)[:, None]; g = 1 / np.sqrt(1 + (np.maximum(f, 1e-3) / high) ** 6) / np.sqrt(1 + (low / np.maximum(f, 1e-3)) ** 6)
    return np.fft.irfft(np.fft.rfft(x, axis=0) * g, len(x), axis=0)
def level(x):  # loudness over the last few milliseconds
    e = np.convolve((x ** 2).mean(1), np.hanning(400) / np.hanning(400).sum(), 'same'); return np.sqrt(e) + 1e-6
def dense(x, much): e = level(x); return x * ((e / e.max() + .003) ** -much)[:, None]  # brings the quiet end of a shot up
def wide(x): return np.repeat(np.asarray(x)[:, None], 2, 1)
def span(x, start, hold, end): t = np.arange(len(x)) / RATE; return x * (np.clip((t - start) / .03 + 1, 0, 1) * np.where(t < hold, 1, .001 ** np.clip((t - hold) / (end - hold), 0, 1.5)))[:, None]
def speed(x, by): i = np.arange(0, len(x) - 1, by); return np.stack([np.interp(i, np.arange(len(x)), x[:, c]) for c in range(2)], 1)
def add(*parts):
    y = np.zeros((max(len(p) for p in parts), 2))
    for p in parts: y[:len(p)] += p
    return y
def finish(name, x, seconds, peak, drive=1.6):
    x = x[:int(seconds * RATE)]; x = np.tanh(passes(x, 32, 17000) * drive / np.abs(x).max()); n = int(.15 * RATE); x[-n:] *= np.linspace(1, 0, n)[:, None]
    save(name, x, peak)
def gun(name, near, mid, k, punch, bolt, tail=.42, by=1.):
    body, far = speed(dense(shot(near), .22), by), speed(dense(shot(mid), .3), by)
    body = body + passes(body, 2600, 16000) * .9  # more of the crack
    parts = [span(body, 0, .16, .7), span(passes(far, 60, 6500), .03, .3, 1.5) * tail, wide(tone(*punch))]
    parts += [wide(late(mix(strike(bolt, .11, .03), burst(bolt * 1.5, bolt, .07, .02, 'band', 3)), .045 + .004 * k))]
    finish(name, add(*parts), 1.5, .95)
# With a suppressor the crack is gone: a short low thump, a breath of gas, and the bolt is the loudest part.
def hushed(name, near, k, punch, bolt, gas, peak, high=1500):
    body = span(passes(dense(shot(near), .15), 90, high), 0, .03, .16)
    breath = burst(gas, gas * .3, .5, .13, 'band', .8); room = np.random.default_rng(k).normal(0, 1, (int(.5 * RATE), 2)) * np.exp(-np.arange(int(.5 * RATE)) / RATE * 13)[:, None]
    works = late(mix(strike(bolt, .5, .035, 210), late(strike(bolt * 1.3, .34, .03), .042), burst(bolt * 1.4, bolt, .2, .02, 'band', 3)), .014)
    finish(name, add(body * .8, wide(breath), wide(tone(*punch)), wide(works), passes(room, 200, 1400) * .06), .6, peak, 1.2)
def distant(name, mid, high=4200, by=1.): finish(name, span(speed(passes(dense(shot(mid), .35), 70, high), by), 0, .5, 1.6).mean(1)[:, None].repeat(2, 1), 1.6, .9)
for k in range(3):
    gun(f'rifle{k}', f'ar15_{k % 2}', f'ar15_mid_{k % 2}', k, (150 - 6 * k, 46, .55, .13), 2300, by=(1., 1., .965)[k])
    gun(f'ak{k}', f'ak47_{k}', f'ak47_mid_{k % 2}', k, (125 - 5 * k, 38, .7, .16), 1700, .45)
    gun(f'pistol{k}', f'9mm_{k}', f'9mm_mid_{k % 2}', k, (175 - 6 * k, 58, .5, .1), 2900, .34)
    hushed(f'rifle_sd{k}', f'blackout_{k % 2}', k, (140 - 5 * k, 62, .5, .07), 2300, 3600 + 200 * k, .62)
    hushed(f'smg_sd{k}', f'm45_{k}', k, (165 - 6 * k, 80, .34, .05), 2700, 4300 + 250 * k, .5, 1300)
    hushed(f'pistol_sd{k}', f'9mm_{k}', k, (180 - 6 * k, 85, .36, .05), 3100, 4000 + 250 * k, .52, 1400)
    hushed(f'marksman{k}', f'3006_{k % 2}', k, (112 - 4 * k, 40, .8, .13), 1900, 2900 + 150 * k, .8, 2100)
for k in range(2):
    distant(f'rifle_far{k}', f'ar15_mid_{k}'); distant(f'ak_far{k}', f'ak47_mid_{k}'); distant(f'smg_far{k}', f'm45_mid_{k}', 5000); distant(f'marksman_far{k}', f'3006_mid_{k}', 3400)
# A grenade: heavy gunshots slowed down for the blast, a sweep that drops below hearing, a long rolling rumble, then falling grit.
for k in range(2):
    blast = add(span(speed(dense(shot(f'12gauge_{k}'), .3), .42), 0, .25, 1.4), span(speed(dense(shot(f'3006_mid_{k}'), .4), .3), .02, .6, 2.8) * .8, span(shot(f'3006_{k}'), 0, .03, .2) * .7)
    n = int(3 * RATE); roll = passes(rng.normal(0, 1, (n, 2)), 28, 170); roll /= np.abs(roll).max(); t = np.arange(n) / RATE
    roll *= (np.minimum(1, t / .04) * np.exp(-t * 1.7) * (1 + .35 * np.sin(t * 19 + k)))[:, None]
    grit = np.zeros((n, 2))
    for _ in range(90):
        at = .35 + rng.exponential(.45); bit = burst(rng.uniform(1500, 5500), 900, rng.uniform(.02, .1), rng.uniform(.008, .03), 'band', 2); i = int(at * RATE); side = rng.uniform(.2, .8)
        if i + len(bit) < n: grit[i:i + len(bit)] += np.stack([bit * side, bit * (1 - side)], 1)
    finish(f'boom{k}', add(blast, roll * 1.1, wide(tone(92, 24, 1.1, .75)), wide(burst(5200, 500, .5, .09, 'high')), grit * .8), 3, .98, 2.6)
# The big pistol: .45 recordings slowed down, over a deeper punch. Last, so that the sounds before it stay as they are.
for k in range(3): gun(f'eagle{k}', f'm45_{k}', f'm45_mid_{k}', k, (118 - 5 * k, 34, .85, .17), 1900, .5, .84)
print(len(os.listdir(OUT)), 'sounds')
