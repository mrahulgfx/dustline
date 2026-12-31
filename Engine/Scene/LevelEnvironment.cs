using System.Numerics;
using Dustline.Engine.Core;

namespace Dustline.Engine.Scene;

/// <summary>
/// Outdoor look of a level: time of day, haze, roads, lit rooms and set dressing.
/// Loaded from the level's <c>environment.json</c> through <see cref="JsonConfigurationLoader"/>.
/// </summary>
public sealed class LevelEnvironment
{
    /// <summary>Most lamps the material shader reads (<c>MAX_LAMPS</c>).</summary>
    public const int MaxLamps = 16;

    /// <summary>A road or track along a polyline of [X, Z] points in meters.</summary>
    public sealed record Road(float HalfWidthMeters, float[][] Points);

    /// <summary>A roofed room: opposite [X, Y, Z] corners and its ceiling lamps, in meters. Lamps glow warm or shine white.
    /// Outdoors it is only how far a lamp on a mast reaches at night.</summary>
    public sealed record Room(float[] Min, float[] Max, float[][] Lamps, bool HasWhiteLight = false, bool IsOutdoors = false);

    /// <summary>A model standing on the terrain at X/Z.</summary>
    public sealed record GroundProp(string ModelId, float X, float Z, float Scale, float YawDegrees);

    /// <summary>Compass bearing of the sun, clockwise from -Z toward +X.</summary>
    public float SunAzimuthDegrees { get; init; } = 137.6f;

    /// <summary>Sun height above the horizon. A lower sun is warmer and dimmer.</summary>
    public float SunElevationDegrees { get; init; } = 51.4f;

    /// <summary>Distance at which haze hides most of the scenery.</summary>
    public float HazeDistanceMeters { get; init; } = 230f;

    /// <summary>Agents cannot leave the square of this half-width.</summary>
    public float PlayableHalfExtentMeters { get; init; } = 120f;

    /// <summary>Half of the width of the ground that is drawn, and how fine it is.</summary>
    public float TerrainHalfExtentMeters { get; init; } = 160f;

    /// <summary>Width of one square of the ground.</summary>
    public float TerrainCellMeters { get; init; } = 1.6f;

    /// <summary>Multiplies the colour of the sand of the ground.</summary>
    public float[] GroundColor { get; init; } = [1.04f, 0.98f, 0.90f];

    /// <summary>Height of open water. Nobody wades deeper than a knee. Far below everything where there is none.</summary>
    public float WaterMeters { get; init; } = -99f;

    /// <summary>How wet everything is and how much rain falls, from 0 to 1.</summary>
    public float Rain { get; init; }

    /// <summary>How much of what faces the sky lies under snow, from 0 to 1.</summary>
    public float SnowCover { get; init; }

    /// <summary>How thickly snow falls, from 0 to 1.</summary>
    public float Snowfall { get; init; }

    /// <summary>How much of the sky is covered, from 0 to 1. Clouds take the sun and even out the light.</summary>
    public float Clouds { get; init; }

    /// <summary>Light of the sky against a clear day. At night about a tenth.</summary>
    public float Brightness { get; init; } = 1f;

    /// <summary>Light of the sun, or of the moon, against a clear day.</summary>
    public float SunStrength { get; init; } = 1f;

    /// <summary>Middle [x, z] and width of the ground on which standing things cast shadows.</summary>
    public float[] ShadowCentre { get; init; } = [0f, 0f];

    /// <summary>Width of that ground.</summary>
    public float ShadowWidthMeters { get; init; } = 144f;

    /// <summary>Roads painted into the terrain. The first one also cuts a pass through the mountains.</summary>
    public IReadOnlyList<Road> Roads { get; init; } = [];

    /// <summary>Rooms lit by their own lamps instead of the open sky.</summary>
    public IReadOnlyList<Room> Rooms { get; init; } = [];

    /// <summary>Props the original level file does not hold.</summary>
    public IReadOnlyList<GroundProp> Props { get; init; } = [];

    /// <summary>Unit vector pointing toward the sun.</summary>
    public Vector3 SunDirection
    {
        get
        {
            (float sin, float cos) = MathF.SinCos(SunAzimuthDegrees * MathF.PI / 180f);
            (float up, float flat) = MathF.SinCos(SunElevationDegrees * MathF.PI / 180f);
            return new Vector3(sin * flat, up, -cos * flat);
        }
    }

