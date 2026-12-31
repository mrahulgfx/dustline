using Dustline.Engine.Physics;

namespace Dustline.Engine.Scene;

/// <summary>
/// Immutable static collision geometry and prop/sign placement records loaded for a single level.
/// </summary>
public sealed record LevelData
{
    /// <summary>
    /// Initializes loaded level data with optional prop and sign placement lists.
    /// </summary>
    public LevelData(
        string name,
        IReadOnlyList<AxisAlignedBox> collisionBoxes,
        IReadOnlyList<PropPlacement>? props = null,
        IReadOnlyList<SignPlacement>? signs = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(collisionBoxes);

        Name = name;
        CollisionBoxes = collisionBoxes;
        Props = props ?? [];
        Signs = signs ?? [];
    }

    /// <summary>World-space static geometry used for both terrain queries and rendering.</summary>
    public IReadOnlyList<ModelInstances> StaticGeometry { get; init; } = [];

    /// <summary>Time of day, roads, lit rooms and set dressing.</summary>
    public LevelEnvironment Environment { get; init; } = new();

    /// <summary>Level identifier.</summary>
    public string Name { get; }

    /// <summary>Static world collision boxes in meters (kept independent of visual meshes).</summary>
    public IReadOnlyList<AxisAlignedBox> CollisionBoxes { get; }

    /// <summary>Data-driven 3D prop placements parsed from <c>prop</c> records.</summary>
    public IReadOnlyList<PropPlacement> Props { get; }

    /// <summary>Data-driven signboard placements parsed from <c>sign</c> records.</summary>
    public IReadOnlyList<SignPlacement> Signs { get; }

    /// <summary>Number of prop placement entries parsed from the level file.</summary>
    public int PropRecordCount => Props.Count;

    /// <summary>Number of sign placement entries parsed from the level file.</summary>
    public int SignRecordCount => Signs.Count;
}
