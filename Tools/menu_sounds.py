"""Makes the four sounds of the menus: Assets/Audio/menu_move, menu_choose, menu_back and menu_deploy. All of it is computed here.
Small switches of a field set: a key, the latch behind it, and a short tone from the speaker. python Tools/menu_sounds.py [folder]"""
import subprocess, sys
from pathlib import Path
import numpy as np
RATE = 44100; OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / 'Assets' / 'Audio'; rng = np.random.default_rng(7)
count = lambda s: int(s * RATE)
def noise(s, low, high):
    n = count(s); f = np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1e-3); x = np.fft.irfft(np.fft.rfft(rng.normal(0, 1, n)) / np.sqrt((1 + (f / high) ** 6) * (1 + (low / f) ** 6)), n); return x / np.abs(x).max()
def dying(s, half, attack=.0006): t = np.arange(count(s)) / RATE; return .5 ** (t / half) * np.minimum(1, t / attack)
hit = lambda s, low, high, half: noise(s, low, high) * dying(s, half)
def tone(s, freq, half, to=None): t = np.arange(count(s)) / RATE; f = freq * ((to or freq) / freq) ** (t / s); return np.sin(2 * np.pi * np.cumsum(f) / RATE) * dying(s, half, .003)
def put(s, *parts):
    y = np.zeros(count(s))
    for at, gain, p in parts: i = count(at); p = p[:len(y) - i]; y[i:i + len(p)] += p * gain
    return y
def save(name, x, peak):
    x[-count(.01):] *= np.linspace(1, 0, count(.01)); x = np.tanh(x / np.abs(x).max() * 1.2); x = (x * peak / np.abs(x).max() * 32767).astype('<i2')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '6', str(OUT / (name + '.ogg'))], input=x.tobytes(), check=True); print(name)
save('menu_move', put(.07, (0, 1, hit(.03, 1800, 6500, .003)), (.002, .35, tone(.05, 1450, .009))), .28)
save('menu_choose', put(.22, (0, 1, hit(.05, 700, 4200, .006)), (.004, .9, hit(.09, 90, 420, .016)), (.045, .6, hit(.03, 1500, 5200, .004)), (.05, .3, tone(.14, 990, .028))), .5)
save('menu_back', put(.2, (0, 1, hit(.05, 500, 3000, .007)), (.003, .8, hit(.09, 70, 330, .018)), (.03, .28, tone(.14, 700, .03, 520))), .42)
save('menu_deploy', put(.7, (0, .9, hit(.06, 600, 3800, .007)), (.075, 1, hit(.08, 900, 5000, .008)), (.08, 1.3, hit(.4, 40, 190, .06)), (.085, .35, hit(.35, 300, 1500, .05)), (.16, .3, tone(.3, 660, .05)), (.27, .3, tone(.35, 990, .07))), .62)
