using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Scene;

namespace Dustline.Game.World;

/// <summary>The shape of the ground of each mission, and what grows and lies on it.</summary>
/// <remarks>Ported from <c>GameInRust/native/src/places.rs</c>, numbers included, because the old level models stand on this ground.</remarks>
public static class Lands
{
    // Table mountains round the salt pan: middle, radius, height.
    private static readonly Vector4[] Mesas =
    [
        new(-128f, -120f, 34f, 34f), new(-60f, -152f, 26f, 22f), new(142f, -140f, 30f, 40f), new(-148f, 10f, 30f, 30f), new(150f, 60f, 28f, 26f), new(30f, 150f, 36f, 24f),
        new(-90f, 130f, 32f, 36f), new(120f, 142f, 24f, 44f)
    ];

    // Brine pools: middle and radii.
    private static readonly Vector4[] Pools =
    [
        new(16f, -62f, 15f, 10f), new(26f, -104f, 17f, 9f), new(108f, -28f, 15f, 11f), new(6f, -18f, 20f, 12f), new(-48f, -66f, 24f, 15f), new(62f, 4f, 22f, 11f),
        new(118f, -92f, 12f, 16f), new(-30f, 40f, 26f, 14f), new(40f, 66f, 20f, 12f)
    ];

    // The haul roads out of the quarry: foot and top.
    private static readonly (Vector2 Foot, Vector2 Top)[] Ramps = [(new(-60f, 13f), new(8f, 20f)), (new(-68f, 31f), new(-22f, 84f))];
    private static readonly Vector2 Pit = new(-84f, 12f);
    private const float RimMeters = 16f;
    private const float QuayMeters = 113f;

    /// <summary>How high the ground of a mission is.</summary>
    public static Func<float, float, float> Of(string mission) => mission switch
    {
        "SaltFlats" => Salt,
        "Quarry" => Quarry,
        "PumpStation" => Coast,
        "Northgate" => Snow,
        _ => EnvironmentMeshBuilder.SampleOutpostDesertHeight
    };

