"""Makes the sound of rain: Assets/Audio/rain.ogg, twenty seconds that repeat without a seam. All of it is computed here.
A steady hiss from afar, and thousands of single drops on sand, stone and tin. python Tools/weather_sounds.py [folder]"""
import subprocess, sys
from pathlib import Path
import numpy as np
RATE = 44100; SECONDS = 20; N = RATE * SECONDS; OUT = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / 'Assets' / 'Audio'; rng = np.random.default_rng(11)
def noise(low, high):
    f = np.maximum(np.fft.rfftfreq(N, 1 / RATE), 1e-3); x = np.fft.irfft(np.fft.rfft(rng.normal(0, 1, N)) / np.sqrt((1 + (f / high) ** 4) * (1 + (low / f) ** 4)), N); return x / x.std()
t = np.arange(N) / N * 2 * np.pi; swell = 1 + .16 * np.sin(2 * t + 1) + .1 * np.sin(5 * t)
sides = []
for side in range(2):
    y = noise(900, 9000) * .5 * swell + noise(120, 700) * .22 * swell
    for many, low, high, half, gain in ((5200, 1800, 6500, .0016, 2.2), (700, 500, 1500, .005, 2.6), (110, 1500, 2600, .016, 1.6)):
        for at in rng.integers(0, N, many):
            n = int(half * 8 * RATE); s = np.arange(n) / RATE; drop = np.sin(2 * np.pi * rng.uniform(low, high) * s) * .5 ** (s / half) * rng.uniform(.15, 1) * gain; i = (at + np.arange(n)) % N; y[i] += drop
    sides.append(y)
x = np.tanh(np.stack(sides, 1) / 5) ; x = (x * .5 / np.abs(x).max() * 32767).astype('<i2')
subprocess.run(['ffmpeg', '-v', 'error', '-y', '-f', 's16le', '-ar', str(RATE), '-ac', '2', '-i', '-', '-c:a', 'libvorbis', '-q:a', '5', str(OUT / 'rain.ogg')], input=x.tobytes(), check=True); print('rain')
