"""Speaks every radio line of the story with Kokoro-82M (Apache 2.0, free in commercial games) and writes assets/sounds/talk<mission>_<done>_<n>.ogg.
The lines are read from src/story.rs, so run it again after changing one: python native/art/radio_voices.py [part of a name]"""
import os, re, subprocess, sys
import numpy as np, soundfile as sf
from kokoro_onnx import Kokoro
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'sounds')
MODEL = os.environ.get('KOKORO', os.path.expanduser('~/.cache/hyperframes/tts'))
RADIO = 'highpass=f=280,highpass=f=280,lowpass=f=3900,equalizer=f=1900:t=q:w=1:g=4,acompressor=threshold=-24dB:ratio=5:attack=3:release=80:makeup=3,asoftclip=type=tanh'
TAPE = 'highpass=f=380,highpass=f=380,lowpass=f=3000,acompressor=threshold=-26dB:ratio=6:attack=3:release=80:makeup=4,asoftclip=type=tanh'
OWN = 'highpass=f=85,equalizer=f=3000:t=q:w=1:g=2,acompressor=threshold=-20dB:ratio=3:attack=6:release=120:makeup=2'
# Who: voices and how much of each, language, speed, pitch, and what the voice comes through.
CAST = {
    'Kestrel': ({'bm_george': 1}, 'en-gb', 0.96, 0.92, OWN),
    'Tanya': ({'af_heart': 0.6, 'bf_emma': 0.4}, 'en-gb', 0.98, 1, RADIO),
    'David': ({'am_michael': 1}, 'en-us', 1.03, 1, RADIO),
    'Hale': ({'am_onyx': 0.6, 'am_fenrir': 0.4}, 'en-us', 0.92, 0.92, RADIO),
    'Noah': ({'am_puck': 1}, 'en-us', 1.06, 1.1, RADIO),
    'Elena': ({'bf_isabella': 0.7, 'af_bella': 0.3}, 'en-gb', 1.0, 1, OWN),
    'Farah': ({'af_sarah': 0.5, 'bf_alice': 0.5}, 'en-gb', 0.95, 0.95, OWN),
    'Unknown': ({'bm_fable': 0.6, 'am_echo': 0.4}, 'en-gb', 0.84, 0.86, TAPE),
    'Soren': ({'bm_lewis': 0.7, 'bm_daniel': 0.3}, 'en-gb', 0.88, 0.93, TAPE),
}
NAMED = {'LATE': 50, 'GRAVE': 60, 'FALCON': 61, 'NODE': 62}
TRIM = 'silenceremove=start_periods=1:start_threshold=-48dB'

def lines():
    text = open(os.path.join(HERE, '..', 'src', 'story.rs'), encoding='utf8').read()
    for m, block in enumerate(re.findall(r'^        talk: &\[\n(.*?)^        \],', text, re.S | re.M)):
        done = n = None
        for row in block.splitlines():
            # Lines near the end of a stand and those of the closing scenes have named numbers.
            if g := re.match(r'\s*\(([\w +]+), &\[', row): done, n = sum(int(v) if v.isdigit() else NAMED[v] for v in g[1].split(' + ')), 0
            for who, said in re.findall(r'\(Who::(\w+), "([^"]+)"\)', row):
                yield f'talk{m + 1}_{done}_{n}', who, said; n += 1

if __name__ == '__main__':
    k = Kokoro(f'{MODEL}/models/kokoro-v1.0.onnx', f'{MODEL}/voices/voices-v1.0.bin')
    for name, who, said in lines():
        if len(sys.argv) > 1 and sys.argv[1] not in name: continue
        mix, lang, speed, pitch, through = CAST[who]
        if name.startswith(('talk10_', 'talk11_', 'talk12_60')): through = OWN  # said face to face
        wave, rate = k.create(said, voice=sum(k.get_voice_style(v) * np.float32(w) for v, w in mix.items()), speed=speed / pitch, lang=lang)
        raw, path = os.path.join(OUT, name + '.wav'), os.path.join(OUT, name + '.ogg')
        sf.write(raw, wave, rate)
        chain = f'asetrate={round(rate * pitch)},aresample=44100,{TRIM},areverse,{TRIM},areverse,{through},afade=t=in:d=0.01,apad=pad_dur=0.12'
        def run(more, to): return subprocess.run(['ffmpeg', '-hide_banner', '-y', '-i', raw, '-af', chain + more, '-ar', '44100', '-ac', '1', '-map_metadata', '-1', *to], capture_output=True, text=True, check=True).stderr
        mean = float(run(',volumedetect', ['-f', 'null', '-']).split('mean_volume: ')[1].split(' dB')[0])
        run(f',volume={-19 - mean:.1f}dB,alimiter=limit=0.9:level=false', ['-c:a', 'libvorbis', '-q:a', '5', path])
        os.remove(raw)
        print(f'{name:12} {who:8} {sf.info(path).duration:5.2f} s of {max(1.4 + len(said) * 0.06, 2.6):5.2f}  {said}')
