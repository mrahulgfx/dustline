# Outpost 07 audio

## Mission contract

Use the Ogg filename stem, without a directory or extension. For example, a mission can call
`combat.Sounds.Speak("talk1_0_0")` and then `combat.Sounds.Speak("talk1_7_0")`.
Playback waits for the previous line's samples to finish. Mission code decides when to enqueue
each line. This change adds no automatic dialogue, subtitles or menu audio.

- `Play(name, volume = 1f, speed = 1f)` plays at the listener.
- `PlayAt(name, at, volume, reach)` uses world meters and a random speed of 0.95–1.05.
- `Speak(name)` uses the voice channel. Guard shouts are spatial effects.

Simulation writes value-type cues to one list on `PlayerCombat`. Both draw paths drain it
once per frame. A draw without a step cannot repeat a shot. Multiple fixed steps retain
their individual cues. Restart clears pending cues and shout timers immediately. The next
draw stops old voices and clears queued speech before consuming new events. Brass remaining
from the previous fight cannot make new sounds.

## Playback and limits

`Game/Audio/GameAudio.cs` applies `Config/Audio.json` master, effects and voice levels.
`Engine/Audio` computes stereo gains using the listener's right vector at emission. It
reserves two of 64 slots for wind and speech. Effects reuse idle slots or replace the next
slot in rotation when all 62 are busy. These are implementation budgets. The undrawn
cue list and speech backlog each accept 256 entries and drop excess arrivals to avoid
unbounded growth or allocations.

`Engine.Audio.XAudio2` uses NVorbis 0.10.5 and Vortice.XAudio2 3.9.0 (both MIT).
At startup it decodes 44.1 kHz mono and stereo clips to shared stereo float buffers
(about 71 MiB of system memory). Voice and buffer storage is reused. The window owner
releases source voices, mastering voice, engine and buffers on exit. An unavailable output
at startup produces one stderr diagnostic and silent drains. There is no hot-plug recovery.
`--check` skips opening audio. The tests use a fake output and the real decoder.

## Reference values

Numbers come from `GameInRust/native/src/`.

- `fx.rs` scales effects by 0.7 and spatial gain by `reach / (reach + distance)`.
  Wind loops at 0.25. Shelter changes by 0.8 per second and removes up to 75% of wind.
  The C# map's three room bounds in `environment.json` determine shelter and hard footsteps
  at each emitter. Outside steps use sand. Stereo panning approximates Bevy spatial playback.
- `game.rs` and `arms.rs` use three M4 reports at 0.55, speed 0.96–1.04.
  Magazine release is 0.5. Out/in contacts lead hand motion by 60 ms at 23.5%/70%
  of a tactical reload or 7.5%/66% of a dry reload. The dry bolt slap is at 82%.
  Steps follow the existing half-bob crossings. Sliding sounds once on entry.
- `fx.rs` gives brass a 1.2 m/s downward threshold and 3 m reach. World hits use
  0.7 at 10 m reach and metal or stone has an 8% ricochet chance. Body and head hits
  use 0.95 at 22 m reach from `game.rs`.
- `soldier.rs` uses the two rifle_far takes for guard fire at all ranges, 0.75 at
  15 m reach. There is no near/far switch in the reference. The reload sound is
  the throttled reload shout. Rust supplies no separate guard magazine cue.
  Misses past 3 m use whiz if the shot reaches the player. `rig.rs` uses the walk
  cycle and the falling hip crossing 0.42 m. Guard voices follow `fx.rs` cooldowns.
- `radio.rs` uses a 0.25 radio click and 1.05 speech. `fx.rs` lowers other channels
  toward 0.3 at 3.5 per second, recovering at 1 per second. Playback uses actual
  clip completion instead of subtitle durations.

## Installed weapon mix

The current C# mix supersedes the historical weapon levels above. Playback speed affects
the sound alone. AI hearing still uses each weapon's noise radius.

| Weapon | Gain | Playback speed | Outdoor echo |
|---|---:|---:|---|
| LANNER, MERLIN, BUZZARD | 0.55 | 0.90-0.98 | Yes |
| SHIKRA | 1.00 | 1.00-1.08 | No |
| ALTAI | 0.65 | 1.00-1.08 | No |
| SAKER | 0.60 | 1.00-1.08 | No |
| GOSHAWK nearby / beyond 15 m / fallback | 0.39 / 0.45 / 0.33 | 1.00-1.04 | Yes |

