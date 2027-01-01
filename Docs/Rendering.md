# Dustline Rendering Pipeline

This document describes how a frame travels from Dustline's fixed-timestep simulation to pixels on screen, along with coordinate conventions, matrix layout, constant-buffer alignment, and HLSL shader bindings.

> **Status:** Phase 5 textured DirectX 12 backend (`Engine.Graphics.DirectX12/`) is active and verified on the NVIDIA GeForce GTX 1650 (Feature Level `12_1`). `SoftwarePreviewRenderer` remains available via `--software` or automatic fallback.

## Frame Journey (Simulation -> GPU -> Screen)

```mermaid
flowchart LR
    Sim["OutpostSession (60 Hz fixed step)"] -->|"BuildRenderFrame()"| Snap["RenderFrameState (Camera + Boxes)"]
    Snap -->|"IRenderer.Render()"| Backend["Active IRenderer Backend"]
    Backend -->|"Textured scene"| DX12["Engine.Graphics.DirectX12"]
    Backend -->|"Fallback"| SW["SoftwarePreviewRenderer (GDI+)"]
    DX12 -->|"Upload CBV + Record CommandList"| Queue["DirectX 12 Graphics Queue"]
    Queue -->|"Present (VSync / Tearing)"| Screen["DXGI Swap Chain Backbuffer"]
```

1. **Simulation step (`Game/World/OutpostSession`):** `FixedTimestepLoop` advances `PlayerController` against `CollisionWorld` at 60 Hz using `MovementInputState`, completely independent of any graphics API.
2. **Immutable render snapshot (`Engine/Rendering/RenderFrameState`):** Captures `FirstPersonCamera` (world position, eye height, yaw, focal scale, near/far planes) and level geometry references.
3. **Renderer dispatch (`Engine/Rendering/IRenderer`):** The host window forwards viewport resizes via `Resize(width, height)` and frame draws via `Render(in RenderFrameState)`.
4. **DirectX 12 frame execution (`Engine.Graphics.DirectX12/`):**
   - `DirectX12SceneRenderer` coordinates `DirectX12DeviceContext`, `CommandSubmissionContext` (2 frames-in-flight), `SwapChainPresenter`, `DepthStencilBuffer`, `SolidGeometryPipeline`, `FrameConstantBufferRing`, `GpuMeshBuffer`, and `GpuTimestampProfiler`.
   - Wait on the frame-in-flight fence only if the oldest in-flight slot is still executing on the GPU (avoiding full CPU/GPU stalls every frame).
   - Reset the current frame's `ID3D12CommandAllocator` and `ID3D12GraphicsCommandList`.
   - Write `SceneFrameConstants` (256 bytes) into the current frame slot of the persistently mapped `FrameConstantBufferRing` (0 managed bytes/frame).
   - Transition the current swap-chain backbuffer from `PRESENT` to `RENDER_TARGET` via a `D3D12_RESOURCE_BARRIER` (ensuring the presentation engine has finished reading before rasterization writes).
   - Bind the root signature, PSO, viewport, scissor rect, render target view (RTV), and depth-stencil view (DSV); clear color and depth (`1.0f`).
   - Bind the frame CBV and draw the visible instances of each model part. The original solid mesh path remains for diagnostics.
   - Transition the backbuffer from `RENDER_TARGET` back to `PRESENT` so the DXGI flip-model swap chain can scan it out safely.
   - Close and execute the command list on the graphics command queue, call `SwapChain.Present`, and signal the frame fence.
   - With VSync, wait until the screen has taken the frame (`SwapChainPresenter.WaitForNextFrame`). Input for the next frame is read after that, never before.

## Delay from input to screen

A swap chain keeps up to three finished frames waiting for the screen. Each shows input that is one refresh older. `MaximumFrameLatency = 1` and its wait handle keep that queue empty. Without VSync nothing queues up, so nothing waits.

31 December 2026, GTX 1650, 60 Hz, window of 1152x648 that never had the focus, times from DXGI's frame statistics:

