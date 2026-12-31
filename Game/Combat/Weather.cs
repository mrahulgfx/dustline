using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Scene;

namespace Dustline.Game.Combat;

/// <summary>Rain or snow in the air around the viewer. Every drop follows from its number and the time, so nothing is stored.</summary>
internal sealed class Weather(LevelEnvironment environment, CollisionWorld world)
{
    /// <summary>The most sprites it adds.</summary>
    public const int Most = 1100;
    private const float WideMeters = 17f;
    private const float HighMeters = 11f;
    private static readonly Vector3 RainFalls = new(1.3f, -11.5f, 0.7f);
    private static readonly Vector3 SnowFalls = new(1.1f, -1.35f, 0.5f);

    /// <summary>Whether anything falls here.</summary>
    public static bool Falls(LevelEnvironment environment) => environment.Rain > 0f || environment.Snowfall > 0f;

    /// <summary>Adds what is in the air at this moment.</summary>
    /// <returns>How many sprites there are now.</returns>
    public int Add(in FirstPersonCamera camera, float seconds, EffectSprite[] sprites, int count)
    {
        bool isRain = environment.Rain > 0f;
        int many = (int)(Most * (isRain ? environment.Rain : environment.Snowfall));
        Vector3 falls = isRain ? RainFalls : SnowFalls;
        Vector3 eye = camera.WorldPosition;
        Vector3 forward = camera.Forward3D;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        Vector3 up = Vector3.Cross(right, forward);
        var low = new Vector3(eye.X - (WideMeters / 2f), eye.Y - (HighMeters * 0.4f), eye.Z - (WideMeters / 2f));
        float light = MathF.Min(1f, environment.Brightness);
        for (int i = 0; i < many; i++)
        {
            float pace = 0.8f + (0.4f * Part(i, 3));
            Vector3 at = new Vector3(Part(i, 0) * WideMeters, Part(i, 1) * HighMeters, Part(i, 2) * WideMeters) + (falls * (pace * seconds));
            if (!isRain)
            {
                // Flakes sway.
                at += new Vector3(MathF.Sin((seconds * 1.1f) + i), 0f, MathF.Cos((seconds * 0.9f) + (i * 1.7f))) * 0.35f;
            }

            at = low + new Vector3(Wrap(at.X - low.X, WideMeters), Wrap(at.Y - low.Y, HighMeters), Wrap(at.Z - low.Z, WideMeters));
            Vector3 to = at - eye;
            float distance = to.Length();
            // Not behind the viewer, not in their eye, and not under a roof or in the ground.
            if (Vector3.Dot(to, forward) < 0.4f || distance > WideMeters * 0.55f || world.FloorHeight(new Vector2(at.X, at.Z), 0f, at.Y + 60f) > at.Y)
            {
                continue;
            }

            float fades = 1f - (distance / (WideMeters * 0.55f));
            if (isRain)
            {
                Vector3 along = Vector3.Normalize(falls) * 0.24f;
                Vector3 across = Vector3.Normalize(Vector3.Cross(along, to)) * 0.0022f;
                sprites[count++] = new EffectSprite(at, 0f, across, EffectKind.Streak, along, 0f, new Vector4(new Vector3(0.30f, 0.34f, 0.38f) * (light * (0.25f + (0.75f * fades))), 1f));
            }
            else
            {
                float size = 0.011f + (0.011f * Part(i, 4));
                sprites[count++] = new EffectSprite(at, i, right * size, EffectKind.Smoke, up * size, 0f, new Vector4(new Vector3(0.86f, 0.90f, 0.96f) * light, 0.95f * MathF.Min(1f, fades * 2.5f)));
            }
        }

        return count;
    }

    private static float Wrap(float value, float length) => value - (MathF.Floor(value / length) * length);

    private static float Part(int number, int salt)
    {
        unchecked
        {
            uint n = ((uint)number * 374761393u) + ((uint)salt * 668265263u);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xffff) / 65536f;
        }
    }
}
