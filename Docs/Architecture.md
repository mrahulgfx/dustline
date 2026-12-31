# Dustline Engine Architecture

Dustline is a standalone C# / .NET 10 tactical first-person shooter for Windows built on a custom game engine targeting DirectX 12. It is designed to remain understandable, modular, and maintainable by a single developer.

## Hardware Target and Frame Budget

- **Reference GPU:** NVIDIA GeForce GTX 1650 (4 GB VRAM)
- **Target resolution and cadence:** 1920x1080 at 60 FPS (16.67 ms total frame budget)
- **Memory discipline:** Explicit `IDisposable` ownership for unmanaged graphics, audio, and GDI+ resources; asset caching; on-demand mission loading (never load all missions simultaneously); BC1/BC5/BC7 texture compression to preserve VRAM headroom.

## Layer Boundaries and Dependencies

```mermaid
flowchart TD
    Game["Game (Dustline.Game)"] --> Engine["Engine (Dustline.Engine)"]
    Game --> DX12["Engine.Graphics.DirectX12"]
    DX12 --> Engine
    Tests["Tests (Dustline.Tests)"] --> Engine
    Tests --> DX12
    Tests --> Game
    Config["Config/*.json"] -.-> Game
    Shaders["Shaders/*.hlsl"] -.-> DX12
    Content["Game/Content/* (future Assets/*)"] -.-> Game
```

### Hard Dependency Rules

1. **Engine is game-agnostic and UI-agnostic.** `Engine` targets `net10.0` (portable .NET) with zero references to `Game`, Windows Forms, or Dustline-specific gameplay concepts (weapons, missions, characters).
2. **Game depends on Engine, never the reverse.** `Game` composes engine building blocks (`FixedTimestepLoop`, `CollisionWorld`, `FirstPersonCamera`, `LevelGeometryLoader`, `JsonConfigurationLoader`) to implement Dustline gameplay.
3. **Simulation is independent of rendering and windowing.** `OutpostSession` and `PlayerController` advance purely from `MovementInputState` and fixed `deltaSeconds`, producing an immutable `RenderFrameState` snapshot.
4. **Rendering backend is replaceable.** Game selects the textured DX12 renderer or the diagnostic software renderer. OutpostAssets supplies model instances and shared material rules to the portable importer. The simulation uses independent collision boxes.
5. **Tests are isolated from production code.** `Tests` verifies engine and game behavior headlessly without adding test hooks or dependencies to production assemblies.

## Architectural Reference: OpenIGI

Dustline draws structural inspiration from OpenIGI's modular systems decomposition (clean separation between low-level engine services, world/collision representation, AI perception/navigation, mission state, and data-driven level/entity definitions) while implementing an original C# engine and original game systems with zero copied code or protected assets.

## Coordinate System and Units

- **Handedness:** Right-handed, Y-up.
- **Units:** Meters for world distances, seconds for time, radians for angles.
- **Horizontal plane (`Vector2`):** Stores `(X, Z)` on the ground plane (`Y = 0`).
- **Orientation (`PlanarOrientation`):** At `yaw = 0`, forward is `(0, 0, -1)` (`-Z`) and right is `(1, 0, 0)` (`+X`). Positive yaw turns clockwise when viewed from above (`+Y`), rotating from `-Z` toward `+X`:
  - `forward = (sin(yaw), -cos(yaw))`
  - `right = (cos(yaw), sin(yaw))`

## Fixed-Timestep Simulation

`Dustline.Engine.Core.FixedTimestepLoop` decouples simulation from display refresh rate:

- Simulation runs at a fixed **60 Hz** (`1.0 / 60.0` s per tick).
- Wall-clock deltas are clamped to **0.1 s** (`DefaultMaxFrameDeltaSeconds`) to prevent a spiral of death after pauses, window drags, or debugger breaks.
- Unconsumed sub-step time is exposed via `InterpolationAlpha` in `[0, 1)` for frame-rate-independent rendering interpolation.
- Window focus loss (`Deactivate`) resets held input and clears accumulated time.

## Camera and Rendering Boundary

`Dustline.Engine.Rendering.Cameras.FirstPersonCamera` is the single source of truth for camera math:

- Provides both planar near-plane clipping/projection (used by Phase 1 `SoftwarePreviewRenderer`) and right-handed `Matrix4x4` view/projection matrices (ready for Phase 2 DirectX 12).
- `RenderFrameState` passes an immutable camera + scene snapshot from `OutpostSession` to the active renderer so rendering never mutates simulation state.
- `Dustline.Engine.Rendering.IRenderer` (`Resize`, `Render`, `Dispose`) defines the minimal graphics-API-agnostic backend contract. `GameWindow` depends only on `IRenderer` (plus an optional surface-present callback for WinForms painting) and never instantiates concrete renderers. In Phase 2, `DirectX12Renderer` implements `IRenderer` and presents directly to the native window handle.

## Data-Driven Configuration

Runtime settings live in validated JSON files under `Config/` (`Graphics.json`, `Input.json`, `Audio.json`) loaded exclusively through `JsonConfigurationLoader`. Invalid files or out-of-range fields raise `ConfigurationValidationException` containing the exact file path, field name, and failure reason. Future gameplay data (weapons, characters, missions, vehicles, difficulty) will follow the same validated loader pattern under `Assets/Data/`.

## Related Documents

- [Rendering.md](Rendering.md) — Frame journey, coordinate/matrix conventions, HLSL bindings, and DX12 pipeline design.
- [ProjectStructure.md](ProjectStructure.md) — Current and planned folder layout.
- [CodingStandards.md](CodingStandards.md) — C# style, documentation, and engineering rules.
- [DevelopmentRoadmap.md](DevelopmentRoadmap.md) — Phased implementation plan (Phases 1–11).
- [Decisions/0001-custom-csharp-dx12-foundation.md](Decisions/0001-custom-csharp-dx12-foundation.md) — Rationale for custom C# / DirectX 12 architecture.
