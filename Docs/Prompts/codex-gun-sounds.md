# Prompt for Codex: gun sounds with the weight of Project IGI

Copy everything below the line into Codex, opened in `D:\Code\Shooting Game`.

---

You are the audio engineer of Dustline, a tactical shooter in C# / .NET 10. Give its five guns new sounds with the weight of Project IGI and IGI 2: dry, heavy, close shots that ring out over open ground, and crisp mechanical reloads. Make them for our game. Do not copy theirs.

## First

1. Read `AGENTS.md`, `CLAUDE.md` and `Docs/Audio.md`. Work in this folder on branch `claude/response`. Do not create another folder or branch, and do not push.
2. Run `git status`. If files you need have changes that are not yours, stop and ask the owner.
3. Back up `Assets/Audio`, `Game/Audio` and `Docs/Audio.md` to `D:\Dustline-Pictures\Gun-Sounds\backup-before`. Everything you make for listening goes to `D:\Dustline-Pictures\Gun-Sounds`, never into the project.

## What the owner allows

The owner asked for new gun sounds on 31 December 2026. That covers only the files listed under "The guns" and "Handling". Music, voices, radio lines, footsteps, bullet hits, brass and wind are approved: leave them alone.

Nothing replaces a file in `Assets/Audio` before the owner has heard it and said yes. Until then your versions live in `D:\Dustline-Pictures\Gun-Sounds\proposal`.

## Hard limits

- No sound from IGI, IGI 2, OpenIGI or any other game, not even as a layer, a sample to match or a source to process. OpenIGI is GPL-3.0: do not copy its code either.
- Use what is already on this PC first: the CC0 recordings in `GameInRust/native/art/source/shots` and `GameInRust/native/art/source/recorded`. Check the licence note of every file you use. `GameInRust/` is read-only: copy out of it, never write into it. Never run its `sounds*.py`, which overwrite approved sounds.
- If you need another recording, ask first and give its name, address, size and licence. Only CC0, or a licence that allows sale. No paid sounds and no new packages.
- No text on the screen, no change to damage, recoil, reload times or guards.

## The guns

Three takes each, clearly the same gun but never the same wave. Keep the file names, because the game finds them by name.

| Gun on screen | Files | What it is | How it should feel |
|---|---|---|---|
| LANNER | `rifle0-2` | 5.56 mm carbine, automatic, one shot every 0.105 s | Hard crack, short chest thump. Shots in a burst stay separate |
| MERLIN | `pistol0-2` | 9 mm pistol | Sharper and shorter than the carbine, but with body |
| SHIKRA | `smg_sd0-2` | Suppressed submachine gun, one shot every 0.078 s | Soft cough, and the bolt is as loud as the shot. No crack, no echo |
| ALTAI | `marksman0-2` | Suppressed 7.62 mm scoped rifle | Deep, heavy push and a long low tail. Clearly the strongest of the quiet guns |
| BUZZARD | `shotgun0-2` | 12 gauge, semi-automatic | The widest and lowest boom |

The guards carry the carbine too: `rifle_far0-1`, `flow_close`, `flow_distant` and `flow_indoor`. Their shots have to be recognised as the same rifle, with less crack and more air the farther away they are. The player's own shot must stay the loudest: an earlier measurement had a guard's rifle at 5 m 0.7 dB louder than the player's.

## Handling

`mag_release`, `mag_out`, `mag_in`, `bolt`, `bolt_pull`, `clip_out`, `clip_in`, `slide_home`, `shell_in0-3`, `shell_bolt`, `draw`, `empty`.

Metal and polymer in a glove, close to the ear, no room. Each click has to be told apart with closed eyes: catch, magazine out, magazine in, bolt. The code plays them 60 ms before the hand arrives, and today's contacts lie 60 to 80 ms into most files. Keep each contact where it is now, within 10 ms, or sound and hand drift apart.

## Figures to aim for

