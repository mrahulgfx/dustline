# Dustline Phase 3 Asset Inventory (Outpost 07 & Core Environment Library)

All runtime assets listed below are imported reproducibly from the read-only `GameInRust/native/assets/` archive into `Assets/` by `Tools/AssetPipeline/Dustline.AssetPipeline.csproj` (recorded with SHA-256 hashes in `Assets/asset-manifest.json`). No runtime dependency on `GameInRust/` exists.

## 1. 3D GLB Models

*Coordinate convention:* All models are stored in glTF 2.0 right-handed Y-up meters (`+X` right, `+Y` up, `-Z` forward), matching Dustline's DirectX 12 world space without mirroring or ad-hoc per-model rotations. Estimated GPU memory assumes full mip chains (`~1.33x` base level) with BC1/BC5 compression where applicable (or RGBA8 when uncompressed).

| Asset ID | Original Source (`GameInRust/native/assets/`) | Runtime Location (`Assets/`) | License & Required Attribution | LOD0 Triangles (All LODs) | Embedded Texture Resolutions | Materials | LODs | Est. GPU Memory (BC1/BC5 vs RGBA8) | Status |
|---|---|---|---|---:|---|---|---|---:|---|
| `outpost` | `level/outpost.glb` (built by `art/level.py`) | `Maps/Outpost07/outpost.glb` | Original Dustline artwork | 146,336 (146,336) | Shared external `Assets/Textures/*` + vertex AO | 6 (`concrete`, `metal`, `glass`, `lamp`, `cable`, `ridge`) | Single | ~11.2 MiB VB/IB (textures shared) | Imported |
| `camp` | `level/camp.glb` (built by `art/sites.py`) | `Maps/Outpost07/camp.glb` | Original Dustline artwork | 15,516 (15,516) | Shared external `Assets/Textures/*` + vertex AO | 4 (`canvas`, `concrete`, `metal`, `wood`) | Single | ~1.3 MiB VB/IB (textures shared) | Imported |
| `jeep` | `models/jeep.glb` ("UAZ 001" by hawol, modified) | `Models/Vehicles/jeep.glb` | **CC BY 4.0** — credit hawol (`CREDITS.txt`) | 10,618 (15,394) | 1×2048², 2×1024² PNG | 1 (`car_uaz`) | `LOD0..2` | ~5.8 MiB BC / ~26.7 MiB RGBA8 | Imported |
| `truck` | `models/truck.glb` (built by `art/machines.py`) | `Models/Vehicles/truck.glb` | Original Dustline artwork | 6,938 (6,938) | 10×512² PNG | 6 (`car_canvas`, `car_glass`, `lamp`, `car_metal`, `car_paint`, `car_wood`) | Single | ~3.6 MiB BC / ~14.0 MiB RGBA8 | Imported |
| `uh60` | `models/uh60.glb` | `Models/Vehicles/uh60.glb` | Approved Dustline vehicle asset | 85,604 (118,119) | 12×512², 17×256², 2×strip JPEG | 37 | `LOD0..2` | ~11.5 MiB BC / ~29.4 MiB RGBA8 | Imported |
| `old_military_crate` | `models/old_military_crate.glb` | `Models/Props/old_military_crate.glb` | Approved CC0 military prop | 2,177 (3,004) | 3×1024² JPEG (Base, Normal, ORM) | 1 (`military_crate_m_01`) | `LOD0..2` | ~2.9 MiB BC / ~16.2 MiB RGBA8 | Imported |
| `Barrel_02` | `models/Barrel_02.glb` | `Models/Props/Barrel_02.glb` | Approved CC0 industrial prop | 1,400 (1,932) | 3×1024² JPEG (Base, Normal, ORM) | 1 (`Barrel_02`) | `LOD0..2` | ~2.8 MiB BC / ~16.1 MiB RGBA8 | Imported |
| `concrete_road_barrier` | `models/concrete_road_barrier.glb` | `Models/Props/concrete_road_barrier.glb` | Approved CC0 prop | 2,000 (2,760) | 3×1024² JPEG/PNG | 1 (`concrete_road_barrier`) | `LOD0..2` | ~2.9 MiB BC / ~16.2 MiB RGBA8 | Imported |
| `rollershutter_door` | `models/rollershutter_door.glb` | `Models/Props/rollershutter_door.glb` | Approved CC0 prop | 1,104 (1,523) | 4×1024² JPEG | 2 (`rollershutter_door`, `_graffiti`) | `LOD0..2` | ~3.6 MiB BC / ~21.5 MiB RGBA8 | Imported |
| `security_light` | `models/security_light.glb` | `Models/Props/security_light.glb` | Approved CC0 prop | 1,506 (2,077) | 3×1024² JPEG | 2 (`security_light`, `_glass`) | `LOD0..2` | ~2.8 MiB BC / ~16.1 MiB RGBA8 | Imported |
| `exterior_aircon_unit` | `models/exterior_aircon_unit.glb` | `Models/Props/exterior_aircon_unit.glb` | Approved CC0 prop | 2,730 (3,767) | 12×1024² JPEG | 4 (`_01`, `_02`, `_rusted_01`, `_rusted_02`) | `LOD0..2` | ~10.9 MiB BC / ~64.3 MiB RGBA8 | Imported |
| `utility_box_01` | `models/utility_box_01.glb` | `Models/Props/utility_box_01.glb` | Approved CC0 prop | 1,500 (2,069) | 3×1024² JPEG | 1 (`utility_box_01`) | `LOD0..2` | ~2.8 MiB BC / ~16.1 MiB RGBA8 | Imported |
| `cctv` | `models/cctv.glb` | `Models/Props/cctv.glb` | Original Dustline artwork | 944 (944) | 6×512² PNG | 3 (`car_glass`, `car_metal`, `car_paint`) | Single | ~2.1 MiB BC / ~8.5 MiB RGBA8 | Imported |
| `crate` | `models/crate.glb` | `Models/Props/crate.glb` | Original Dustline weapon case | 756 (756) | 6×512² PNG | 2 (`car_metal`, `car_paint`) | Single | ~2.1 MiB BC / ~8.5 MiB RGBA8 | Imported |
| `terminal` | `models/terminal.glb` | `Models/Props/terminal.glb` | Original Dustline command desk | 1,184 (1,184) | 6×512² PNG | 3 (`car_metal`, `car_paint`, `screen`) | Single | ~2.2 MiB BC / ~8.5 MiB RGBA8 | Imported |
| `quiver_tree_01` | `models/quiver_tree_01.glb` | `Models/Vegetation/quiver_tree_01.glb` | Approved CC0 desert flora | 20,985 (28,953) | 6×1024² JPEG/PNG | 2 (`_trunk`, `_leaf`) | `LOD0..2` | ~7.6 MiB BC / ~34.2 MiB RGBA8 | Imported |
| `namaqualand_boulder_02` | `models/namaqualand_boulder_02.glb` | `Models/Vegetation/namaqualand_boulder_02.glb` | Approved CC0 rock | 3,914 (5,401) | 3×1024² JPEG/PNG | 1 (`boulder_02`) | `LOD0..2` | ~3.1 MiB BC / ~16.4 MiB RGBA8 | Imported |
| `rock_09` | `models/rock_09.glb` | `Models/Vegetation/rock_09.glb` | Approved CC0 rock | 2,853 (3,936) | 3×1024² JPEG/PNG | 1 (`rock_09`) | `LOD0..2` | ~3.0 MiB BC / ~16.3 MiB RGBA8 | Imported |
| `shrub_04` | `models/shrub_04.glb` | `Models/Vegetation/shrub_04.glb` | Approved CC0 desert shrub | 3,696 (5,201) | 3×1024² JPEG/PNG (AlphaMask) | 1 (`shrub_04`) | `LOD0..2` | ~3.4 MiB BC / ~16.3 MiB RGBA8 | Imported |
| `grass` | `models/grass.glb` (built by `art/level.py`) | `Models/Vegetation/grass.glb` | Original Dustline artwork | 368 (466) | Vertex colour (0 textures) | 1 (`grass`) | `LOD0..2` | ~0.04 MiB VB/IB | Imported |

