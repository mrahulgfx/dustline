# HUD, menus and wave mode

31 December 2026, branch `claude/hud`. The owner asked for the HUD and the rest "just how Rust did", so words, places, sizes and colours come from `GameInRust/native/src/hud.rs`, `menus.rs`, `chart.rs`, `settings.rs` and `game.rs`. Any other word on the screen needs the owner's yes.

## What there is

- **Title:** falcon and name, OUTPOST 07 (the guards on patrol), WAVE MODE, SETTINGS, QUIT TO DESKTOP, with the approved tune. Entries for the story come with the missions.
- **Wave mode:** difficulty, briefing, then 3, 5 or 7 waves of 3, 5, 7 and 9 attackers. Each brings 60 rounds, and between them wounds heal. The result shows time, kills and accuracy.
- **HUD:** radar, wave, health, gun, one tick per round, banner, notes, hit marks, crosshair, red dot behind the sights, arcs towards guards who are about to notice the player.
- **Calm since 31 December 2026**, as the owner asked, after Project IGI and IGI 2. The body empties from the head down and kneels with the player, beside a bar in ten parts. The held gun shows its picture, name and rounds. For three seconds at the start and after every change the carried guns stand beside the radar, each with its key and all its rounds. Gone: OUTPOST 07, the count of kills, HP and CROUCHED. No word is new.
- `Silhouettes` draws body and guns from the game's own models when it starts (56 ms), so a new gun in the rack gets its picture by itself. Nothing comes from IGI.
- **Pause, settings, questions before anything is lost.** Settings: field of view, volume, music, mouse, difficulty, kept in `%LOCALAPPDATA%/Dustline/settings.json`. The field of view now starts at the Rust game's 67 degrees, was about 52.

## How it is built

- `OverlayQuad` (Engine) is one flat shape, letter, picture or gradient in pixels. `RenderFrameState.Overlay` carries them, `OverlayRenderer` (DirectX 12) draws them last.
- `UiSheet` draws letters, icons (`IconArt`), plates and logo into one picture at the size of the screen, with Windows' own GDI+. `Canvas` lays out in units of a picture 864 high.
- `Hud` and `Radar` draw the game's overlay. `GameMenu` lays out the pages from the parts in `MenuPage`, `GameUi` decides what a choice does, `GameWindow` hands it keys and mouse.
- `WaveMode` and `Sightings` belong to the level (`Game/World`). `Soldier.IsPresent` says who is in it: two reserves in `characters.json` only come with the waves. `Guard.Hunts` marks attackers, who never give up.
- `Difficulty.Normal` has the numbers the guards had before.
- Behind menus the game and its sounds stand still. Only the title's tune plays.

## Different from the Rust game

- The note under the crosshair has a dark strip, because it lies over the gun.
- No splash, no flight into the level, no picture of the graphics quality setting, no controller.
- In OUTPOST 07 a death ends in MISSION FAILED. There is nothing to win there before the first mission.

## Checks

111 tests, both startup checks. GTX 1650, 1080p, first wave: 257 FPS median, 208 FPS 1% low, 3.88 ms GPU, 0 bytes per frame. Pictures: `D:/Dustline-Pictures/Phase10-HUD/rust-look`.

## When the branches are joined

- Git holds no fonts, sounds or logos. `Tools/AssetPipeline` lists them all: run it in the main folder.
- With the multisampled scene target, `OverlayRenderer` has to use its sample count, or draw after the resolve.
- Put the notes of this file and `Docs/Audio.md` into `CLAUDE.md`, which git does not hold either.
