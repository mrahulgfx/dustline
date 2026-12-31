# Dustline Coding Standards

Every file in Dustline should be readable and modifiable by a single developer without guessing intent or relying on an assistant to decode abbreviations.

## Formatting and Project Defaults

- Shared compiler settings live in [Directory.Build.props](../Directory.Build.props): nullable reference types enabled, implicit usings enabled, deterministic builds, latest C# language version.
- Formatting rules live in [.editorconfig](../.editorconfig): UTF-8, 4-space indentation for C#, 2-space indentation for JSON/XML/project files, file-scoped namespaces, braces required on control flow.
- `Engine.csproj` compiles with `GenerateDocumentationFile=true`; keep builds at **0 warnings**.

## Naming and File Organization

- **Descriptive identifiers:** Prefer `movementSpeedMetersPerSecond`, `TryClipHorizontalSegment`, `playerPosition` over cryptic abbreviations (`spd`, `p`, `DoStuff`). Standard mathematical names (`min`, `max`, `dot`, `yaw`, `x`, `y`, `z`, `dt`) are fine where their meaning is unambiguous.
- **Units in names where helpful:** Include `Meters`, `Seconds`, `Radians`, or `Pixels` on configuration properties, constants, and public API parameters whenever units could otherwise be misread.
- **One principal type per file**, with filename matching the type name (`FirstPersonCamera.cs` -> `FirstPersonCamera`).
- **Namespaces mirror folders:** `Engine/Physics/CollisionWorld.cs` uses `namespace Dustline.Engine.Physics;`.
- **Naming style:**
  - `PascalCase` for types, methods, properties, constants, events, namespaces.
  - `camelCase` for locals and parameters.
  - `_camelCase` for private instance fields.
  - `I`-prefixed `PascalCase` for interfaces (only introduce an interface when multiple real implementations exist or a hard boundary demands it).

## Architecture and Simplicity

Follow SOLID, DRY, KISS, and YAGNI pragmatically:

- Keep each class focused on one coherent responsibility.
- Prefer composition over inheritance; keep constructors explicit about dependencies.
- Keep methods short and flat; use early returns to avoid deep nesting.
- Maintain a single source of truth for shared systems (one config loader, one camera math type, one weapon firing system, one damage model).
- **Avoid:** god classes, circular dependencies, deep inheritance chains, global mutable state, unnecessary singletons, speculative interfaces, premature ECS, dependency injection containers, and miscellaneous `Utils`/`Helpers` grab bags.

## Comments and XML Documentation

- Let clean structure and naming explain **what** the code does.
- Write inline comments to explain **why** (non-obvious tradeoffs, hardware constraints, algorithm invariants, coordinate conventions). Never write comments that merely restate the next line of code.
- Write concise XML documentation (`/// <summary>`, `<param>`, `<returns>`, `<remarks>`) on all public `Engine` APIs, documenting units, coordinate assumptions, edge cases, and `IDisposable` ownership rules.

## Error Handling and Validation

- Enable and respect nullable annotations; avoid `!` unless a prior guard proves non-null.
- Validate external inputs (level files, JSON configs, asset streams) at load time and fail explicitly with diagnostic context (file path, field or line number, and reason).
- Never silently swallow exceptions.

## Performance Discipline (GTX 1650 / 16.67 ms Budget)

- Avoid per-frame heap allocations, LINQ, and string building inside update/render hot loops.
- Reuse scratch buffers/lists across frames and dispose unmanaged resources deterministically (`IDisposable`).
- Profile before micro-optimizing; never sacrifice clarity for unmeasured guesses.

## Dependencies and Testing

- Never add NuGet packages, native libraries, or external tools without explicit owner approval (stating name, source, size, and license).
- Every non-trivial engine or simulation change adds or updates deterministic automated tests in `Tests/` and passes both `--check` and `Dustline.Tests`.
