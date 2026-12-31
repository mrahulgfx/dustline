# Dustline Asset Pipeline

## Core Separation Rule

Keep **source artwork** strictly separate from **runtime-ready assets**:

- **Source artwork (`Art/`, currently preserved in `GameInRust/native/art/`):** Editable `.blend` files, high-resolution master textures, raw recordings, and Python export scripts. Never ship this directory in release builds.
- **Runtime assets (`Assets/` in Phase 3):** Validated, compressed, engine-ready `.glb` meshes, textures, `.txt`/`.json` level and data descriptors, fonts, and approved audio.

## Planned Asset Layout

```text
Art/
  Blender/      Editable .blend files for levels, weapons, characters, vehicles
  Source/       Raw licensed source downloads (CC0 / CC BY 4.0) with license files
  Exporters/    Blender/Python export, texture baking, and validation scripts

Assets/
  Models/       Runtime GLB meshes (normalized scale, tangents verified)
  Textures/     Compressed GPU textures (BC1/BC5/BC7 DDS/KTX2 or lossless where required)
  Materials/    PBR material definitions
  Animations/   Runtime skeletal clip data
  Audio/        Approved runtime sound effects, voices, and menu music
  Maps/         Level geometry, collision volumes, navigation, placement data
  Fonts/        Bundled UI fonts (SIL OFL 1.1)
  UI/           HUD and menu icons/9-slice frames
  Data/         Validated JSON gameplay definitions (Weapons, Characters, Missions, Vehicles, Difficulty)
```

## Lessons Carried Forward from `GameInRust`

These hard-won art rules from the preserved Rust implementation apply directly to the C# / DirectX 12 pipeline:

1. **VRAM budgeting (4 GB GTX 1650):** Pack large environment/character albedo and ORM maps to BC1/BC7 and normal maps to BC5 (reconstructing normal Z in shaders). Keep first-person weapon sRGB base color high quality while compressing non-sRGB normal/ORM maps.
2. **Tangent validation:** Blender exports can leave zero-length tangents on UV seams, causing black specular artifacts. Validate or regenerate MikkTSpace tangents during export or GLB load.
3. **Skeleton invariance:** Do not shift joint positions on the shared humanoid skeleton; retargeted movement clips assume the canonical joint hierarchy.
4. **First-person triangle budget:** Hold first-person weapon meshes (excluding arms) within ~45,000 triangles and a single PBR material set per weapon where practical.
5. **No generated human figures:** Characters must be artist-made or properly licensed scanned assets — never AI-generated figures.

## Reproducible Runtime Asset Import (`Tools/AssetPipeline/`)

`Tools/AssetPipeline/Dustline.AssetPipeline.csproj` copies approved runtime assets from the preserved read-only `GameInRust/native/assets/` archive into `Assets/` and writes SHA-256 verification metadata to `Assets/asset-manifest.json`, preserving `Assets/CREDITS.txt` and keeping `Game` free of any runtime dependency on `GameInRust/`.

Before importing, restore the weapon audio described in [Audio.md](Audio.md).
Run `python Tools/saker.py` with `Assets/Models/Weapons/fp_m110.glb` present to build
`fp_saker.glb` on a fresh checkout. This variant of D_U's credited M110 (CC BY 4.0)
has a longer suppressor and darker finish. The importer checks the variant and
the local `GunAudio` files in place.

Run from the solution root whenever new approved assets are added to the import profile.

```powershell
dotnet run --project Tools/AssetPipeline -c Release
```

See [AssetInventory.md](AssetInventory.md) for the complete Phase 3 Outpost 07 model, texture, triangle, LOD, license, and GPU memory inventory.

## Characters

`Tools/soldiers.py` makes a soldier from the artist's original. Run the asset import afterwards, which lists the new file in the manifest:

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b --factory-startup --python Tools/soldiers.py -- guard "Assets/Models/Characters/characters_guard.glb"
```

## Protected Assets, Audio, and Licensing Rules

- **Never modify or delete** `GameInRust/`, original `.blend` files, approved weapon/world sounds, approved menu music, or approved radio voices.
- **Never ship or redistribute** raw Mixamo files (`art/source/mixamo`) or raw voice clips (`art/source/voices`).
- **Always preserve credits** for every CC BY 4.0 and SIL OFL 1.1 asset in `CREDITS.txt` and in-game settings.
- **Ask the owner before downloading any external asset** — report its name, source URL, file size, and license (free/commercial-safe licenses only).
- **Never store screenshots, comparison renders, or temporary exports inside the workspace** — put them in `D:\Dustline-Pictures\<task>`.

## Outpost 07 runtime

`outpost.txt` and the GLBs are imported, and a reimport overwrites edits to them. `environment.json` beside them is hand-written and safe to edit: sun, haze, playable bounds, roads, lit rooms and extra props. Points are [x, z] or [x, y, z] in metres. Extra props stand on the terrain by themselves. Startup reports the file, field and reason if a value is invalid. `characters.json` places the soldiers and their patrol routes the same way. A route point is [x, z], or [x, z, seconds] to stop and look round. `watchesPlayer` makes a soldier follow the player with head and body within 9 m.

`Dustline Editor.bat` changes the hands in `Assets/Data/Weapons/`, and `Dustline Live.bat` shows every saved change to these files in the running game within seconds.

The build copies Assets/ to the application output. Use an approved GLB with a unique filename stem under Assets/Models/ and preserve credits and the import manifest. For persistent reimports also update the source selection in Tools/AssetPipeline. Add a row to Assets/Maps/Outpost07/outpost.txt using the format below.

    prop old_military_crate -14.5 0 4 1.25 0

Fields are model stem, X Y Z in metres, positive uniform scale and yaw in radians. The legacy grass_bermuda_01 identifier maps to grass.glb. Collision boxes are separate. Add or adjust a box if the object should block movement. Rebuild and run both startup checks. Keep shared architectural material names in Game/World/DustlineMaterialCatalog.cs. The loader accepts a material resolver so the portable engine needs no game-specific mappings.