| | Before | After |
|---|---:|---:|
| From reading input to the screen, median | 49.2 ms | 16.5 ms |
| Longest frame while turning / in a wave fight, VSync on | 19.7 ms / not measured | 21.5 ms / 17.3 ms |
| Wave fight, VSync off, median / 1% low | 455 / 271 FPS | 489 / 277 FPS |

The price: one frame that takes longer than a refresh is seen at once, where three waiting frames used to hide it. Not measured: a fight at 1080p over the whole screen, and the time from a key to light with a camera.

## Drawing between steps

The simulation runs at 60 steps a second, the screen at its own rate: 60.02 Hz here. About every 53 s the two drift past each other, and then a frame shows no step or two. `Game/World/BetweenSteps.cs` blends the last two steps by the time that has passed, for the camera, the gun, soldiers and casings. What hangs before the eye is blended as seen from the eye. The turn of the mouse is never blended: every frame adds what the hand has moved since the step. Smoke and tracers still move in whole steps.

31 December 2026, same setup, scripted strafe that begins where screen and steps drift past each other:

| | Before | After |
|---|---:|---:|
| Frames that repeated / doubled a step, wall contact left out | 7 / 7 of 609 | 0 / 0 of 620 |
| Shortest / longest way in one frame at 4 m/s | 0 / 133 mm | 63 / 70 mm |
| Wave fight: simulation and frame snapshot, median / 99th percentile | 0.16 / 0.74 ms | 0.18 / 0.63 ms |
| From reading the mouse to the screen, median | 16.6 ms | 16.6 ms |

The price: walking, recoil and soldiers are seen up to one step (17 ms) later than before. Shots still meet what the last step holds.

## Coordinate, Winding, and Clip-Space Conventions

- **World space:** Right-handed, Y-up, units in **meters** (`+X` right, `+Y` up, `-Z` forward at `yaw = 0`).
- **Front-face winding:** Counter-clockwise (`FrontCounterClockwise = TRUE` in DirectX 12 rasterizer state). Every mesh emitted by `MeshBuilder` satisfies `(v1 - v0) × (v2 - v0) · normal > 0`.
- **Clip-space depth:** DirectX `[0, 1]` (`0.0` at `NearPlaneMeters`, `1.0` at `FarPlaneMeters`). `FirstPersonCamera.CreateProjectionMatrix` uses `Matrix4x4.CreatePerspectiveFieldOfView`, which outputs right-handed DirectX `[0, 1]` depth directly.

## Matrix Order and Constant-Buffer Alignment

- **Row-major throughout:** `System.Numerics.Matrix4x4` stores rows consecutively and multiplies row vectors (`v * World * View * Projection`). `Shaders/Common/FrameConstants.hlsli` declares explicit `row_major float4x4` matrices and multiplies with `mul(float4(pos, 1.0), World)` and `mul(worldPos, ViewProjection)`. No CPU matrix transposition is required.
- **256-byte CBV alignment:** `SceneFrameConstants` is explicitly padded to **256 bytes** (`D3D12_CONSTANT_BUFFER_DATA_PLACEMENT_ALIGNMENT`) so each frame-in-flight slot sits at an exact 256-byte offset in a single upload buffer.

## Vertex Layout and Shader Bindings

| Semantic | Format | Byte Offset | C# Field (`GeometryVertex`) |
|---|---|---:|---|
| `POSITION` | `R32G32B32_FLOAT` | 0 | `Vector3 Position` (world meters) |
| `NORMAL` | `R32G32B32_FLOAT` | 12 | `Vector3 Normal` (unit outward normal) |
| `TEXCOORD0` | `R32G32_FLOAT` | 24 | `Vector2 TexCoord` |
| `COLOR0` | `R32G32B32A32_FLOAT` | 32 | `Vector4 Color` (RGBA `[0, 1]`) |

