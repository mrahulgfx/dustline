# ADR 0002: Phase 1 Layer Boundaries, Config Validation, and Zero-Dependency Testing

- **Date:** 2026-12-31
- **Status:** Accepted

## Context

The initial C# prototype placed level parsing, collision, and player movement together in `Engine/World.cs`, mixed application startup, fixed-timestep loop, WinForms input, painting, and self-checks in `Game/Window.cs`, and combined camera projection with GDI+ drawing in `Game/Preview.cs`. No third-party NuGet packages are approved yet.

## Decision

1. Split `Engine/` into focused, Windows-Forms-free namespaces (`Core`, `Mathematics`, `Input`, `Physics`, `Rendering/Cameras`, `Resources`, `Scene`) with XML documentation verified at compile time.
2. Split `Game/` into explicit gameplay, configuration, session, platform, rendering, and diagnostics modules (`Characters/Player`, `Configuration`, `World`, `Rendering`, `Platform`, `Diagnostics`, `Program.cs`).
3. Keep `FirstPersonCamera`, `RenderFrameState`, and the minimal `IRenderer` (`Resize`, `Render`, `Dispose`) boundary in `Engine` so Phase 2 DirectX 12 can replace `SoftwarePreviewRenderer` without modifying simulation, camera math, or `GameWindow`.
4. Maintain LIFO deterministic resource ownership in `Program.cs` (dispose `GameWindow` before `IRenderer`) and reuse render scratch buffers / cached step callbacks for zero per-frame managed allocations.
5. Introduce `Config/{Graphics,Input,Audio}.json` loaded via a single validated `JsonConfigurationLoader` with diagnostic `ConfigurationValidationException` messages.
6. Add a zero-dependency `Tests/Dustline.Tests.csproj` console runner to test movement, collision, fixed-timestep independence, camera math, level/config loading, `IRenderer` disposal, and zero-allocation hot paths without introducing unapproved NuGet packages.

## Consequences

- **Positive:** Every module has one clear purpose, zero external packages were added, all existing Outpost 07 preview functionality and `--check` behavior are preserved, and automated tests run in under one second.
- **Tradeoffs:** `Tests/Dustline.Tests.csproj` is executed directly (`dotnet Tests/bin/Release/net10.0-windows/Dustline.Tests.dll`) rather than via `dotnet test` until the owner chooses whether to approve a test-adapter package such as xUnit or MSTest.
