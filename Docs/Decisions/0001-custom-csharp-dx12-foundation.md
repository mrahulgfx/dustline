# ADR 0001: Custom Standalone C# / .NET 10 Engine Targeting DirectX 12

- **Date:** 2026-12-31
- **Status:** Accepted

## Context

Dustline already has a complete preserved Rust/Bevy prototype in `GameInRust/`. For the long-term Windows tactical FPS implementation, the project requires full architectural control, readable single-developer C# code, predictable performance on a GTX 1650 (4 GB VRAM), and direct ownership of the rendering, asset, AI, and mission pipelines without adopting Unity, Unreal Engine, Godot, or Bevy as the runtime.

## Decision

Build Dustline as a standalone C# / .NET 10 Windows solution (`Dustline.slnx`) with a custom engine (`Engine/`) targeting DirectX 12 and a separate gameplay client (`Game/`). Keep `GameInRust/` read-only as a behavioral and asset-pipeline reference. Study OpenIGI's modular systems architecture as an engineering reference without copying code or protected content.

## Consequences

- **Positive:** Complete control over memory budgets, rendering passes, data schemas, and toolchains; fast C# iteration times; zero third-party engine lock-in.
- **Tradeoffs:** Rendering, GLB loading, animation, physics, and audio must be built incrementally in disciplined phases (see [DevelopmentRoadmap.md](../DevelopmentRoadmap.md)). Avoid speculative abstractions and premature ECS/DI frameworks so a single developer can maintain the entire codebase.