- **Vertex stride:** 48 bytes (`GeometryVertex.SizeInBytes`).
- **Root binding `b0`:** `cbuffer FrameConstants` (`SceneFrameConstants`, 256 bytes) bound to both `VSMain` and `PSMain` in `Shaders/Geometry/SolidGeometry.hlsl`.
- **Shader compilation:** `vs_5_0` and `ps_5_0` via Windows' built-in `d3dcompiler_47.dll` (and compatible with DXC for future Shader Model 6.x upgrades).

## GTX 1650 (4 GB VRAM) Discipline

- Explicitly prefer discrete high-performance adapters via DXGI (`DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE`) so dual-GPU systems select the GTX 1650 over integrated graphics.
- Keep D3D12 debug validation optional (probe `d3d12sdklayers.dll` gracefully when Windows Graphics Tools are not installed).
- Flush the GPU fence before releasing swap-chain buffers on resize or shutting down the device.

## Textured scene

Game/World/OutpostAssets resolves one GLB per prop type. TexturedScene uploads all parts in one command submission and releases staging buffers after the fence. Each visible placement contributes one row-major matrix to the current frame slot. All primitives of its chosen LOD share the same range. The camera frustum rejects off-screen bounds.

TexturedEnvironment.hlsl uses b0 for frame data, b1 for material factors, b2 for the instance offset, b3 for indoor lamps, t0–t3 for base colour, normal, ORM and emissive maps, t4 and t7 for the paving layer and its normals, t5 for sun depth, t6 for world transforms and s0 for anisotropic sampling. RGB colour textures are sampled as sRGB, data textures as linear. The current opaque pass supports alpha cutouts but does not sort translucent surfaces.

31 December 2026, GTX 1650, stationary spawn, 1920×1080, VSync off, 245 render calls in a hidden Windows host. Median 433 FPS, 1% low 186 FPS. Last sampled frame 0.91 ms CPU and 1.40 ms GPU, 99 draws, 520,079 triangles, zero managed bytes in the renderer, 423.5 MiB dedicated video memory reported. Scene upload including decode took 4.08 s. 180 primitive buffers across LODs, 93 cached textures, no missing texture warnings. This measures a static camera without combat or AI.

## Phase 4 lighting

The fixed sun uses a 4096-square D32 shadow map. On scene load, TexturedScene renders the highest-detail static meshes into the light volume using their alpha masks. The immediate submission fence protects the temporary frame buffer and the first instance slot. The depth resource then stays shader-readable until scene disposal. Rebuild the scene after changing the sun or static transforms. The camera can move freely. A moving actor will need a separate depth update.

SceneFrameConstants uses the final 64 bytes of b0 for the row-major orthographic sun matrix. The depth-only pipeline uses that same projection as its view-projection. The normal camera pass reads t5 through s1 with nine bilinear depth comparisons. A normal offset reduces self-shadowing. Shadows fade near the boundary of the 144 m light volume.

TexturedEnvironment.hlsl combines direct GGX/Smith/Schlick shading with an approximate sky and ground hemisphere. Material AO affects indirect light. A material with only an emission factor uses white as its multiplier. A missing named emission map still falls back to black. Luminance-based shadow lift, distance haze, a filmic shoulder and sRGB encoding finish the frame.

31 December 2026. GTX 1650, stationary spawn, hidden 1080p host, VSync off, 245 frames, final 240 GPU timings. Median GPU 1.94 ms, p95 3.54 ms, 375 median FPS and 210 FPS 1% low. Latest frame reported 487.8 MiB dedicated memory, 99 draws, 520,079 triangles and zero managed renderer allocations. Static map generation is included in the 4.0 s load, outside these frame timings. No AI or combat was active.

## Phase 5 environment

**Atmosphere.** `Shaders/Common/Atmosphere.hlsli` computes single scattering with exponential optical depth for clean air and dust. The sky pass draws a cube on the far plane after the scene, so covered pixels cost nothing. Haze uses the same function low on the horizon in the view direction, which leaves no seam. `sunElevationDegrees` drives sun colour, sky, haze and ambient strength together. The sun is fixed after loading because the shadow map is baked for it.

