using System.Numerics;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Game.World;

/// <summary>
/// A short film in the level itself. The way in shows the place and the goals and drops into the player's own eyes.
/// The way out follows the helicopter.
/// </summary>
/// <remarks>Ported from <c>intro_camera</c> and <c>outro_camera</c> in <c>GameInRust/native/src/story.rs</c>.</remarks>
public sealed class RaidScene
{
    private const float DropSeconds = 2.3f;
    private const float ClosingSeconds = 10f;
    private const float SkippableAfterSeconds = 0.4f;
    private const float WidescreenAspect = 16f / 9f;
    private const float FadeSeconds = 0.5f;
    // From above and behind the player.
    private static readonly Vector3 DropFrom = new(1.2f, 3.4f, 6.5f);

    private readonly RaidPlan _plan;
    private readonly float _shotSeconds;

    private RaidScene(RaidPlan plan, bool isOpening)
    {
        _plan = plan;
        IsOpening = isOpening;
        _shotSeconds = plan.Opening.Sum(shot => shot.Seconds);
    }

    public static RaidScene Opening(RaidPlan plan) => new(plan, isOpening: true);

    public static RaidScene Closing(RaidPlan plan) => new(plan, isOpening: false);

    /// <summary>Whether this is the way in.</summary>
    public bool IsOpening { get; }

    public float Seconds { get; private set; }

    /// <summary>The whole length.</summary>
    public float Length => IsOpening ? _shotSeconds + DropSeconds : ClosingSeconds;

    public bool IsOver => Seconds >= Length;

    /// <summary>How far the black bars above and below are closed, from 0 to 1.</summary>
    public float Bars => Math.Clamp((Length - Seconds) / FadeSeconds, 0f, 1f);

    /// <summary>Whether the first picture, of the whole place, is up.</summary>
    public bool ShowsPlace => IsOpening && _plan.Opening.Length > 0 && Seconds < _plan.Opening[0].Seconds;

    /// <summary>How dark the picture is. The last moment of the way out fades.</summary>
    public float Darkness => IsOpening ? Math.Clamp(1f - (Seconds / FadeSeconds), 0f, 1f) : Math.Clamp(1f - ((Length - Seconds) / FadeSeconds), 0f, 1f);

    internal void Update(float deltaSeconds, bool isSkipped) =>
        Seconds = isSkipped && Seconds > SkippableAfterSeconds ? Length : Seconds + deltaSeconds;

    /// <summary>What it is seen through now.</summary>
    /// <param name="eye">The player's own view, into which the way in leads.</param>
    /// <param name="helicopter">Middle of the helicopter, which the way out follows.</param>
    /// <param name="room">How far one can see from a point along a direction, up to a limit.</param>
    internal FirstPersonCamera CreateCamera(in FirstPersonCamera eye, Vector3 helicopter, Func<Vector3, Vector3, float, float> room)
    {
        if (!IsOpening)
        {
            Vector3 place = ToVector(_plan.ClosingFrom) + new Vector3(0f, Smooth(Seconds / 8f) * 3f, 0f);
            return LookAt(place, helicopter, 50f);
        }

        float at = Seconds;
        foreach (RaidPlan.Shot shot in _plan.Opening)
        {
            if (at < shot.Seconds)
            {
                return LookAt(ToVector(shot.From) + (ToVector(shot.Slide) * at), ToVector(shot.To), shot.ViewDegrees);
            }

            at -= shot.Seconds;
        }

        float share = Smooth(at / DropSeconds);
        Quaternion facing = Quaternion.CreateFromYawPitchRoll(-eye.YawRadians, eye.PitchRadians, 0f);
        Vector3 out_ = Vector3.Transform(DropFrom, facing);
        float length = out_.Length();
        Vector3 way = out_ / length;
        // No farther than whatever stands behind the player allows.
        float free = Math.Clamp(room(eye.WorldPosition, way, length) - 0.4f, 0f, length);
        Vector3 from = eye.WorldPosition + (way * (free * (1f - share)));
        return new FirstPersonCamera(new Vector2(from.X, from.Z), from.Y, eye.YawRadians,
            float.Lerp(FocalScaleOf(50f), eye.HorizontalFocalScale, share), pitchRadians: eye.PitchRadians - (0.3f * (1f - share)));
    }

    private static FirstPersonCamera LookAt(Vector3 from, Vector3 to, float viewDegrees)
    {
        Vector3 way = to - from;
        return new FirstPersonCamera(new Vector2(from.X, from.Z), from.Y, MathF.Atan2(way.X, -way.Z), FocalScaleOf(viewDegrees),
            pitchRadians: MathF.Atan2(way.Y, new Vector2(way.X, way.Z).Length()));
    }

    private static float FocalScaleOf(float viewDegrees) => 1f / (2f * WidescreenAspect * MathF.Tan(float.DegreesToRadians(viewDegrees) / 2f));

    private static Vector3 ToVector(float[] values) => new(values[0], values[1], values[2]);

    private static float Smooth(float value)
    {
        float t = Math.Clamp(value, 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}