`shotVolume` in the weapon definition controls local gain. The quiet guns play a little
faster to keep the attack distinct. SAKER combines local .30-06 and Blackout recordings
with a deep low-frequency thump. Each take includes the bolt pull at 0.24 to 0.27 s
and the closing click at 0.45 to 0.50 s, well before the next shot at 0.92 s. MERLIN uses the new `magnum` takes. The old pistol files remain intact.

In rooms there is no reverb send. LANNER uses `flow_indoor` there when available.
GOSHAWK uses `goshawk_distant` beyond 15 m and `goshawk_close` or `goshawk_indoor`
at closer ranges. If any of those are absent it uses `goshawk_far0` and `goshawk_far1`.
Guard shots reach half volume at 26 m. The fallback recordings need less gain.

GOSHAWK now plays at natural speed or slightly faster. The guard firing interval
remains 0.115 s. Its three reports were rebuilt on 31 December 2026 after figures measured
from the AK in Project IGI, because the earlier ones had lost nearly everything above 1 kHz
and below 60 Hz. They use the project's CC0 AK-47 recordings only. The distant report is
duller on purpose. The fallback takes are unchanged. The owner approved the new sound after
playing it the same day.

All six player weapons lead individual guard shots by at least 0.4 dB in loudness (K-weighted)
and 0.5 dB in the loudest sliding 10 ms. SHIKRA is the closest. The offline check sampled
speeds at 0.01 intervals with centred sources, the Windows reverb impulse and
no radio. Multiple guards firing together can be louder.

Reload cues lead contact by 60 ms except for MERLIN's slide and BUZZARD's bolt, which
lead by 80 ms. The new MERLIN keeps the previous reload duration.

## Assets and checks

Git ignores the Ogg files. Under `D:\Dustline-Pictures\Gun-Sounds`, copy the 38 files
from `approved` and only `magnum0.ogg` through `magnum2.ogg` from `combat\proposal`
into `Assets/Audio`. The older sniper takes in the latter folder are superseded.
The importer checks these 41 files in place and still copies the remaining
`AudioNames` from the Rust archive. The three Flow files are separate local assets.
The latest SAKER build script, CC0 source list and mix measurements are under
`saker`. Run `python saker/build.py` from the Gun-Sounds folder to regenerate
the three approved takes in `proposal/saker`. GOSHAWK is built the same way with
`python bang/build.py`, and `python bang/check.py` compares it with the player's guns.

Run `dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll audio` after the Release build.
For a listening pass use `Dustline.bat --window` while holding the shared GPU lock.
Walk into a lit room and back out, sprint and slide. Fire bursts at sand, concrete, metal,
glass and guards. Listen for delayed brass. Reload partway and from empty, watching the
hands. Turn toward a firing guard and check left/right, level with distance, misses, calls
and the fall. Once missions request two radio lines, listen for uninterrupted speech,
reduced wind and gunfire, then a gradual return to full volume.

## Briefing, menus and the tune

The seven lines at the headquarters (`brief1_*`) and four over the radio (`radio1_*`) are spoken by
Kokoro-82M in the voices of the first game: `python Tools/voices.py <folder>`. The owner approved these
recordings on 1 January 2027. Lines spoken in the room skip the radio click (`SoundCues.Speak`).

`Tools/menu_sounds.py` computes `menu_move`, `menu_choose`, `menu_back` and `menu_deploy`. They have a slot
of their own, which plays while everything else is held.

`music_game.ogg` plays in the title and every page before a mission, and fades out within a second once the
game starts. The owner wants no tune after that. `music_menu.ogg` is only the fallback without it.
It comes from Google Flow Music. `python Tools/game_music.py <file> [bpm]` cuts a
piece to whole bars, lets its end run over into its beginning and brings it to the loudness of the title's tune.

## Missions 2 to 5

`brief2_*` to `brief5_*` and `radio2_*` to `radio5_*` are made the same way. The owner approved the words on 1 January 2027; the lines are listed in
`Docs/superpowers/specs/2027-01-01-missions-2-to-5-design.md`. Closing and some radio lines are the approved recordings of the first game.
`rain.ogg` is computed by `Tools/weather_sounds.py`. `air_snow`, `air_coast` and `step_snow0` to `step_snow5` come from the first game.

`GameAudio.Follow` sets how loud each air is: rain 0.12, snow 0.25, coast 0.15, wind 0.25, because the files differ by up
to 20 dB. Keep them well below the voices.