**Road.** The terrain mesh carries the distance to the nearest road edge in vertex alpha. The pixel shader breaks that edge up with value noise and layers paving, ruts, drifts and a gravel shoulder. Distance interpolates well over the 1.6 m terrain grid, where a coverage mask blurred.

**Weathering.** Concrete, metal, wood and mountains get broad stains, rain streaks and sand banked against their foot. The strength is `Weathering` in `DustlineMaterialCatalog`.

**Rooms.** Each ceiling lamp lights only points inside its room's box, so nothing leaks through walls without a shadow map. Inside a room the lamps' bounce replaces the sky's ambient light. At most 16 lamps.

**Distance budgets.** `ModelInstances.MaxDistanceMeters` drops grass beyond 60 m and shrubs beyond 110 m. Grass sways in the vertex shader; its baked shadow does not.

GTX 1650, 1920x1080, VSync off, 600 frames per view after 100 warm-up frames:

| View | Median FPS | 1% low | GPU median | GPU p95 | Draws | Triangles |
|---|---:|---:|---:|---:|---:|---:|
| Spawn, before | 345 | 178 | 2.07 ms | 3.78 ms | 99 | 520,079 |
| Spawn, after | 297 | 158 | 3.27 ms | 5.38 ms | 100 | 490,029 |
| Overlook, before | 321 | 188 | 3.06 ms | 4.15 ms | 83 | 454,837 |
| Overlook, after | 211 | 128 | 4.53 ms | 6.87 ms | 84 | 434,399 |

The "before" rows used 1,200 frames. Dedicated memory went from 509 to 531 MiB, scene load stayed at 4.2 to 4.4 s, and the renderer allocates nothing per frame. A ground height query takes about 57 ns.

## Moving models

`RenderFrameState.DynamicModels` lists what moves: a model index and either one world matrix (rigid) or one matrix per joint (skinned). Joint matrices already include the world transform. `MovingModels` copies them into a per-frame ring, which the vertex shader reads through the same t6 buffer as static instances. `VSSkinned` takes joints and weights from a second vertex stream.

Moving casters have their own shadow map: 2048 square, 48 m wide, centred on the eye and snapped to whole texels so that edges do not shimmer. It is drawn before the main pass and bound at t8, its projection at b4. The pixel shader takes the darker of the baked and the moving map. Beyond 24 m from the eye moving models cast no shadow.

Two soldiers with rifles cost about 0.8 ms of GPU time at the spawn view (3.27 to 4.06 ms) and 361 MiB of memory (531 to 892 MiB) before textures were compressed.

## Texture compression

`BlockCompressor` runs between decoding and upload, on all processor cores. A normal map becomes BC5 and keeps only X and Y, so every shader has to work out Z itself. A colour texture becomes BC1, or BC3 if any pixel is see-through. ORM maps become BC1. Pictures under 256 pixels, or whose size is not a multiple of four, stay RGBA8.

GTX 1650, 1920x1080, VSync off, 600 frames per view, with both soldiers:

| | RGBA8 | Compressed |
|---|---:|---:|
| Dedicated memory | 892 MiB | 296 MiB |
| Spawn, median / 1% low | 243 / 139 FPS | 265 / 174 FPS |
| Spawn, GPU median | 4.06 ms | 3.63 ms |
| Overlook, median / 1% low | 208 / 101 FPS | 212 / 140 FPS |
| Scene load | 4.0 to 5.0 s | 4.9 to 5.4 s |

29 matched views differ by 0.7 to 2.7 of 255 on average, including JPEG noise and moving grass, with no shift in brightness. The visible trace is faint colour speckle in very dark leather under magnification, a limit of BC1's 565 end points. BC7 would remove it at twice the memory of BC1. If load time becomes a problem, store the packed blocks on disk.

## View models and effects