    private static float Smooth(float x, float a, float b)
    {
        // Edges may run backwards, as in the original.
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static float Bump(float x, float z, float a, float b) =>
        MathF.Sin((x * a) + (1.3f * MathF.Sin(z * b))) * MathF.Cos((z * a * 0.8f) + (1.7f * MathF.Cos(x * b * 0.7f)));

    private static float Hypot(float x, float y) => MathF.Sqrt((x * x) + (y * y));

    private static float Pad(float x, float z, float cx, float cz, float rx, float rz) => 1f - Smooth(Hypot((x - cx) / rx, (z - cz) / rz), 0.75f, 1.2f);

    private static float Hump(float x, float middle, float width) => MathF.Exp(-MathF.Pow((x - middle) / width, 2f));

    private static float Salt(float x, float z)
    {
        float h = 2f + (0.1f * Bump(x, z, 0.09f, 0.05f));
        foreach (Vector4 pool in Pools)
        {
            float d = Hypot((x - pool.X) / pool.Z, (z - pool.Y) / pool.W) + (0.13f * Bump(x, z, 0.21f, 0.13f));
            h -= 0.5f * (1f - Smooth(d, 0.72f, 1f));
        }

        foreach (Vector4 mesa in Mesas)
        {
            float d = Hypot(x - mesa.X, z - mesa.Y) / mesa.Z;
            if (d < 1.7f)
            {
                float q = d + (0.07f * Bump(x, z, 0.16f, 0.09f)) + (0.03f * Bump(x, z, 0.5f, 0.31f));
                float a = (MathF.Sin(x * 0.3f) * 0.6f) + (MathF.Cos(z * 0.27f) * 0.6f);
                // A slope of rubble, then a sheer wall in two steps, then the flat top.
                h = MathF.Max(h, 2f + (mesa.W * ((0.22f * Smooth(q, 1.6f, 0.98f)) + (0.42f * Smooth(q, 1f, 0.93f)) + (0.36f * Smooth(q, 0.88f, 0.81f)))) + (a * Smooth(q, 1f, 0.8f)));
            }
        }

        return h;
    }

    private static float Quarry(float x, float z)
    {
        Vector2 q = new Vector2(x, z) - Pit;
        float turn = MathF.Atan2(q.Y, q.X);
        float r = q.Length() + (((2.4f * MathF.Sin((turn * 3f) + 1f)) + (1.3f * MathF.Sin(turn * 7f)) + (0.5f * MathF.Sin(turn * 17f))) * Smooth(q.Length(), 27f, 40f));
        // Four cut benches, five meters of floor between each.
        float steps = (Smooth(r, 32f, 33.7f) + Smooth(r, 41f, 42.7f) + Smooth(r, 50f, 51.7f) + Smooth(r, 59f, 60.7f)) * RimMeters / 4f;
        float away = Smooth(r, 62f, 95f);
        float wild = away * ((2.2f * Bump(x, z, 0.05f, 0.03f)) + (0.8f * Bump(x, z, 0.13f, 0.08f)));
        float edge = MathF.Max(MathF.Abs(x), MathF.Abs(z));
        // Broken red buttes where the plateau ends.
        float buttes = (Smooth(edge + (9f * Bump(x, z, 0.06f, 0.04f)), 126f, 140f) * (15f + (7f * Bump(x, z, 0.08f, 0.05f))) * away)
            + (Smooth(edge, 170f, 300f) * 30f * (0.6f + (0.4f * Bump(x, z, 0.02f, 0.011f))));
        float h = 0.6f + steps + wild + buttes;
        foreach ((Vector2 foot, Vector2 top) in Ramps)
        {
            Vector2 from = new Vector2(x, z) - foot;
            Vector2 way = Vector2.Normalize(top - foot);
            float t = Vector2.Dot(from, way) / Vector2.Distance(foot, top);
            float side = MathF.Abs((from.X * way.Y) - (from.Y * way.X));
            if (t is > -0.1f and < 1.15f)
            {
                float w = (1f - Smooth(side, 4.6f, 7.5f)) * Smooth(t, -0.1f, 0f) * (1f - Smooth(t, 1f, 1.15f));
                h += w * (0.6f + (RimMeters * Math.Clamp(t, 0f, 1f)) - h);
            }
        }

        // The landing site and the camp on the plateau.
        h += Pad(x, z, -2f, 66f, 20f, 18f) * (0.6f + RimMeters - h);
        h += Pad(x, z, 38f, 20f, 32f, 38f) * (0.6f + RimMeters - h);
        return h;
    }

    private static float Coast(float x, float z)
    {
        float inland = 1f - Smooth(x, 8f, 58f);
        float hills = (inland * (6f + (4.6f * Bump(x, z, 0.045f, 0.028f)) + (1.3f * Bump(x, z, 0.12f, 0.07f))))
            + (Smooth(-x, 60f, 150f) * 22f * (0.75f + (0.25f * Bump(x, z, 0.05f, 0.03f))));
        float headland = (17f * MathF.Exp(-(MathF.Pow((x - 92f) / 30f, 2f) + MathF.Pow((z + 88f) / 26f, 2f)))) + (12f * MathF.Exp(-(MathF.Pow((x - 80f) / 34f, 2f) + MathF.Pow((z - 128f) / 24f, 2f))));
        float h = 2f + hills + headland + (0.12f * Bump(x, z, 0.2f, 0.11f) * (1f - Pad(x, z, 84f, 34f, 36f, 34f)));
        // A quay by the pumps, beaches further along.
        float harbour = Smooth(z, -8f, -4f) * (1f - Smooth(z, 66f, 70f));
        float shore = 112f + (7f * MathF.Sin(z * 0.035f)) + (3f * MathF.Cos(z * 0.09f));
        float beach = Smooth(x, shore - 9f, shore + 24f) * (h + 7f);
        float wall = Smooth(x, QuayMeters, QuayMeters + 0.9f) * 8f;
        h -= beach + ((wall - beach) * harbour);
        // The mole: a stone pier out into the bay.
        float mole = (1f - Smooth(MathF.Abs(z - 6f), 4.2f, 5f)) * (1f - Smooth(x, 146f, 146.8f)) * Smooth(x, 108f, 110f);
        h += mole * (2f - h);
        return h + (Pad(x, z, 89f, -86f, 15f, 11f) * (18.4f - h));
    }

    private static float Snow(float x, float z)
    {
        float off = x - ((10f * MathF.Sin((z + 110f) * 0.03f)) - 4f);
        float width = 25f + (25f * Hump(z, -108f, 42f)) + (7f * MathF.Sin(z * 0.045f));
        float d = MathF.Abs(off) - width + (3.5f * Bump(x, z, 0.07f, 0.05f));
        float open = Smooth(MathF.Abs(off), 6f, 16f) * (1f - Pad(x, z, -4f, -112f, 40f, 34f));
        // Drifts on the valley floor, wooded slopes, then rock faces.
        float drifts = open * (0.9f + (0.8f * Bump(x, z, 0.1f, 0.06f)) + (0.25f * Bump(x, z, 0.31f, 0.17f)));
        float foot = Smooth(d, 0f, 20f) * 7f;
        float cliff = MathF.Max(0f, d - 12f);
        float ridge = 0.8f + (0.3f * Bump(x, z, 0.05f, 0.03f)) + (0.13f * Bump(x, z, 0.16f, 0.1f));
        float wall = 95f * (1f - MathF.Exp(-cliff * 0.016f * ridge)) * ridge;
        // The road climbs a little towards the south.
        float h = 3.5f + (5f * Smooth(z, -60f, 60f)) + drifts + foot + wall + (Smooth(z, 120f, 150f) * 24f);
        h += Pad(x, z, 10f, -25f, 27f, 19f) * (4.4f - h);
        return h + (Pad(x, z, 0f, 14f, 21f, 13f) * (6.6f - h));
    }

    /// <summary>A repeatable number from 0 to 1 for a place on a grid.</summary>
    private static float Chance(int i, int j, int k)
    {
        unchecked
        {
            uint n = (uint)((i * 374761393) ^ (j * 668265263) ^ (k * 1274126177));
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0xffff) / 65535f;
        }
    }

