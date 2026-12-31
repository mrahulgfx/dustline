# Dustline Project Structure

Directories and projects are created only when they hold real code or assets. Do not create empty placeholder folders or speculative stub classes ahead of the phase that needs them.

## Solution Layout

```text
Dustline.slnx                   Solution file (Engine, Game, Tests)
Directory.Build.props           Shared MSBuild settings (nullable, C# latest, deterministic)
.editorconfig                   Solution-wide formatting and naming rules
Dustline.bat                    Windows launcher (builds and runs Game in Release)
README.md                       Build, run, and verification guide
AGENTS.md                       Permanent rules for AI coding agents
CLAUDE.md                       Concise current development handoff

Config/                         Validated runtime JSON settings (copied to Game output)
  Graphics.json                 Window size, target FPS, VSync, horizontal focal scale
  Input.json                    Mouse sensitivity and keyboard turn speed
  Audio.json                    Master, effects, voice, and music volume defaults

Engine/                         Portable .NET 10 engine library (Dustline.Engine.*)
  Engine.csproj
  Core/
    FixedTimestepLoop.cs        60 Hz fixed-timestep accumulator and spike clamping
    JsonConfigurationLoader.cs  Single validated JSON config loader
    ConfigurationValidationException.cs
  Animation/
    Skeleton.cs                 Node tree, rest pose and skin joints; writes joint matrices
    BoneTransform.cs            Place, turn and scale of a bone
    LimbSolver.cs               Two-bone reach and rotation helpers
  Mathematics/
    PlanarOrientation.cs        Right-handed Y-up planar forward/right basis math
  Graphics/
    Abstractions/
      RendererBackendKind.cs    DirectX12 vs SoftwareFallback backend selector
      GraphicsCapabilities.cs   Adapter name, VRAM, feature level, tearing, debug layer flags
      RenderStatistics.cs       Honest per-frame CPU/GPU/draw-call/VRAM telemetry
    Resources/
      GeometryVertex.cs         48-byte interleaved vertex layout matching HLSL VSInput
      IndexedMeshData.cs        Immutable validated CPU indexed triangle mesh
      SceneFrameConstants.cs    256-byte row-major CBV layout matching FrameConstants.hlsli
  Navigation/
    NavigationGrid.cs           Where people can walk, and routes between places
  Input/
    MovementInputState.cs       Platform-agnostic movement and turn input sample
  Physics/
    AxisAlignedBox.cs           Immutable 3D AABB collision volume
    CollisionWorld.cs           Boxes, ground slope, mountains and bounds: sliding collision resolver
    TerrainSurface.cs           Height lookup over rendered triangles
    RaycastScene.cs             First triangle along a ray
    Capsule.cs                  Rounded rods for bodies and limbs
  Rendering/
    IRenderer.cs                Minimal graphics-API-agnostic renderer boundary (Resize, Render, Dispose)
    EffectSprite.cs             A flat procedural picture in the world
    DynamicModel.cs             A moving rigid or skinned model for the renderer
    RenderFrameState.cs         Immutable backend-agnostic frame render snapshot
    Cameras/
      FirstPersonCamera.cs      Unified camera projection, clipping, and view/proj matrices
    Geometry/
      MeshBuilder.cs            Builds validation meshes and solid 3D Outpost 07 geometry
  Resources/
    LevelGeometryLoader.cs      Validated text level geometry parser (outpost.txt)
  Scene/
    LevelData.cs                Immutable loaded level collision and record metadata
    LevelEnvironment.cs         Validated environment.json: sun, haze, roads, rooms, extra props

Engine.Graphics.DirectX12/      DirectX 12 Windows backend (Vortice.Direct3D12/DXGI/D3DCompiler 3.9.0)
  Engine.Graphics.DirectX12.csproj
  DirectX12SceneRenderer.cs     Thin IRenderer coordinator for DX12 frames
  Device/
    DirectX12DeviceContext.cs   DXGI factory, high-performance GPU selection, D3D12 device, VRAM query
  Commands/
    CommandSubmissionContext.cs Graphics queue, per-frame allocators, command list, fence sync
  Resources/
    DescriptorHeapAllocator.cs  RTV/DSV descriptor heap wrapper
    DepthStencilBuffer.cs       D32_Float depth texture and DSV
    GpuMeshBuffer.cs            DEFAULT-heap static VB/IB uploader with staging cleanup
    FrameConstantBufferRing.cs  Persistently mapped 256-byte-aligned per-frame CBV ring
    CapturedFrameData.cs        CPU-readable RGBA8 capture payload
    BackbufferReadback.cs       On-demand 256-byte-aligned backbuffer GPU-to-CPU readback
  Pipeline/
    ShaderCompiler.cs           D3DCompiler HLSL loader with local #include resolution
    SolidGeometryPipeline.cs    Root signature (root CBV b0) and solid lit geometry PSO
  Presentation/
    SwapChainPresenter.cs       FlipDiscard DXGI swap chain, RTVs, resize, VSync/tearing Present, wait for the next frame
  Diagnostics/
    GpuTimestampProfiler.cs     D3D12 GPU timestamp query profiler
    FrameMetricsTracker.cs      Zero-alloc rolling CPU/GPU/median/1%-low FPS tracker

Game/                           Windows client executable (Dustline.Game.*, assembly Dustline)
  Game.csproj
  Program.cs                    Application entry point and --check dispatch
  Characters/
    Player/
      PlayerMovementSettings.cs Gameplay locomotion & collision tuning constants
      PlayerController.cs       First-person movement controller
    Hands/
      HandShape.cs              Palm and finger bends shared by soldiers and the player
      HandHold.cs, FingerAngles.cs
    Soldiers/
      Soldier.cs                Stands or patrols, hands its matrices to the renderer
      SoldierMotion.cs          What a soldier does in one step, and the kinds of death
      SoldierMovement.cs        Chooses and mixes the recordings that fit the motion
      SoldierFeet.cs            Keeps feet planted and steps them round
      SoldierRig.cs             Poses the skeleton: waist, head, legs, rifle, hands, falls
      SoldierHand.cs            Palm frame and finger bends
      SoldierPose.cs            One recorded pose
      SoldierPoseMix.cs         Weighted sum of poses
      MovementClips.cs          Reads soldier_moves.bin
      SoldierPlacement.cs       characters.json schema
      WeaponGrip.cs             Finger angles schema
  Weapons/
    WeaponDefinition.cs         Schema of Assets/Data/Weapons/*.json
    PlayerWeapon.cs             Trigger, ammunition, reloading, spread, recoil
    WeaponPose.cs               Where the gun is in the player's view
    ReloadMotion.cs             What gun, magazine and hand do in a reload
    FirstPersonArm.cs           Bends one of the player's arms
    FirstPersonWeapon.cs        Gun and arms as matrices for the renderer
  AI/
    Guard.cs                    What one guard sees, hears and searches
    GuardFight.cs               Cover, bursts, pinning, falling back, reloading
    CoverFinder.cs              Places beside boxes to hide and shoot from
    GuardSquad.cs               Calls, turns, bullets and room between soldiers
    RouteFollower.cs            The way somebody is on
  Combat/
    PlayerCombat.cs             Joins gun, view, shots, damage and effects
    ShotTargets.cs              What bullets can meet
    CombatEffects.cs            Flashes, smoke, sparks, tracers, holes, crosshair
    ShellCasings.cs             Spent brass
  Configuration/
    GraphicsConfig.cs           Graphics.json schema and validator
    InputConfig.cs              Input.json schema and validator
    AudioConfig.cs              Audio.json schema and validator
    GameConfiguration.cs        Aggregated strict/fallback config loader
  World/
    BetweenSteps.cs             Blends the last two simulation steps for an even picture
    OutpostSession.cs           Active level simulation coordinator
    OutpostAssets.cs            Groups static model instances
    OutpostCharacters.cs        Loads the soldiers and their models
    EnvironmentMeshBuilder.cs   Terrain and signs
    MountainRingBuilder.cs      Fits the ridges around the compound and cuts the pass
    DustlineMaterialCatalog.cs  Shared architectural finishes
  Rendering/
    SoftwarePreviewRenderer.cs  Temporary disposable GDI+ preview (replaced in Phase 2)
  Platform/
    WinFormsInputCollector.cs   WinForms key/mouse collector -> MovementInputState
    RawMouse.cs                 The hand's own movement of the mouse, without Windows' pointer acceleration
    GameWindow.cs               Thin WinForms window and frame timer shell
  Diagnostics/
    StartupSelfCheck.cs         End-to-end --check runtime verification



Tests/                          Zero-dependency automated test suite (Dustline.Tests)
  Dustline.Tests.csproj
  Program.cs
  TestRunner.cs
  Engine/
    FixedTimestepLoopTests.cs
    CollisionAndMovementTests.cs
    RunTests.cs                 What the player sees of their own run
    CameraMathTests.cs
    AssetAndConfigTests.cs
  Rendering/
    ResourceDisposalTests.cs

Docs/                           Authoritative project documentation
  Architecture.md
  ProjectStructure.md
  CodingStandards.md
  AssetPipeline.md
  DevelopmentRoadmap.md
  Migration.md
  Decisions/
    0001-custom-csharp-dx12-foundation.md
    0002-phase1-architecture-and-boundaries.md

Shaders/                        HLSL shaders (SM 5.0+, verified via d3dcompiler_47.dll)
  Common/
    FrameConstants.hlsli        256-byte row-major CBV, directional lighting, and fog helpers
    Atmosphere.hlsli            Sky and haze radiance
    Display.hlsli               Tone mapping and sRGB for the swap chain
    Noise.hlsli                 Value noise for breaking up tiled surfaces
  Geometry/
    SolidGeometry.hlsl          Solid 3D geometry vertex and pixel shaders
Editor/                         Editor for hands, guns and characters (Dustline Editor.bat)
Tools/                          Future build/asset verification utilities
GameInRust/                     READ-ONLY preserved Rust/Bevy game (do not modify)
```