Measured in IGI for its pistol, from the listener's place: the shot takes about 0.52 s to fall by 20 dB, with its energy around 620 Hz. Reload clicks are 10 to 14 dB below the shot, own footsteps 20 dB below.

Ours today, mixed to mono, before the game's echo:

| File | Falls by 20 dB in | Half of its energy lies below | Loudest 10 ms |
|---|---:|---:|---:|
| `rifle0` | 50 ms | 377 Hz | -8.5 dB |
| `pistol0` | 30 ms | 277 Hz | -9.0 dB |
| `smg_sd0` | 40 ms | 214 Hz | -15.1 dB |
| `marksman0` | 40 ms | 109 Hz | -6.5 dB |
| `shotgun0` | 60 ms | 123 Hz | -4.4 dB |
| `rifle_far0` | 30 ms | 644 Hz | -5.7 dB |
| `mag_out` | 90 ms | 1403 Hz | -16.1 dB |
| `mag_in` | 70 ms | 1167 Hz | -21.2 dB |

So the shots are short and dull: they lack the middle, 400 to 1500 Hz, where weight is heard on small speakers. Outside, `XAudioOutput` already adds an echo that brings `rifle0` to 0.49 s and `pistol0` to 0.26 s. Build body into the files and leave the long tail to that echo, or it will be there twice. The quiet guns, SHIKRA and ALTAI, get no echo from the game: the tail of the ALTAI has to be in its files. `pistol0` with echo should reach 0.45 to 0.55 s. In a burst of the carbine the level has to drop by at least 6 dB between shots.

## Files and code

- Weight, not noise. The owner once found the game's sounds irritating beside the voices. Match the perceived loudness of today's files within 1 dB, and make the shots feel heavier by their body.
- Ogg Vorbis, 44.1 kHz, stereo, first sample of the shot within 5 ms, no silence before it, no clipping after decoding (several of today's files peak above 0 dB), no click at the end. Keep each file under 1.6 s.
- Where the sounds are played: `Game/Audio/SoundCues.cs` (`PlayerShot`, `GuardShot`), `Game/Audio/Takes.cs`, `Game/Weapons/PlayerWeapon.cs` (`AdvanceReload`). Reverb: `XAudioOutput.Surroundings`. Change code only if a sound cannot work without it, in the smallest way, and say why.
- Put your build script and a list of every source file with its licence into `D:\Dustline-Pictures\Gun-Sounds`, so that each sound can be made again.
- Add credits only where a licence asks for them, and ask before any new line appears in the credits on the settings screen.

## Order

1. Measure today's files as in the table and save the figures.
2. Make the LANNER and the MERLIN with their reloads first. Stop there.
3. Give the owner one listening file per gun, old then new: a single shot, a burst of five, a full reload, all at the level the game plays them, with the outdoor echo. Say in two sentences what changed. Wait for a yes.
4. Only then make the other three guns and the guards' rifle, and ask again.
5. After a yes, copy the approved files into `Assets/Audio`. Git ignores them, so also keep a copy in `D:\Dustline-Pictures\Gun-Sounds\approved`, and tell the owner that `Tools/AssetPipeline` still copies the old ones out of `GameInRust`.

## Checks

- Take the lock before you start the game, `--check` or the rendering tests: create the folder `D:\workspace\dustline-gpu.lock`, and remove it afterwards. If it is already there, somebody else is using the graphics card: wait, and do not delete it.
- `dotnet build Dustline.slnx -c Release -m:1` with 0 warnings, then `dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll` and `dotnet Game/bin/Release/net10.0-windows/Dustline.dll --check`.
- Measure the new files the same way and put old and new side by side.
- Update `Docs/Audio.md`. Commit as mrahulgfx, without a co-author line.

End with: what changed, the figures before and after, the sources with their licences, and what you could not judge. You cannot hear: say so, and leave the last word on every sound to the owner.
