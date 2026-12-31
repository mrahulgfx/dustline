# Dustline Development Roadmap

Each phase produces a working, verified build before moving to the next. No phase rewrites working systems without a concrete architectural requirement.

## Phase 1: Architecture and Code Organization — **Completed & Audited**

**Goal:** Establish a clean, modular, documented, testable C# / .NET 10 foundation preserving Outpost 07 preview functionality.

- Separated `Engine/` (`Core`, `Mathematics`, `Input`, `Physics`, `Rendering`, `Rendering/Cameras`, `Resources`, `Scene`) from `Game/` (`Configuration`, `Characters/Player`, `World`, `Rendering`, `Platform`, `Diagnostics`).
- Defined minimal `IRenderer` (`Resize`, `Render`, `Dispose`) backend boundary and decoupled `GameWindow` from `SoftwarePreviewRenderer`.
- Eliminated per-frame managed heap allocations in steady-state rendering and simulation ticks (0 bytes/frame and 0 bytes/tick verified by regression tests).
- Added shared `.editorconfig`, `Directory.Build.props`, and validated JSON configuration under `Config/`.
- Added zero-dependency automated test suite in `Tests/` (18 tests) and preserved `Dustline.dll --check`.
- Documented architecture, project structure, coding standards, asset pipeline, migration map, and ADRs in `Docs/`.

## Phase 2: DirectX 12 Graphics Foundation — **Completed & Verified**

**Goal:** Replace the temporary WinForms/GDI+ software preview with a DirectX 12 rendering backend while keeping simulation untouched.

