using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Game.Combat;

/// <summary>Everything a bullet can meet: the scenery as it is drawn, and the soldiers.</summary>
public sealed class ShotTargets(IReadOnlyList<Soldier> soldiers)
{
    private readonly RaycastScene _scenery = new();

    /// <summary>What a shot ended on. <paramref name="Soldier"/> is null for scenery.</summary>
    public readonly record struct Hit(Vector3 Point, Vector3 Normal, float Distance, SurfaceKind Surface, Soldier? Soldier, bool IsHead);

    /// <summary>Adds drawn models. Plants let bullets through.</summary>
    public void AddScenery(ModelInstances instances)
    {
        // One level below the finest is within a couple of centimeters of it, at a third of the triangles.
        IReadOnlyList<ModelLodLevel> levels = instances.Model.LodLevels;
        foreach (ModelPrimitivePart part in levels[Math.Min(1, levels.Count - 1)].Parts)
        {
            SurfaceMaterialDefinition material = part.Material;
            if (material.AlphaMode == AlphaRenderMode.Mask || material.WindSwayMeters > 0f)
            {
                continue;
            }

            foreach (Matrix4x4 world in instances.Worlds)
            {
                _scenery.Add(part, world, (int)KindOf(material.Name));
            }
        }
    }

    /// <summary>Follows a shot to the first thing in its way.</summary>
    public Hit? Trace(Vector3 origin, Vector3 direction, float range)
    {
        Hit? first = TraceScenery(origin, direction, range);
        range = first?.Distance ?? range;

        for (int i = 0; i < soldiers.Count; i++)
        {
            Soldier soldier = soldiers[i];
            if (soldier.IsHostile && soldier.Raycast(origin, direction) is (float distance, bool isHead) && distance < range)
            {
                range = distance;
                first = new Hit(origin + (direction * range), -direction, range, SurfaceKind.Earth, soldier, isHead);
            }
        }

        return first;
    }

    /// <summary>The same for the scenery alone.</summary>
    public Hit? TraceScenery(Vector3 origin, Vector3 direction, float range) =>
        _scenery.TryRaycast(origin, direction, range, out RayHit wall)
            ? new Hit(origin + (direction * wall.Distance), wall.Normal, wall.Distance, (SurfaceKind)wall.Surface, null, false)
            : null;

    internal bool UnderRoof(Vector3 eye) => TraceScenery(eye, Vector3.UnitY, float.MaxValue) is not null;

    private static SurfaceKind KindOf(string material)
    {
        bool Has(string part) => material.Contains(part, StringComparison.OrdinalIgnoreCase);
        return material == "OutpostDesertGround" || material == "ridge" ? SurfaceKind.Earth
            : material == "glass" ? SurfaceKind.Glass
            : material is "metal" or "lamp" or "cable" || Has("car_") || Has("barrel") || Has("door") || Has("aircon")
                || Has("utility") || Has("DefaultWhite") || Has("security") ? SurfaceKind.Metal
            : SurfaceKind.Stone;
    }
}
