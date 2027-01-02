using System.Numerics;

using Dustline.Engine.Resources.Materials;

namespace Dustline.Game.World;

/// <summary>
/// Resolves shared architectural material definitions (<c>Finishes</c> in <c>GameInRust/native/src/world.rs</c>)
/// for level meshes such as <c>outpost.glb</c> and <c>camp.glb</c> that reference external shared textures
/// by material name rather than embedding duplicate copies inside every level GLB.
/// </summary>
public static class DustlineMaterialCatalog
{
    /// <summary>
    /// Returns a configured <see cref="SurfaceMaterialDefinition"/> when <paramref name="materialName"/>
    /// matches one of Dustline's shared environment finishes; otherwise returns <c>null</c>.
    /// </summary>
    public static SurfaceMaterialDefinition? TryResolveSharedFinish(string? materialName)
    {
        if (string.IsNullOrWhiteSpace(materialName))
        {
            return null;
        }

        return materialName switch
        {
            "concrete" => new SurfaceMaterialDefinition
            {
                Name = "concrete",
                Weathering = 0.8f,
                BaseColorTextureKey = "Textures/concrete_wall_004.jpg",
                NormalTextureKey = "Textures/concrete_wall_004_normal.jpg",
                RoughnessFactor = 0.88f,
                MetallicFactor = 0.0f
            },
            "metal" => new SurfaceMaterialDefinition
            {
                Name = "metal",
                Weathering = 0.55f,
                BaseColorTextureKey = "Textures/rusty_metal_02.jpg",
                NormalTextureKey = "Textures/rusty_metal_02_normal.jpg",
                RoughnessFactor = 0.70f,
                MetallicFactor = 0.25f
            },
            "wood" => new SurfaceMaterialDefinition
            {
                Name = "wood",
                Weathering = 0.5f,
                BaseColorTextureKey = "Textures/weathered_brown_planks.jpg",
                NormalTextureKey = "Textures/weathered_brown_planks_normal.jpg",
                RoughnessFactor = 0.88f,
                MetallicFactor = 0.0f
            },
            "plaster" => new SurfaceMaterialDefinition
            {
                Name = "plaster",
                BaseColorTextureKey = "Textures/plaster.jpg",
                NormalTextureKey = "Textures/plaster_normal.jpg",
                RoughnessFactor = 0.75f,
                MetallicFactor = 0.0f
            },
            "floor" => new SurfaceMaterialDefinition
            {
                Name = "floor",
                BaseColorTextureKey = "Textures/floor.jpg",
                NormalTextureKey = "Textures/floor_normal.jpg",
                OrmTextureKey = "Textures/floor_rough.jpg",
                RoughnessFactor = 1.0f,
                MetallicFactor = 0.0f
            },
            "worn" => new SurfaceMaterialDefinition
            {
                Name = "worn",
                BaseColorTextureKey = "Textures/worn.jpg",
                NormalTextureKey = "Textures/worn_normal.jpg",
                OrmTextureKey = "Textures/worn_rough.jpg",
                RoughnessFactor = 1.0f,
                MetallicFactor = 0.0f
            },
            "rock" or "crag" => new SurfaceMaterialDefinition
            {
                Name = materialName,
                BaseColorTextureKey = "Textures/sandy_gravel_02.jpg",
                NormalTextureKey = "Textures/sandy_gravel_02_normal.jpg",
                RoughnessFactor = 0.95f,
                MetallicFactor = 0.0f
            },
            "ridge" => new SurfaceMaterialDefinition
            {
                Name = "ridge",
                Weathering = 0.5f,
                BaseColorFactor = new Vector4(0xA8 / 255f, 0x8C / 255f, 0x78 / 255f, 1.0f),
                BaseColorTextureKey = "Textures/sandy_gravel_02.jpg",
                NormalTextureKey = "Textures/sandy_gravel_02_normal.jpg",
                RoughnessFactor = 0.95f,
                MetallicFactor = 0.0f,
                DoubleSided = true
            },
            "paint" => new SurfaceMaterialDefinition
            {
                Name = "paint",
                BaseColorFactor = new Vector4(1.1f, 1.1f, 1.1f, 1f),
                BaseColorTextureKey = "Textures/paint.jpg",
                NormalTextureKey = "Textures/paint_normal.jpg",
                OrmTextureKey = "Textures/paint_rough.jpg",
                HasOcclusionInOrm = true,
                RoughnessFactor = 1f,
                MetallicFactor = 1f
            },
            "canvas" => new SurfaceMaterialDefinition
            {
                Name = "canvas",
                BaseColorFactor = new Vector4(1.13f, 1.13f, 1.13f, 1f),
                BaseColorTextureKey = "Textures/canvas.jpg",
                NormalTextureKey = "Textures/canvas_normal.jpg",
                OrmTextureKey = "Textures/canvas_rough.jpg",
                HasOcclusionInOrm = true,
                RoughnessFactor = 1f,
                MetallicFactor = 0f
            },
            "glass" => new SurfaceMaterialDefinition
            {
                Name = "glass",
                BaseColorFactor = new Vector4(0x22 / 255f, 0x38 / 255f, 0x47 / 255f, 0.85f),
                RoughnessFactor = 0.12f,
                MetallicFactor = 0.85f,
                AlphaMode = AlphaRenderMode.Opaque
            },
            "lamp" => new SurfaceMaterialDefinition
            {
                Name = "lamp",
                BaseColorFactor = new Vector4(1.0f, 0.94f, 0.82f, 1.0f),
                EmissiveFactor = new Vector3(1.0f, 0.83f, 0.56f),
                RoughnessFactor = 0.30f
            },
            "cable" => new SurfaceMaterialDefinition
            {
                Name = "cable",
                BaseColorFactor = new Vector4(0x19 / 255f, 0x21 / 255f, 0x2B / 255f, 1.0f),
                RoughnessFactor = 0.80f
            },
            "grass" or "plant" => new SurfaceMaterialDefinition
            {
                Name = materialName,
                RoughnessFactor = 0.88f,
                MetallicFactor = 0.0f,
                DoubleSided = true,
                WindSwayMeters = 0.05f
            },
            _ => null
        };
    }

    /// <summary>The army truck: dull, worn paint and canvas, with the dust of the road on it. Its own colours are those of a new one.</summary>
    public static SurfaceMaterialDefinition? TryResolveTruckFinish(string? materialName) => materialName switch
    {
        "car_paint" => TryResolveSharedFinish("paint")! with { Name = "car_paint", BaseColorFactor = new Vector4(1.12f, 0.66f, 0.66f, 1f), NormalScale = 1.3f, Weathering = 0.95f },
        "car_canvas" => TryResolveSharedFinish("canvas")! with { Name = "car_canvas", BaseColorFactor = new Vector4(0.72f, 0.70f, 0.66f, 1f), NormalScale = 1.4f, Weathering = 0.5f },
        "car_glass" => TryResolveSharedFinish("glass"),
        "lamp" => TryResolveSharedFinish("lamp")! with { EmissiveFactor = new Vector3(0.35f, 0.32f, 0.26f) },
        _ => null
    };

    /// <summary>
    /// Finishes for materials inside prop models. Their own textures stay, but blended glass has to become an
    /// opaque reflective pane because the renderer does not sort translucent surfaces.
    /// </summary>
    public static SurfaceMaterialDefinition? TryResolvePropFinish(string? materialName) => materialName switch
    {
        "transparent" or "transparentExt" => TryResolveSharedFinish("glass"),
        "grass" or "plant" or "lamp" => TryResolveSharedFinish(materialName),
        _ => null
    };
}
