"""How loud every spoken line is, 25 times a second, for the mouths: writes src/mouths.txt. Run after radio_voices.py: python native/art/mouths.py"""
import glob, os, numpy as np, soundfile as sf
HERE = os.path.dirname(os.path.abspath(__file__)); out = []
for path in sorted(glob.glob(os.path.join(HERE, '..', 'assets', 'sounds', 'talk*.ogg'))):
    wave, rate = sf.read(path, always_2d=True); wave = wave.mean(1); step = rate // 25; n = len(wave) // step
    level = np.sqrt((wave[:n * step].reshape(n, step) ** 2).mean(1)); level = np.clip((level / np.percentile(level, 92) - .08) / .92, 0, 1) ** .8
    # Lips do not follow every flutter: a short running mean
    level = np.convolve(np.pad(level, 1), (.25, .5, .25), 'valid'); out.append(os.path.basename(path)[:-4] + ' ' + ''.join('0123456789abcdef'[round(v * 15)] for v in level))
open(os.path.join(HERE, '..', 'src', 'mouths.txt'), 'w', newline='\n').write('\n'.join(out) + '\n'); print(len(out), 'lines')