**View models.** Models with `DynamicModel.IsViewModel` belong to the viewer. They are drawn after the scene with their own lens (`RenderFrameState.ViewModelFieldOfViewRadians`), a near plane of 12 mm, and a viewport whose depth ends at 0.05. World geometry only gets that near within 8.4 cm of the eye, so nothing can cut into the gun. They receive shadows and cast none.

**Sprites.** `EffectSprite` is a flat picture with a middle and two half edges, computed on the CPU, 64 bytes like a matrix, so it travels in the same per-frame buffers and through the same t6 slot. `Shaders/Effects/Sprites.hlsli` draws every kind without textures. Colour is premultiplied: smoke and holes carry alpha, light carries none and only adds. Sprites test depth but do not write it, and they are not sorted, only drawn in the order they come: holes, particles, crosshair.

## Smooth edges and shade

The scene goes into a target with four samples per pixel, which every DirectX 12 card supports for these formats, and is resolved into the backbuffer at the end of the frame. The first pass over shade and skin is described in `Shaders/Materials/TexturedEnvironment.hlsl` next to each function. All light that is not the sun's still comes from two colours, one for the sky and one for the sand: change them in `PSMain` if a level has other ground.

## Hazier light, 31 December 2026

`hazeDistanceMeters` went from 230 to 150 and `EncodeDisplay` takes 0.9 of the light, after Project IGI. The start view went from 0.40 to 0.39 in mean brightness. Guards against their background, as a difference in colour: within 4 of before at 10 and 18 m, but one of three at 28 m fell from 32 to 25. A lower sun (40 degrees) with 0.8 of the light was turned down: one guard at 10 m fell from 58 to 30. Pictures: `D:/Dustline-Pictures/IGI-Screen`.

## Memory after loading

`LoadedModelAsset.ReleaseTextures` drops a model's decoded pictures once `LoadScene` has uploaded them, and `GpuTextureLibrary.ForgetPreDecoded`
those the parts of a split gun register again. `Program` then runs one collection, so that Windows gets the memory back before play begins.
Load a scene again only from freshly loaded models. Script and figures: `D:\Dustline-Pictures\Memory`.

## Weather, night and other ground, 1 January 2027

`environment.json` holds `rain`, `snowCover`, `snowfall`, `clouds`, `brightness`, `sunStrength` and `groundColor`. Three of them reach the shader in
`FogColorAndDistance.xyz` (wet, snow, clouds); `Soak`, `SkyLight` and `HazeLight` in `TexturedEnvironment.hlsl` use them. Snow lies on what faces up,
less on needles, and never on the player's own gun: `DirectX12SceneRenderer` sets it to zero for view models. `Game/Combat/Weather.cs` draws up to
1,100 drops or flakes around the viewer, each from its number and the time, so nothing is stored. None falls under a roof.

GTX 1650, 1080p, VSync off, start of each mission, after choosing it in the menu:

| Mission | Median / 1% low | GPU | Triangles | Card |
|---|---:|---:|---:|---:|
| Outpost 07 | 173 / 145 FPS | 5.9 ms | 826,000 | 666 MiB |
| Salt Flats | 273 / 209 FPS | 3.7 ms | 712,000 | |
| Quarry, rain | 239 / 175 FPS | 4.4 ms | 740,000 | 659 MiB |
| Pump Station, night | 174 / 150 FPS | 5.8 ms | 968,000 | |
| Northgate, snowfall | 110 / 92 FPS | 9.1 ms | 948,000 | 593 MiB |

## Changing the scene while the game runs

`PrepareScene` uploads a scene with a command queue of its own, so it runs on another thread while the old scene is drawn; `ShowPreparedScene` swaps
them. `LoadedModelAsset.PackTextures` packs a model's pictures beforehand. Reading a mission takes 3 to 4 s with
the pictures of `PackedTextureStore`, 11 s without; the menu stands still 0.3 s of it, before 4 s. Both scenes are on the card for a moment. `D:\Dustline-Pictures\Headquarters\switch.sh` measures it in the real window.
