# Migration Status: Rust (`GameInRust`) to C# (`.NET 10`)

`GameInRust/` is preserved as a **read-only reference** containing the complete Bevy 0.20.1 game. Dustline's C# engine and game are developed cleanly as original systems rather than line-by-line Rust translations.

## Module Mapping

| Preserved Rust Module (`GameInRust/native/src/`) | Responsibility in Rust | Planned C# Target | Phase | Status |
|---|---|---|---|---|
| `main.rs` | Startup, app lifecycle, window, resolution fit, failure logging | `Game/Program.cs`, `Game/Platform/GameWindow.cs`, `Engine/Core/FixedTimestepLoop.cs` | 1–2 | Partial (WinForms shell + 60 Hz loop done; DX12 host in Phase 2) |
| `world.rs` | Level loading, lighting, environment meshes, spawn/ground checks | `Engine/Resources/LevelGeometryLoader.cs`, `Engine/Scene/LevelData.cs`, `Engine/Rendering/Lighting/` | 1, 3–5 | Partial (Outpost 07 collision box loader done; meshes/lighting in Phases 3–5) |
| `nav.rs` | Static/vehicle collision, routes, line-of-sight, smoke | `Engine/Physics/CollisionWorld.cs`, `Engine/Navigation/NavigationGrid.cs` | 1, 8 | Partial (sliding, routes and lines of sight done; vehicles, ladders and smoke open) |
| `settings.rs` | Graphics, audio, difficulty, persisted settings | `Game/Configuration/`, `Config/*.json` | 1, 10 | Partial (Graphics/Input/Audio JSON + validation done; UI/persistence in Phase 10) |
| `probe.rs` | Automated verification, play scripts, frame captures | `Game/Diagnostics/StartupSelfCheck.cs`, `Tests/` | 1, 11 | Partial (`--check` + unit suite done; GPU capture harness in Phase 11) |
| `squeeze.rs` | BC1/BC5 texture compression & mipmap generation | `Engine/Resources/Textures/` | 3 | Done: BC1, BC3 and BC5 with mipmaps, packed at load |
| `places.rs` | Per-mission terrain heightmaps, roads, water, underground cuts | `Engine/Scene/`, `Game/World/` | 5 | Partial (Outpost 07 terrain, roads and mountains done; other places with their missions) |
| `moves.rs`, `rig.rs`, `grip.rs` | Mixamo clip playback, skeletal posing, two-bone IK, foot grounding | `Engine/Animation/`, `Game/Characters/Soldiers/` | 6 | Partial (all movement, aiming, flinching, recoil, reloading and deaths done; empty hands and faces open) |
| `game.rs`, `arms.rs`, `attach.rs` | Player locomotion, 8 weapons, recoil, attachments, grenades, melee | `Game/Characters/Player/`, `Game/Weapons/`, `Game/Combat/` | 1, 7 | Partial (walking, looking and the M4A1 with damage and effects done; seven guns, attachments, grenades, knife, sprint, crouch, jump, lean open) |
| `soldier.rs` | Enemy AI perception, cover, peeking, flanking, squad coordination | `Game/AI/` | 8 | Partial (senses, search, cover, flanks, turns, pinning and reloading done; towers, grenades, allies, other guns, dragging and shouts open) |
| `machines.rs` | Jeeps, trucks, helicopters, security cameras, charges | `Game/Vehicles/`, `Game/Interactions/` | 9 | Not started |
| `story.rs`, `story/farewell.rs`, `story/passage.rs` | 12-mission campaign, objectives, alarms, checkpoints, cutscenes | `Game/Missions/`, `Game/SaveSystem/`, `Assets/Data/Missions/` | 9–10 | Not started |
| `fx.rs`, `music.rs`, `radio.rs` | Spatial SFX clips, voice ducking, menu music, radio subtitles | `Engine/Audio/`, `Game/UI/HUD/` | 10 | Not started |
| `hud.rs`, `menus.rs`, `chart.rs` | HUD, menus, briefings, tactical maps, 9-slice frames | `Game/UI/` | 10 | Not started |
| `calibrate.rs`, `live.rs` | Grip/model calibration tool and live reload helper | `Editor/`, `Tools/live.ps1`, `Game/Platform/LiveRefresh.cs` | 6, 11 | Done for the M4A1 and the characters the game has |

## Notes

- The C# client (`Game/Content/`) and Rust client (`GameInRust/Dustline-Native/`) use independent content folders and never read or write each other's save files.
- Approved gameplay tuning rules from `GameInRust/CLAUDE.md` (such as soldier movement speeds, approved sounds/voices/music, branding, and credits) remain binding across the C# port.
