"""Speaks lines of every raid.json with Kokoro-82M (Apache 2.0) in the voices of the first game and writes how far the mouths open.

python Tools/voices.py <output folder> [part]     speaks every line whose voice begins with "brief" or "radio"
python Tools/voices.py --mouths                   only writes Assets/Maps/Headquarters/mouths.txt from the installed recordings

The voices, their speed and what they come through are those of GameInRust/native/art/radio_voices.py. The recordings are
approved: speaking them again gives the same ones as long as the words stay the same."""
import os, re, subprocess, sys
from pathlib import Path
import numpy as np, soundfile as sf
ROOT = Path(__file__).resolve().parents[1]; AUDIO = ROOT / 'Assets' / 'Audio'; MODEL = Path(os.environ.get('KOKORO', Path.home() / '.cache' / 'hyperframes' / 'tts'))
WHO = {'HALE': 'Hale', 'VOLKOV': 'Tanya', 'MERCER': 'David', 'COLE': 'Kestrel', 'REED': 'Noah'}
TRIM = 'silenceremove=start_periods=1:start_threshold=-48dB'

def lines():
    text = '\n'.join(path.read_text(encoding='utf8') for path in sorted(ROOT.glob('Assets/Maps/*/raid.json')))
    for voice, speaker, words in re.findall(r'"voice":\s*"((?:brief|radio)\w+)",\s*"speaker":\s*"([^"]+)",\s*"words":\s*"([^"]+)"', text): yield voice, next(who for name, who in WHO.items() if name in speaker), words

def speak(folder):
    from kokoro_onnx import Kokoro
    source = (ROOT / 'GameInRust/native/art/radio_voices.py').read_text(encoding='utf8'); cast = {}; exec(source[source.index('RADIO = '):source.index('NAMED = ')], cast)
    k = Kokoro(str(MODEL / 'models/kokoro-v1.0.onnx'), str(MODEL / 'voices/voices-v1.0.bin')); folder = Path(folder); folder.mkdir(parents=True, exist_ok=True)
    for name, who, words in lines():
        if len(sys.argv) > 2 and sys.argv[2] not in name: continue
        mix, language, speed, pitch, through = cast['CAST'][who]
        if name.startswith('brief'): through = cast['OWN']  # face to face
        wave, rate = k.create(words, voice=sum(k.get_voice_style(v) * np.float32(w) for v, w in mix.items()), speed=speed / pitch, lang=language)
        raw, path = str(folder / (name + '.wav')), str(folder / (name + '.ogg')); sf.write(raw, wave, rate)
        chain = f'asetrate={round(rate * pitch)},aresample=44100,{TRIM},areverse,{TRIM},areverse,{through},afade=t=in:d=0.01,apad=pad_dur=0.12'
        run = lambda more, to: subprocess.run(['ffmpeg', '-hide_banner', '-y', '-i', raw, '-af', chain + more, '-ar', '44100', '-ac', '1', '-map_metadata', '-1', *to], capture_output=True, text=True)
        mean = float(run(',volumedetect', ['-f', 'null', '-']).stderr.split('mean_volume: ')[1].split(' dB')[0])
        run(f',volume={-19 - mean:.1f}dB,alimiter=limit=0.9:level=false', ['-c:a', 'libvorbis', '-q:a', '5', path]); os.remove(raw); print(f'{name:10} {who:8} {sf.info(path).duration:4.1f} s  {words}')

def mouths():
    """How loud every line at the headquarters is, 25 times a second, like GameInRust/native/art/mouths.py."""
    out = []
    for name, _, _ in lines():
        if not name.startswith('brief'): continue
        wave, rate = sf.read(AUDIO / (name + '.ogg'), always_2d=True); wave = wave.mean(1); step = rate // 25; n = len(wave) // step
        level = np.sqrt((wave[:n * step].reshape(n, step) ** 2).mean(1)); level = np.clip((level / np.percentile(level, 92) - .08) / .92, 0, 1) ** .8
        level = np.convolve(np.pad(level, 1), (.25, .5, .25), 'valid'); out.append(name + ' ' + ''.join('0123456789abcdef'[round(min(1, v) * 15)] for v in level))
    (ROOT / 'Assets/Maps/Headquarters/mouths.txt').write_text('\n'.join(out) + '\n', encoding='utf8', newline='\n'); print(len(out), 'mouths')

if sys.argv[1:] == ['--mouths']: mouths()
elif len(sys.argv) in (2, 3): speak(sys.argv[1])
else: print(__doc__)
