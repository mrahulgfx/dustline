using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>Small pictures of the body and the guns for the HUD, drawn from the game's own models when it starts.</summary>
public static class Silhouettes
{
    /// <summary>The body on both feet: its place among the outlines.</summary>
    public const int Standing = 0;

    /// <summary>The body on one knee.</summary>
    public const int Kneeling = 1;

    /// <summary>The first gun of the rack. The others follow in its order.</summary>
    public const int FirstGun = 2;

    /// <summary>Height of the standing figure in canvas units, without its dark rim.</summary>
    internal const float FigureHeight = 64f;

    // The largest a gun may be, in canvas units.
    private const float GunWidth = 104f;
    private const float GunHeight = 36f;
    // The dark rim keeps the pictures readable on bright sand.
    private const float RimUnits = 1.4f;
    private const float RimOpacity = 0.6f;
    private const float KneelingYaw = 1.2f;
    private const int Samples = 3;
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(-0.4f, -0.7f, 0.6f));

    /// <summary>Draws both stances and every gun.</summary>
    /// <param name="characters">The models and the body to pose.</param>
    /// <param name="combat">The guns.</param>
    /// <param name="scale">Pixels per canvas unit.</param>
    internal static RawPicture[] DrawAll(OutpostCharacters characters, PlayerCombat combat, float scale)
    {
        Vector3[] standing = Pose(characters, kneels: false);
        Vector3[] kneeling = Pose(characters, kneels: true);
        // Both at the same scale, so that kneeling is seen to be lower.
        float pixelsPerMeter = FigureHeight * scale / (standing.Max(point => point.Y) - standing.Min(point => point.Y));
        var pictures = new RawPicture[FirstGun + combat.GunCount];
        Parallel.For(0, pictures.Length, i =>
        {
            Vector3[] corners = i switch { Standing => standing, Kneeling => kneeling, _ => SideOf(characters.Models, combat.ViewAt(i - FirstGun)) };
            float pixels = pixelsPerMeter;
            if (i >= FirstGun)
            {
                Vector3 size = corners.Aggregate(Vector3.Max) - corners.Aggregate(Vector3.Min);
                pixels = MathF.Min(GunWidth / size.X, GunHeight / size.Y) * scale;
            }

            pictures[i] = Fill(corners, pixels, RimUnits * scale);
        });
        return pictures;
    }

    // Three corners per triangle, as seen on the screen: to the right, down, and towards the eye.
    private static Vector3[] Pose(OutpostCharacters characters, bool kneels)
    {
        Soldier figure = characters.Figure;
        figure.Reset();
        var world = new CollisionWorld([]);
        for (int i = 0; i < 90; i++)
        {
            figure.Act(new SoldierMotion(Vector3.Zero, 0f) { Crouch = kneels }, 1f / 60f, world);
        }

        DynamicModel body = figure.Models[0];
        // From the side, or kneeling looks like a short man standing.
        var turn = Matrix4x4.CreateRotationY(kneels ? KneelingYaw : 0f);
        var corners = new List<Vector3>();
        foreach (ModelPrimitivePart part in characters.Models[body.ModelIndex].LodLevels[^1].Parts)
        {
            foreach (uint index in part.Indices)
            {
                Vector3 at = part.Vertices[(int)index].Position;
                SkinInfluence skin = part.Influences[index];
                Vector3 posed = (Vector3.Transform(at, body.Matrices[skin.Joint0]) * skin.Weights.X)
                    + (Vector3.Transform(at, body.Matrices[skin.Joint1]) * skin.Weights.Y)
                    + (Vector3.Transform(at, body.Matrices[skin.Joint2]) * skin.Weights.Z)
                    + (Vector3.Transform(at, body.Matrices[skin.Joint3]) * skin.Weights.W);
                posed = Vector3.Transform(posed, turn);
                corners.Add(new Vector3(posed.X, -posed.Y, posed.Z));
            }
        }

        return [.. corners];
    }

    // From its left, so that the barrel points into the picture and away from the edge of the screen.
    private static Vector3[] SideOf(IReadOnlyList<LoadedModelAsset> models, FirstPersonWeapon gun)
    {
        var corners = new List<Vector3>();
        foreach (DynamicModel moving in gun.Models.Skip(1))
        {
            foreach (ModelPrimitivePart part in models[moving.ModelIndex].LodLevels[0].Parts)
            {
                foreach (uint index in part.Indices)
                {
                    Vector3 at = part.Vertices[(int)index].Position;
                    corners.Add(new Vector3(at.Z, -at.Y, -at.X));
                }
            }
        }

        return [.. corners];
    }

    // Softly lit and with a dark rim. The colour comes when it is drawn on the screen.
    private static RawPicture Fill(Vector3[] corners, float pixelsPerMeter, float rim)
    {
        int margin = (int)MathF.Ceiling(rim) + 1;
        Vector3 min = corners.Aggregate(Vector3.Min);
        Vector3 size = (corners.Aggregate(Vector3.Max) - min) * pixelsPerMeter;
        int width = (int)MathF.Ceiling(size.X) + (2 * margin);
        int height = (int)MathF.Ceiling(size.Y) + (2 * margin);
        int across = width * Samples;
        int down = height * Samples;
        var depth = new float[across * down];
        var shade = new float[across * down];
        Array.Fill(depth, float.NegativeInfinity);

        Vector3 OnPicture(Vector3 corner) => (((corner - min) * pixelsPerMeter) + new Vector3(margin, margin, 0f)) * Samples;
        for (int i = 0; i < corners.Length; i += 3)
        {
            Vector3 a = OnPicture(corners[i]);
            Vector3 b = OnPicture(corners[i + 1]);
            Vector3 c = OnPicture(corners[i + 2]);
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (MathF.Abs(normal.Z) < 1e-6f)
            {
                continue;
            }

            float lit = 0.6f + (0.4f * MathF.Max(0f, Vector3.Dot(Vector3.Normalize(normal * MathF.Sign(normal.Z)), Light)));
            int left = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X)));
            int right = Math.Min(across - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
            int top = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y)));
            int bottom = Math.Min(down - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
            for (int y = top; y <= bottom; y++)
            {
                for (int x = left; x <= right; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float ofB = (((p.X - a.X) * (c.Y - a.Y)) - ((p.Y - a.Y) * (c.X - a.X))) / normal.Z;
                    float ofC = (((b.X - a.X) * (p.Y - a.Y)) - ((b.Y - a.Y) * (p.X - a.X))) / normal.Z;
                    float at = a.Z + (ofB * (b.Z - a.Z)) + (ofC * (c.Z - a.Z));
                    int to = (y * across) + x;
                    if (ofB >= 0f && ofC >= 0f && ofB + ofC <= 1f && at > depth[to])
                    {
                        depth[to] = at;
                        shade[to] = lit;
                    }
                }
            }
        }

        var cover = new float[width * height];
        var tone = new float[width * height];
        for (int i = 0; i < shade.Length; i++)
        {
            int to = (i / across / Samples * width) + (i % across / Samples);
            cover[to] += shade[i] > 0f ? 1f / (Samples * Samples) : 0f;
            tone[to] += shade[i] / (Samples * Samples);
        }

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float around = 0f;
                for (int v = Math.Max(0, y - margin); v <= Math.Min(height - 1, y + margin); v++)
                {
                    for (int u = Math.Max(0, x - margin); u <= Math.Min(width - 1, x + margin); u++)
                    {
                        float near = Math.Clamp(rim + 0.5f - Vector2.Distance(new(u, v), new(x, y)), 0f, 1f);
                        around = MathF.Max(around, near * cover[(v * width) + u]);
                    }
                }

                int from = (y * width) + x;
                float opacity = cover[from] + ((1f - cover[from]) * around * RimOpacity);
                byte light = opacity > 0f ? (byte)(255f * tone[from] / opacity) : (byte)0;
                rgba[from * 4] = rgba[(from * 4) + 1] = rgba[(from * 4) + 2] = light;
                rgba[(from * 4) + 3] = (byte)(255f * opacity);
            }
        }

        return new RawPicture(width, height, rgba);
    }
}