## 2. Shared Environment Textures & Hangar Signs (`Assets/Textures/`)

| Texture Set | Runtime Files (`Assets/Textures/`) | License | Resolution | Colour Space | Est. GPU Memory (Mipped RGBA8) |
|---|---|---|---|---|---:|
| Concrete walls | `concrete_wall_004.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×1024×1024 | sRGB + Linear | ~10.7 MiB |
| Rusty metal | `rusty_metal_02.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×1024×1024 | sRGB + Linear | ~10.7 MiB |
| Weathered wood | `weathered_brown_planks.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×1024×1024 | sRGB + Linear | ~10.7 MiB |
| Desert sandy gravel | `sandy_gravel_02.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×1024×1024 | sRGB + Linear | ~10.7 MiB |
| Road asphalt | `asphalt.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×2048×2048 | sRGB + Linear | ~42.7 MiB |
| Interior plaster | `plaster.jpg`, `_normal.jpg` | CC0 (Poly Haven) | 2×1024×1024 | sRGB + Linear | ~10.7 MiB |
| Interior & hangar floors | `floor*.jpg` (3), `worn*.jpg` (3) | CC0 (Poly Haven) | 6×1024×1024 | sRGB + Linear | ~32.0 MiB |
| Hangar signs `0..6` | `sign0.png` .. `sign6.png` | Original Dustline | 7×1024×192 | sRGB (AlphaMask) | ~7.3 MiB |

**Total estimated Outpost 07 scene VRAM:** **~195 MiB** (BC-compressed) to **~475 MiB** (fully uncompressed mipped RGBA8) — well under the **3.2 GiB** GTX 1650 target budget even before runtime block compression.
