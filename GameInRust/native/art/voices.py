"""Prepares the soldiers' voice lines from Andrew Helbig's free Modern Soldier sample (source/voices, licence beside them).
The raw clips may be used in games but never shared: keep source/voices out of packages and public repositories. Run: python native/art/voices.py"""
import os, subprocess
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'assets', 'sounds')
LINES = {
    'contact0': 'Enemy_Contact_Contact', 'what0': 'Shock_What_Was_That', 'lost0': 'Enemy_Lost_I_Lost_Him',
    'body0': 'Stealth_Body_Found_I_Found_A_Body', 'reload0': 'Reload_Empty_Out_of_Ammo_4', 'cover0': 'Command_Combat_Intense_Take_Cover_1',
    'down0': 'Squad_Down_Hes_Down_2', 'frag0': 'Grenade_Frag_In_The_Air', 'frag1': 'Explosives_Grenade_2',
    'hurt0': 'Damage_Heavy_4', 'death0': 'Death_Heavy_10',
}
# Only the sound is taken: the cover picture inside the clips would make the engine crash. Quiet ends cut off, the rumble of a close microphone taken out, evened in loudness, and a trace of open land behind it.
TRIM = 'silenceremove=start_periods=1:start_threshold=-45dB'
SOUND = f'{TRIM},areverse,{TRIM},areverse,highpass=f=130,acompressor=threshold=-20dB:ratio=3:attack=4:release=90:makeup=2,apad=pad_dur=0.45,aecho=0.9:0.9:95|210:0.10|0.05,alimiter=limit=0.9'
for name, clip in LINES.items():
    path = os.path.join(OUT, f'say_{name}.ogg')
    def run(more): return subprocess.run(['ffmpeg', '-hide_banner', '-y', '-i', os.path.join(HERE, 'source', 'voices', clip + '.mp3'), '-af', SOUND + more, '-ar', '44100', '-ac', '1', '-map', '0:a', '-map_metadata', '-1', '-c:a', 'libvorbis', '-q:a', '5', path], capture_output=True, text=True, check=True).stderr
    mean = float(run(',volumedetect').split('mean_volume: ')[1].split(' dB')[0])
    log = run(f',volume={-19 - mean:.1f}dB,alimiter=limit=0.95:level=false,volumedetect')
    print(name, os.path.getsize(path), 'mean', log.split('mean_volume: ')[1].split('\n')[0], 'peak', log.split('max_volume: ')[1].split('\n')[0])
