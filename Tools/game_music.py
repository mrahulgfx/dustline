"""Makes the tune of the game from a finished piece of music: Assets/Audio/music_game.ogg, which repeats without a seam.

python Tools/game_music.py <any audio file> [beats per minute, 92 if left out] [output file]

The last two bars run over into the first two, on the beat. The tune is brought to the loudness of the title's."""
import subprocess, sys
from pathlib import Path
import numpy as np, soundfile as sf
RATE = 44100; AUDIO = Path(__file__).resolve().parents[1] / 'Assets' / 'Audio'

def read(path):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', str(path), '-f', 'f32le', '-ac', '2', '-ar', str(RATE), '-'], capture_output=True, check=True).stdout
    return np.frombuffer(raw, '<f4').reshape(-1, 2).astype(float)

def loudness(x):
    """Mean level in dB of the parts that are not silent."""
    n = RATE // 10; power = (x[:len(x) // n * n].reshape(-1, n * 2) ** 2).mean(1); power = power[power > 1e-6]; return 10 * np.log10(power.mean())

def loop(x, bpm):
    """Cuts silence and the fade at the end, keeps whole bars, and lays the end over the beginning."""
    level = np.abs(x).max(1); x = x[np.nonzero(level > .02 * level.max())[0][0]:]
    second = 10 * np.log10((x[:len(x) // RATE * RATE].reshape(-1, RATE * 2) ** 2).mean(1) + 1e-9); x = x[:(np.nonzero(second > np.median(second) - 7)[0][-1] + 1) * RATE]
    bar = 4 * 60 / bpm * RATE; over = round(2 * bar); bars = int((len(x) - over) / bar); assert bars >= 8, 'Too short to repeat.'
    n = round(bars * bar); y = x[:n].copy(); t = np.linspace(0, np.pi / 2, over)[:, None]
    y[:over] = x[:over] * np.sin(t) + x[n:n + over] * np.cos(t); return y

if __name__ == '__main__':
    if len(sys.argv) < 2: sys.exit(__doc__)
    y = loop(read(sys.argv[1]), float(sys.argv[2]) if len(sys.argv) > 2 else 92); y *= 10 ** ((loudness(read(AUDIO / 'music_menu.ogg')) - loudness(y)) / 20)
    y *= min(1, .89 / np.abs(y).max()); out = Path(sys.argv[3]) if len(sys.argv) > 3 else AUDIO / 'music_game.ogg'
    sf.write(out.with_suffix('.wav'), y, RATE, subtype='PCM_16'); subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', str(out.with_suffix('.wav')), '-map_metadata', '-1', '-c:a', 'libvorbis', '-q:a', '5', str(out)], check=True); out.with_suffix('.wav').unlink()
    seam = np.abs(y[0] - y[-1]).max(); print(f'{out.name}: {len(y) / RATE:.1f} s, {loudness(y):.1f} dB, step at the seam {seam:.3f}, usual step {np.abs(np.diff(y, axis=0)).mean():.3f}')