- Approved and integrated `Vortice.Direct3D12`, `Vortice.DXGI`, and `Vortice.D3DCompiler` (`3.9.0`, MIT) in standalone project `Engine.Graphics.DirectX12/` (keeping `Engine/` portable and DirectX-free).
- Implemented modular DX12 backend (`Device`, `Commands`, `Resources`, `Pipeline`, `Presentation`, `Diagnostics`, `DirectX12SceneRenderer : IRenderer`) with high-performance discrete GPU selection (GTX 1650), 2 frames-in-flight fence sync, persistently mapped 256-byte CBV ring, static DEFAULT-heap VB/IB upload, `D32_Float` depth buffer, VSync/tearing presentation, GPU timestamp profiling, and DXGI VRAM reporting.
- Authored and compiled HLSL shaders (`Shaders/Common/FrameConstants.hlsli`, `Shaders/Geometry/SolidGeometry.hlsl`) and wired DX12 as primary renderer in `Game` with `--software` fallback preserved.
- Validated Milestones A–G with visual captures in `D:\Dustline-Pictures\Phase2-DX12\` and measured 1080p performance on the GTX 1650 (**0.17–0.20 ms** GPU time, **778.3 FPS** VSync OFF / **60.1 FPS** VSync ON, **0.0 B/frame** managed allocations, **58.3 MiB** dedicated VRAM).

## Phase 3: GLB Asset Loading and Textured Environments — **Textured preview verified, comparison captures pending**

**Goal:** Load textured 3D meshes and scene props from `.glb` files with caching and explicit GPU lifetime, reconstructing the textured Outpost 07 military compound.

- **Completed independent groundwork:**
  - Completed Milestone A audit and created [AssetInventory.md](AssetInventory.md).
  - Built and ran `Tools/AssetPipeline/Dustline.AssetPipeline.csproj`, importing 48 approved Outpost 07 runtime assets + `CREDITS.txt` into `Assets/` with `Assets/asset-manifest.json`.
  - Captured all 10 canonical 1080p Phase 2 baseline viewpoints to `D:\Dustline-Pictures\Phase3-AssetPipeline\before\`.
  - Implemented portable `TexturedVertex` (64 B), `TextureColorSpace` / `SemanticTextureColorSpace`, `MipChainGenerator` + neutral fallbacks (white AO = `1.0`), `SurfaceMaterialDefinition`, `DustlineMaterialCatalog`, `LoadedModelAsset` (with `LOD0..2` selection & world AABB), `AssetCache<T>`, `ViewFrustum`, and `PropPlacement`/`SignPlacement` parsing in `LevelGeometryLoader`.
  - Authored and compile-verified `Shaders/Materials/TexturedEnvironment.hlsl` (`vs_5_0`/`ps_5_0`).
- DirectX 12 now draws the actual compound, terrain, signs and repeated models. Both startup checks and all 34 tests passed. See [Rendering](Rendering.md).
- Remaining work includes matching the ten baseline camera poses for saved comparisons and auditing placement alignment. Textures are block-compressed at load since Phase 6. See [Rendering](Rendering.md).
## Phase 4: PBR Materials and Lighting — static Outpost preview verified

**Goal:** Physically based metallic-roughness shading with shadows within the 16.67 ms GTX 1650 budget.

- Implemented GGX metallic-roughness shading, normal maps and packed ORM.
- Verified static directional shadows, hemispheric ambient light, haze and sRGB output. See [Rendering](Rendering.md). Moving casters need a dynamic pass when characters and vehicles animate.

## Phase 5: Terrain and Environment Rendering — verified for Outpost 07

**Goal:** Support multi-biome outdoor/indoor tactical environments.

- Terrain height and mountain collision in `Engine/Physics/`, roads, a mountain pass, procedural sky and haze, weathering, lit rooms, grass wind and distance budgets. See [Rendering](Rendering.md).
- Other biomes and underground zones come with the missions that need them.

## Phase 6: Character Animation and IK

**Goal:** Skinned character rendering, state-driven clip blending, and procedural hand/foot grounding.

- **Done:** skinned GLB loading, GPU skinning with three detail levels, idle and walk clips blended by speed, foot grounding, two-bone arm IK to the rifle's grips, finger poses, moving shadows, a patrolling guard and Kestrel.
- **Done:** aiming up and down, run, crouch and creep in eight directions, steps on the spot, head tracking, six deaths.
- **Open:** face and jaw with the voices of Phase 10, empty hands and reaching with the scenes of Phase 9, the rest of the cast with their missions.

- Implement skeletal hierarchy, skinning palette uploads, clip sampling/blending in `Engine/Animation/`.
- Add two-bone arm IK (socket-driven weapon grips), foot grounding without sliding, and facial/jaw speech animation.

## Phase 7: FPS Weapons and Combat

**Goal:** Data-driven tactical gunplay with shared firing and damage systems.

- **Done:** the first-person M4A1 from validated data: arms, sway, step bob, aiming, recoil, both reloads, spread, hits on drawn geometry and soldiers, damage and deaths, muzzle flash, tracers, dust, sparks, bullet holes and brass.
- **Open:** the other seven guns and switching, attachments, grenades, the knife, takedowns, leaning, sprinting and crouching. Weapon sounds follow in Phase 10.

- Define validated `Assets/Data/Weapons/*.json` schemas (damage, fire rate, recoil curves, magazine capacity, reload timing, accuracy, attachments, audio/model references).
- Implement shared weapon controller, ballistics/hit detection, leaning, aiming down sights, attachments, grenades, and quick melee.

## Phase 8: Enemy AI and Stealth

**Goal:** Credible tactical enemy squads and stealth detection.

- **Done:** `Game/AI/` and `Engine/Navigation/`: seeing, hearing shots, calling others, finding the fallen, searching and giving up, routes, cover, peeking, flanking, pinning, falling back, reloading; the player's wounds, death and starting over; full screen.
- **Open:** shade and smoke, footsteps and lures, grenades, tower guards and the alarm, allies, silent takedowns, dragging bodies.

### Movement follow-up

Standing characters straighten through the spine and hips while foot planting limits leg extension. Level aim keeps the gaze horizontal. Lowering the rifle returns the feet to a narrower stagger and removes the sideways head tilt. The rifle rides lower during patrol. Matched DirectX 12 captures are in D:\workspace\StanceComparison (Stance.png and six full-frame pairs). The shared M4A1 grip has revised right ring and little finger angles.

The player runs at 6.2 m/s, 4.9 sideways and backwards, and gets there and stops within a fifth of a second. Shift walks at 2.7 m/s, the pace behind the sights. Hold C to crouch at 1.6 m/s, or press it while running forward for a 0.6-second slide. Standing requires headroom. Crouch speed and slide duration are adjustable in Config/Input.json.

The run is modelled on measurements of an older tactical shooter: 2.86 steps a second, in every second one a dip to 80 percent of the speed; the head 5 cm down and up, lowest 0.11 s after the foot lands; the gun swinging 90 pixels wide at 1080p once in 0.96 s, slower than the feet. `PlayerController.Stride` is the one clock for all of it. `Tests/Engine/RunTests.cs` holds the figures.

The shot, modelled on the same game: only 30 percent of the climb settles by itself, the player brings down the rest. The flame of a pistol fills about a quarter of the picture's width, that of an automatic gun less. A hit shoves the player about 14 cm away from the shooter and jolts the view by up to three degrees, but leaves the aim alone. `Tests/Engine/ShotTests.cs` holds the figures.

A guard who survives a hit reels for two seconds: thrown along by the shot, doubled over with giving knees, a few steps away at no more than 1.1 m/s, and up again. Nobody aims, fires or loads meanwhile. The rig bends the recorded stance (`SoldierRig.Reel`); there is no recorded reaction in the movement pack. A near miss still only makes them duck.

Guards stand where they can be seen: the mean colour difference between a guard and what is behind them, over up to nine places the player can come from, is 40 to 53 of 255 outside. The two inside houses had 18 and 19 and now stand before the open back door, with 52 and 36.

### Character movement review

- The rig supports a rifle or empty hands. A non-hostile character entry may set `"unarmed": true`. Existing level files have not changed. No weapon or magazine mesh is submitted in this mode.
- Compare both models under Characters in the editor. Choose Equipment, then Does. Patrols uses 1.05 m/s, walks previews 1.8 m/s, and runs uses 3.1 m/s. Hand swing follows the recorded stride phase. Flinch and fall use the same game paths in both modes.
- Soldier and editor tests cover run gaze, unarmed stance transitions, foot slip, wrist and fingertip clearance, model visibility and allocations. The clearance checks use bones and do not certify collision-free cloth or exact skin contact.

## Phase 9: Mission and Interaction Systems

**Goal:** Data-driven campaign missions, vehicles, security systems, and interactive terminals.

- Define validated `Assets/Data/Missions/*.json` schemas (spawns, objectives, patrols, cameras, alarms, doors/gates, extraction conditions).
- Implement interactive objects (computers/terminals, charges, pickups, body dragging) and vehicles (jeeps, trucks, helicopters).

## Phase 10: Audio, UI, and Save Systems

**Goal:** Complete presentation layer and player persistence.

- Implement spatial audio playback with clip caching, distance attenuation, and radio-voice ducking (`Engine/Audio/`).
- Implement tactical HUD, briefings, menus, and settings UI (`Game/UI/`), respecting approved branding and credits.
- Implement versioned save/checkpoint/loadout persistence (`Game/SaveSystem/`) with automated compatibility tests.

## Phase 11: Optimization and Packaging

**Goal:** Verified 1080p @ 60 FPS release build on GTX 1650 (4 GB VRAM).

- GPU/CPU frame profiling, frustum culling and LOD verification, VRAM peak audit (< 3.2 GiB headroom).
- Automated visual/playthrough verification harness and self-contained Windows release packaging.

## Guns of our own, 31 December 2026

The owner chose five guns and their names: LANNER (carbine, `m4a1`), MERLIN (pistol, `p226`), SHIKRA (quiet submachine gun, `mp5`), ALTAI (scoped rifle, `m110`), BUZZARD (shotgun, `m1014`). `ak`, `eagle` and `m249` left the rack; their files stay, and a name in `rack.json` brings one back. The credits keep the real names, as their licences ask. A web search found no guns with the new names. That is no legal check.

`climb` is now only the kick, and the new `stray` says how far shots go astray, so a gun can kick harder without missing more. The pistol kicks 1.4 degrees and keeps 1.0, as measured in Project IGI (was 0.7). The scoped rifle went from 2.2 to 3.2 and the shotgun from 2.6 to 3.2 by judgement, not by measurement.

Soldiers at ease let the rifle hang from the right shoulder across the chest, muzzle 34 degrees down, instead of holding it at the waist. It turns with the chest, or the hands lose it. Behind the sights the stock lies 14 cm before the shoulder joint (was 18.5), the neck bends until the cheek is on it, and the gaze stays level. The fingers of the pistol hand were fitted to the measured grip: before, they lay beside it. Pictures and backup: `D:/Dustline-Pictures/Guns`.
