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

## Echo

Shots outside echo: the player's and the guards', but not from quiet guns, and not in rooms, whose recording has its own. `XAudioOutput` sends them to Windows' own reverb as well. No file is changed and no package was added.

Measured on 31 December 2026 with a level meter in the same graph, time until the sound is 20 dB below its loudest 10 ms:

| | Without | With echo |
|---|---:|---:|
| `rifle0` | 0.22 s | 0.49 s |
| `flow_close` | 0.12 s | 0.51 s |
| `pistol0` | 0.03 s | 0.26 s |

In a burst at 570 rounds a minute the sound still drops by 9 dB between shots, 18 dB without echo.

## Flow rifle previews

With all three local Flow clips installed, a guard within the original 15 m half-volume
distance uses the close report, or the indoor report if firing inside a room. Beyond
15 m the distant take plays. The indoor report also covers the player inside a room.
Outdoor player shots keep the three original randomized takes. The existing gain, pitch,
panning and ducking rules still apply. If any of these clips are absent, the original
rifle selection applies to everyone.

## Assets and checks

The 118 original Ogg files, including all 49 available mission lines, are ignored by Git.
For another checkout, copy each stem in `AudioNames` in `Tools/AssetPipeline/Program.cs`
from `GameInRust/native/assets/sounds/<stem>.ogg` to `Assets/Audio/<stem>.ogg` byte for byte
before building. Also copy the separate Google Flow exports `flow_close.ogg`,
`flow_distant.ogg` and `flow_indoor.ogg` into `Assets/Audio` for the full 121-file bank
required by the audio tests and asset pipeline. These are trimmed, level-adjusted 44.1 kHz
Vorbis versions of previews 01–03, with a high-frequency rolloff on the distant shot
and a shortened indoor decay for automatic fire. No raw voice sources are required. The full import tool needs the complete archive.

Run `dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll audio` after the Release build.
For a listening pass use `Dustline.bat --window` while holding the shared GPU lock.
Walk into a lit room and back out, sprint and slide. Fire bursts at sand, concrete, metal,
glass and guards. Listen for delayed brass. Reload partway and from empty, watching the
hands. Turn toward a firing guard and check left/right, level with distance, misses, calls
and the fall. Once missions request two radio lines, listen for uninterrupted speech,
reduced wind and gunfire, then a gradual return to full volume.