    /// <summary>Loads and validates an <c>environment.json</c>.</summary>
    public static LevelEnvironment Load(string filePath) =>
        JsonConfigurationLoader.Load<LevelEnvironment>(filePath, static (value, path) => value.Validate(path));

    /// <summary>Distance in meters from X/Z to the nearest road's edge. Negative on the road.</summary>
    public float DistanceToRoadEdge(Vector2 position)
    {
        float nearest = float.PositiveInfinity;
        foreach (Road road in Roads)
        {
            nearest = MathF.Min(nearest, DistanceToCentre(road, position) - road.HalfWidthMeters);
        }

        return nearest;
    }

    /// <summary>Distance in meters from X/Z to the centre line of <paramref name="road"/>.</summary>
    public static float DistanceToCentre(Road road, Vector2 position)
    {
        float nearest = float.PositiveInfinity;
        for (int i = 1; i < road.Points.Length; i++)
        {
            var start = new Vector2(road.Points[i - 1][0], road.Points[i - 1][1]);
            Vector2 way = new Vector2(road.Points[i][0], road.Points[i][1]) - start;
            float along = Math.Clamp(Vector2.Dot(position - start, way) / way.LengthSquared(), 0f, 1f);
            nearest = MathF.Min(nearest, Vector2.Distance(position, start + (way * along)));
        }

        return nearest;
    }

    private void Validate(string filePath)
    {
        void Require(bool valid, string field, string reason)
        {
            if (!valid)
            {
                throw new ConfigurationValidationException(filePath, field, reason);
            }
        }

        bool IsPoint(float[]? point, int size) => point?.Length == size && point.All(float.IsFinite);

        Require(float.IsFinite(SunAzimuthDegrees), nameof(SunAzimuthDegrees), "Must be finite.");
        Require(SunElevationDegrees is >= 5f and <= 85f, nameof(SunElevationDegrees), "Must be within [5, 85] degrees.");
        Require(HazeDistanceMeters is >= 20f and <= 5000f, nameof(HazeDistanceMeters), "Must be within [20, 5000] meters.");
        Require(PlayableHalfExtentMeters is >= 5f and <= 1000f, nameof(PlayableHalfExtentMeters), "Must be within [5, 1000] meters.");
        Require(TerrainHalfExtentMeters is >= 20f and <= 400f && TerrainCellMeters is >= 0.5f and <= 8f, nameof(TerrainHalfExtentMeters), "The ground needs a width and squares of 0.5 to 8 meters.");
        Require(GroundColor.Length == 3 && GroundColor.All(part => part is >= 0f and <= 4f), nameof(GroundColor), "Needs three parts within [0, 4].");
        Require(new[] { Rain, SnowCover, Snowfall, Clouds }.All(part => part is >= 0f and <= 1f), nameof(Rain), "Rain, snow and clouds have to be within [0, 1].");
        Require(Brightness is > 0f and <= 2f && SunStrength is >= 0f and <= 2f, nameof(Brightness), "Light has to be within (0, 2].");
        Require(IsPoint(ShadowCentre, 2) && ShadowWidthMeters is >= 20f and <= 400f, nameof(ShadowCentre), "Shadows need an [x, z] middle and a width within [20, 400] meters.");
        Require(
            Roads.All(road => road.HalfWidthMeters is > 0.5f and < 20f && road.Points?.Length >= 2
                && road.Points.All(point => IsPoint(point, 2))
                && road.Points.Zip(road.Points.Skip(1)).All(pair => !pair.First.SequenceEqual(pair.Second))),
            nameof(Roads),
            "Each road needs a half-width within (0.5, 20) and at least two distinct consecutive [x, z] points.");
        Require(
            Rooms.All(room => IsPoint(room.Min, 3) && IsPoint(room.Max, 3)
                && room.Min.Zip(room.Max).All(pair => pair.First < pair.Second)
                && room.Lamps?.Length > 0 && room.Lamps.All(lamp => IsPoint(lamp, 3))),
            nameof(Rooms),
            "Each room needs [x, y, z] corners with min below max, and at least one [x, y, z] lamp.");
        Require(Rooms.Sum(room => room.Lamps.Length) <= MaxLamps, nameof(Rooms), $"At most {MaxLamps} lamps are supported.");
        Require(
            Props.All(prop => !string.IsNullOrWhiteSpace(prop.ModelId) && prop.Scale is > 0f and < 100f
                && float.IsFinite(prop.X) && float.IsFinite(prop.Z) && float.IsFinite(prop.YawDegrees)),
            nameof(Props),
            "Each prop needs a model id, finite coordinates and a positive scale.");
    }
}
