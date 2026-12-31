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

All six guns use the approved local recordings. The C# mix supersedes the historical
weapon levels above. Only shot playback runs lower for a heavier sound. Fire intervals,
the simulation and hand animations are unchanged.

- Player shots use gain 0.55 and speed 0.90–0.98. LANNER uses `flow_indoor` in a room
  when present. Otherwise it uses one of its three rifle takes.
- GOSHAWK uses gain 0.17 and speed 0.85–0.95. Beyond 15 m it plays `goshawk_distant`.
  At 15 m or closer it plays `goshawk_close` outside and `goshawk_indoor` inside.
  Missing any of these three switches guards alone to `goshawk_far0` and `goshawk_far1`.
- XAudio2 adds outdoor reverb except for SHIKRA and ALTAI. Indoors there is no reverb send.
- Reload sounds start 60 ms before their contact targets. MERLIN's slide and BUZZARD's bolt
  need 80 ms. With empty and partial reloads at 60 Hz, the largest change in contact onset
  from the original bank was 7.7 ms. The check uses a 3 ms energy window crossing 20% of
  its maximum at each cue's playback speed.

Offline checks used the Windows reverb impulse response, centred sources and no radio.
At 5 m and midpoint pitch, LANNER take 0 exceeded GOSHAWK by 16.4 dB outdoors and
the player's room report led by 13.4 dB indoors (loudest sliding 10 ms). Across all
five player guns and guard variants sampled at 0.01 playback speed increments, the
minimum lead was 4.9 dB for an isolated shot. Simultaneous fire can add up.
MERLIN take 0 reached the last 10 ms block above −20 dB at 470 ms outdoors.
The five-shot LANNER test dropped at least 6.3 dB between shots at speeds 0.90, 0.94 and 0.98.

## Assets and checks

Git ignores the Ogg files. Restore the 35 approved files from
`D:\Dustline-Pictures\Gun-Sounds\approved` to `Assets/Audio` before importing or building.
The importer checks those files in place. It still copies the remaining `AudioNames`
from the Rust archive. The three original Flow files are also separate local assets.
The source lists for the CC0 recordings are `sources.txt`, `sources2.txt` and
`heavy-sources.txt` in the same Gun-Sounds folder. See `mix-check.csv` and
`reload-check.csv` for the installed levels and timing.

Run `dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll audio` after the Release build.
For a listening pass use `Dustline.bat --window` while holding the shared GPU lock.
Walk into a lit room and back out, sprint and slide. Fire bursts at sand, concrete, metal,
glass and guards. Listen for delayed brass. Reload partway and from empty, watching the
hands. Turn toward a firing guard and check left/right, level with distance, misses, calls
and the fall. Once missions request two radio lines, listen for uninterrupted speech,
reduced wind and gunfire, then a gradual return to full volume.