    /// <summary>Trees, bushes and rocks, kept off the roads, the buildings and the places that matter.</summary>
    /// <param name="mission">Whose land it is.</param>
    /// <param name="environment">Its roads and water.</param>
    /// <param name="solids">What stands there already.</param>
    /// <param name="kept">Places to keep clear, and how far around.</param>
    /// <returns>The plants, and the boxes of those nobody walks through.</returns>
    internal static (List<PropPlacement> Plants, List<AxisAlignedBox> Solids) Plant(string mission, LevelEnvironment environment, IReadOnlyList<AxisAlignedBox> solids,
        IReadOnlyList<(Vector2 Place, float Meters)> kept)
    {
        const float step = 3f;
        var plants = new List<PropPlacement>();
        var grown = new List<AxisAlignedBox>();
        Func<float, float, float> height = Of(mission);
        int seed = mission switch { "SaltFlats" => 2, "Quarry" => 3, "PumpStation" => 4, "Northgate" => 5, _ => 0 } * 50;
        if (seed == 0)
        {
            return (plants, grown);
        }

        int reach = (int)(environment.TerrainHalfExtentMeters / step) - 1;
        for (int j = -reach; j < reach; j++)
        {
            for (int i = -reach; i < reach; i++)
            {
                float Roll(int k) => Chance(i, j, k + seed);
                Vector2 at = new Vector2(i + Roll(0), j + Roll(1)) * step;
                float h = height(at.X, at.Y);
                float slope = Hypot(height(at.X + 1f, at.Y) - h, height(at.X, at.Y + 1f) - h);
                bool isInside = MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Y)) < environment.PlayableHalfExtentMeters + 4f;
                if (h < environment.WaterMeters + 0.25f || (!isInside && Roll(7) < 0.4f))
                {
                    continue;
                }

                // Growth comes in patches with clearings between them.
                float patch = (Bump(at.X, at.Y, 0.055f, 0.04f) * 0.5f) + 0.5f;
                (string? id, float size) = mission switch
                {
                    "Northgate" when slope < 1.3f && Roll(2) < 0.06f + (0.3f * patch) => ("pine", 0.75f + (0.7f * Roll(3))),
                    "PumpStation" when slope < 0.8f && at.X < 62f && Roll(2) < 0.04f + (0.26f * patch * patch) => ("pine", 0.7f + (0.5f * Roll(3))),
                    "PumpStation" when slope < 0.8f && Roll(2) < 0.22f && at.X < 104f => ("shrub_04", 0.7f + (0.6f * Roll(3))),
                    "Quarry" when slope < 0.5f && h > 12f && Roll(2) < 0.05f + (0.1f * patch) => ("shrub_04", 0.8f + (0.6f * Roll(3))),
                    _ when slope < 0.9f && Roll(5) < (mission == "SaltFlats" ? 0.006f : 0.018f) => ("crag", 0.7f + (1.5f * Roll(3) * Roll(6))),
                    _ when slope < 0.9f && Roll(5) < (mission == "SaltFlats" ? 0.02f : 0.07f) => ("stone", 0.6f + (1.2f * Roll(3))),
                    _ => (null, 0f)
                };
                if (id is null)
                {
                    continue;
                }

                float room = id == "pine" ? 2.2f : id == "crag" ? 1.9f * size : id == "stone" ? 1.3f * size : 0.5f;
                bool isBig = id is "pine" or "crag" or "stone";
                if (solids.Any(box => at.X > box.Min.X - room && at.X < box.Max.X + room && at.Y > box.Min.Z - room && at.Y < box.Max.Z + room)
                    || environment.DistanceToRoadEdge(at) < (id == "pine" ? 2f : 0.8f) + room || (isBig && kept.Any(place => Vector2.Distance(place.Place, at) < place.Meters)))
                {
                    continue;
                }

                plants.Add(new PropPlacement(id, new Vector3(at.X, h - 0.05f, at.Y), size, Roll(8) * MathF.Tau));
                if (isBig && isInside)
                {
                    // A square that reaches as far as the rock does on average: its corners a little beyond, its sides a little within.
                    float half = (id == "pine" ? 0.6f : 0.75f) * size;
                    grown.Add(new AxisAlignedBox(new Vector3(at.X - half, h - 1.5f, at.Y - half), new Vector3(at.X + half, h + ((id == "pine" ? 7f : id == "crag" ? 1.25f : 0.8f) * size), at.Y + half)));
                }
            }
        }

        return (plants, grown);
    }
}
