# Dustline for Windows

Dustline is a standalone C# / .NET 10 tactical first-person shooter for Windows built on a custom game engine targeting DirectX 12 (reference hardware: GTX 1650, 4 GB VRAM, 1080p @ 60 FPS).

## Source only

This repository holds the code, shaders, tests, documentation and map data. Models, textures, animations, sounds and built games are not included, because many come from other artists under their own licences. The C# solution builds without them, but the game does not start and the tests that load models fail. The Rust version in `GameInRust/` does not compile without them.

The code is under the [MIT License](LICENSE). It does not cover the art and sound named in [Assets/CREDITS.txt](Assets/CREDITS.txt).

## Quick Start

Requires the **.NET 10 SDK** on Windows.

- Launch directly with `Dustline.bat`, or build and run from the solution root:

```powershell
dotnet build Dustline.slnx -c Release
dotnet Game/bin/Release/net10.0-windows/Dustline.dll --check
dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll
```

To open the playable preview window after building, run `Game/bin/Release/net10.0-windows/Dustline.exe` or `Dustline.bat`.

## Controls (Outpost 07)

- **W / A / S / D** — Move horizontally
- **Shift + W** - Sprint forward
- **C** - Hold to crouch. Press during a sprint to slide and keep holding to stay low.
- **Mouse** — Look around. In a window the first click captures the pointer
- **Left mouse button** — Fire
- **Right mouse button** — Aim through the sights
- **R** — Reload
- **Arrow keys** — Look around without a mouse
- **Escape** — Close window

Runtime window size, focal scale, sensitivity, and audio defaults can be adjusted in `Config/Graphics.json`, `Config/Input.json`, and `Config/Audio.json` without recompiling.

## Current Milestone (Phase 8, enemies that fight)

The active C# foundation provides:

- Clean separation between portable `Engine` (`net10.0`), Windows `Game` (`net10.0-windows`), and automated `Tests`
- 60 Hz fixed-timestep simulation (`FixedTimestepLoop`) independent of frame rate and rendering
- Axis-separated sliding collision against the 216 Outpost 07 collision boxes (`Assets/Maps/Outpost07/outpost.txt`)
- Textured DirectX 12 environment with instanced GLB props, metallic-roughness materials, static sun shadows, procedural sky, roads and lit rooms (`Assets/Maps/Outpost07/environment.json`). Pass `--software` for the simplified collision preview.
- Validated JSON runtime configuration (`Config/*.json`) with file/field/reason diagnostics

- Skinned, animated soldiers with moving sun shadows: Kestrel at the gate and one patrolling guard (`Assets/Maps/Outpost07/characters.json`)

- First-person M4A1 with aiming, recoil, reloading, hits on scenery and enemies (`Assets/Data/Weapons/m4a1.json`)
- Seven guards that see, hear, call each other, search, take cover, fire in turns and reload; wounds, death and starting over
- Opens full screen; `Dustline.bat --window` opens a small window

More weapons, audio, and story missions are planned for Phases 6–11.

## Documentation

- [Docs/Architecture.md](Docs/Architecture.md) — Engine boundaries, coordinate system, fixed timestep, hardware budget
- [Docs/ProjectStructure.md](Docs/ProjectStructure.md) — Active layout and planned folders for future phases
- [Docs/CodingStandards.md](Docs/CodingStandards.md) — C# style, XML docs, error handling, performance rules
- [Docs/AssetPipeline.md](Docs/AssetPipeline.md) — Source art vs runtime assets, VRAM compression, licensing rules
- [Docs/DevelopmentRoadmap.md](Docs/DevelopmentRoadmap.md) — Completed Phase 1 and roadmap for Phases 2–11
- [Docs/Migration.md](Docs/Migration.md) — Mapping from preserved Rust modules in `GameInRust/` to C#
- [Docs/Decisions/](Docs/Decisions/) — Architecture Decision Records

## Editor and Live Version

- `Dustline Editor.bat` — Look at hands, guns and characters, stop at any moment, move palms and fingers, and save to `Assets/Data/Weapons/`. Arrow keys choose and change (Shift ten times as much), F5 saves, F6 compares with the saved hands, F7 shows the arm bones, F8 stops, `.` goes one frame on, F9 undoes, F10 reads the models again.
- `Dustline Live.bat` — Play while the game is being changed. It rebuilds by itself and carries on at the same place. F5 refreshes by hand.

Run only one of the game, the editor and the live version at a time.

## Preserved Rust Game

The complete Rust/Bevy implementation remains read-only in `GameInRust/Dustline-Native/Dustline.exe`. The C# and Rust clients use independent content directories and do not read or write each other's saves.
