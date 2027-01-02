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

## What is in the game

- **Wave Mode** at Outpost 07: three, five, seven or endless waves. You start with two guns and search supply crates for the other four, for rounds, grenades and bandages. The crates fill up again with every wave, and from the fifth on the attackers get better. The game keeps your best wave.
- **Training**: one short round through everything, with slow guards.
- **Five missions** with a briefing at the headquarters, radio talk and a way home: Outpost 07, Salt Flats Relay, The Quarry (rain), Pump Station Nine (night, snow) and Northgate (falling snow). The story ends there.
- Guards that see, hear, call each other, take cover, throw grenades at whoever stays put, and can be blinded by flashbangs. Security cameras that call them, and computers that switch the cameras off.
- Wounds heal only to the next quarter. The rest takes the bandages of a crate.

## Controls

| Key | What it does |
|---|---|
| W A S D, mouse | Move and look |
| Shift, C, Space | Walk, crouch (slide while running), jump |
| Left, right button, R | Fire, aim, reload |
| 1 to 6, wheel | Change guns |
| T | Put the silencer on the LANNER or take it off, once you have found it in a crate |
| G, F | Hand grenade, flashbang |
| E | Use computers, open crates, plant charges |
| M | Live map, the wheel zooms |
| Esc | Pause |

Window size, sensitivity and sound defaults are in `Config/*.json`. `Tools/build.ps1` builds a finished game into `Build/Dustline`. `Dustline.dll --mission Quarry` starts a mission directly.

## Known limits of this pre-release

- It was built in a few days by one person with AI coding agents, and has been played by hand far less than it has been tested.
- There is no saving within a mission, and no driving, ladders or stealth kills.
- The places of missions 2 to 5 are plainer than Outpost 07. Some people still use older models.
- Development has ended. What was done last, and what would come next, is in [Docs/FinalLog.md](Docs/FinalLog.md).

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