## Planned Future Structure (Created On Demand)

As Phases 2–11 are implemented, new modules go into these planned directories:

- **Engine/**
  - `Graphics/DirectX12/` — Device, command queues, swap chain, descriptor heaps, fence sync (Phase 2)
  - `Graphics/Buffers/`, `Graphics/Materials/`, `Graphics/Textures/` — GPU buffers, PBR material descriptors, BC1/BC5/BC7 texture uploads (Phases 2–4)
  - `Rendering/Lighting/`, `Rendering/Shadows/`, `Rendering/PostProcessing/` — Sun/point lighting, cascaded/spot shadow maps, tonemapping (Phases 4–5)
  - `Animation/` — Skeletons, clip blending, two-bone arm/foot IK (Phase 6)
  - `Audio/` — Spatial audio mixer, clip caching, voice ducking (Phase 10)
  - `Platform/`, `Diagnostics/` — Native Win32 window/input host, GPU frame timers, VRAM budget diagnostics (Phases 2, 11)
- **Game/**
  - `Characters/Enemies/`, `Characters/NPCs/` — Enemy soldiers, allies, story cast (Phases 6, 8, 9)
  - `Weapons/`, `Combat/`, `Inventory/` — Shared data-driven weapon firing, recoil, attachments, damage calculation (Phase 7)
  - `AI/Perception/`, `AI/Navigation/`, `AI/Behaviour/` — Vision/hearing, cover/patrol navigation, squad tactics, stealth (Phase 8)
  - `Missions/`, `Vehicles/`, `Interactions/` — Story objectives, terminals, alarms, jeeps/helicopters (Phase 9)
  - `UI/HUD/`, `UI/Menus/`, `UI/Components/` — Tactical HUD, menus, briefings (Phase 10)
  - `SaveSystem/` — Versioned campaign progress, checkpoints, loadouts (Phase 10)
- **Assets/** (runtime-ready assets, kept strictly separate from source art)
  - `Models/`, `Textures/`, `Materials/`, `Animations/`, `Audio/`, `Maps/`, `Fonts/`, `UI/`
  - `Data/Weapons/`, `Data/Characters/`, `Data/Missions/`, `Data/Vehicles/`, `Data/Difficulty/`
- **Art/** (source artwork, never shipped directly in release builds)
  - `Blender/`, `Source/`, `Exporters/`

## External Directories (Outside This Workspace)

- `D:\Dustline-Pictures\<task>` — Backups, screenshots, render comparisons, and temporary logs. Never place these inside `D:\Code\Shooting Game`.
- `D:\workspace\Dustline-20261231\legacy` — Archived JavaScript reference and historical documents.

Runtime content lives in Assets/Maps/Outpost07, Assets/Models and Assets/Textures. Engine.Graphics.DirectX12/Resources/TexturedScene.cs manages GPU scene lifetime. See AssetPipeline.md.
