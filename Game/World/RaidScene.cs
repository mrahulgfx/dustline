using System.Numerics;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Game.World;

/// <summary>
/// A film of the raid. The way in has the briefing at the headquarters, the place with the goals, and the truck that brings
/// Kestrel, and drops into the player's own eyes. The way out follows the helicopter.
/// </summary>
/// <remarks>The place and the way out are ported from <c>intro_camera</c> and <c>outro_camera</c> in <c>GameInRust/native/src/story.rs</c>.</remarks>
public sealed class RaidScene
{
    private const float DropSeconds = 2.3f;
    // From here on the player would look at the inside of Kestrel's head.
    private const float BodySeconds = 1.3f;
    private const float ClosingSeconds = 10f;
    private const float SkippableAfterSeconds = 0.4f;
    private const float WidescreenAspect = 16f / 9f;
    private const float FadeSeconds = 0.5f;
    private const float FadeBetweenSeconds = 0.35f;
    // Nobody speaks on the cut.
    private const float SpeaksAfterSeconds = 0.25f;
    private const float LastWordAfterSeconds = 2.6f;
    // From above and behind the player.
    private static readonly Vector3 DropFrom = new(1.2f, 3.4f, 6.5f);

    private readonly RaidPlan _plan;
    private readonly RaidCast? _cast;
    // The way in: when the briefing, the place and the truck are over.
    private readonly float _briefed;
    private readonly float _shown;
    private readonly float _arrived;

    private RaidScene(RaidPlan plan, RaidCast? cast, bool isOpening)
    {
        _plan = plan;
        _cast = cast;
        IsOpening = isOpening;
        _briefed = cast is null ? 0f : plan.Headquarters!.Shots.Sum(shot => shot.Seconds);
        _shown = _briefed + plan.Opening.Sum(shot => shot.Seconds);
        _arrived = _shown + (cast is null ? 0f : RaidCast.ArrivalSeconds);
    }

    /// <param name="plan">Its pictures.</param>
    /// <param name="cast">The people of the briefing and the arrival. Without them only the place is shown.</param>
    public static RaidScene Opening(RaidPlan plan, RaidCast? cast = null) => new(plan, cast, isOpening: true);

    public static RaidScene Closing(RaidPlan plan) => new(plan, null, isOpening: false);

    /// <summary>Whether this is the way in.</summary>
    public bool IsOpening { get; }

    public float Seconds { get; private set; }

    /// <summary>The whole length.</summary>
    public float Length => IsOpening ? _arrived + DropSeconds : ClosingSeconds;

    public bool IsOver => Seconds >= Length;

    /// <summary>Whether the headquarters are up.</summary>
    public bool IsInBriefing => IsOpening && Seconds < _briefed;

    /// <summary>Whether the truck brings Kestrel.</summary>
    public bool IsArriving => IsOpening && Seconds >= _shown && Seconds < _arrived;

    /// <summary>Whether Kestrel stands where the player is about to see from.</summary>
    internal bool IsDropping => IsOpening && _cast is not null && Seconds >= _arrived && Seconds < _arrived + BodySeconds;

    /// <summary>Time since the part that is up began.</summary>
    internal float PartSeconds => Seconds - (!IsOpening || IsInBriefing ? 0f : Seconds < _shown ? _briefed : Seconds < _arrived ? _shown : _arrived);

    /// <summary>Which picture of the briefing is up.</summary>
    internal int ShotNumber => PictureAt(_plan.Headquarters!.Shots, Seconds).Index;

    /// <summary>Time since the line that is up began.</summary>
    internal float LineSeconds => PictureAt(_plan.Headquarters!.Shots, Seconds).At - SpeaksAfterSeconds;

    /// <summary>What is said now, or null.</summary>
    public RaidPlan.RadioLine? Line
    {
        get
        {
            if (!IsOpening)
            {
                return _plan.ClosingLine is RaidPlan.RadioLine last && Seconds >= LastWordAfterSeconds && Seconds < LastWordAfterSeconds + last.Seconds ? last : null;
            }

            if (!IsInBriefing)
            {
                return null;
            }

            RaidPlan.RadioLine line = _plan.Headquarters!.Shots[ShotNumber].Line!;
            return LineSeconds >= 0f && LineSeconds < line.Seconds ? line : null;
        }
    }

    /// <summary>How far the black bars above and below are closed, from 0 to 1.</summary>
    public float Bars => Math.Clamp((Length - Seconds) / FadeSeconds, 0f, 1f);

    /// <summary>Whether the first picture of the whole place is up.</summary>
    public bool ShowsPlace => IsOpening && _plan.Opening.Length > 0 && Seconds >= _briefed && Seconds < _briefed + _plan.Opening[0].Seconds;

    /// <summary>How dark the picture is: at the beginning, from one part to the next, and at the very end.</summary>
    public float Darkness
    {
        get
        {
            if (!IsOpening)
            {
                return Math.Clamp(1f - ((Length - Seconds) / FadeSeconds), 0f, 1f);
            }

            float dark = 1f - (Seconds / FadeSeconds);
            if (_cast is not null)
            {
                float cut = MathF.Min(MathF.Abs(Seconds - _briefed), MathF.Min(MathF.Abs(Seconds - _shown), MathF.Abs(Seconds - _arrived)));
                dark = MathF.Max(dark, 1f - (cut / FadeBetweenSeconds));
            }

            return Math.Clamp(dark, 0f, 1f);
        }
    }

    /// <summary>Goes on. A skipped briefing leads to the place, and anything else to the end.</summary>
    /// <returns>Whether something was cut short.</returns>
    internal bool Update(float deltaSeconds, bool isSkipped)
    {
        if (isSkipped && PartSeconds > SkippableAfterSeconds)
        {
            Seconds = IsInBriefing ? _briefed : Length;
            return true;
        }

        Seconds += deltaSeconds;
        return false;
    }

    /// <summary>What it is seen through now.</summary>
    /// <param name="eye">The player's own view, into which the way in leads.</param>
    /// <param name="helicopter">Middle of the helicopter, which the way out follows.</param>
    /// <param name="room">How far one can see from a point along a direction, up to a limit.</param>
    /// <param name="ground">Height of the ground.</param>
    internal FirstPersonCamera CreateCamera(in FirstPersonCamera eye, Vector3 helicopter, Func<Vector3, Vector3, float, float> room, Func<Vector2, float> ground)
    {
        if (!IsOpening)
        {
            Vector3 place = ToVector(_plan.ClosingFrom) + new Vector3(0f, Smooth(Seconds / 8f) * 3f, 0f);
            return LookAt(place, helicopter, 50f);
        }

        if (Seconds < _shown)
        {
            RaidPlan.Shot[] shots = IsInBriefing ? _plan.Headquarters!.Shots : _plan.Opening;
            Vector3 origin = IsInBriefing ? RaidCast.Room : Vector3.Zero;
            (int index, float at) = PictureAt(shots, PartSeconds);
            return LookAt(origin + ToVector(shots[index].From) + (ToVector(shots[index].Slide) * at), origin + ToVector(shots[index].To), shots[index].ViewDegrees);
        }

        if (IsArriving)
        {
            return _cast!.ArrivalCamera(PartSeconds, ground);
        }

        float share = Smooth(PartSeconds / DropSeconds);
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

    private static (int Index, float At) PictureAt(RaidPlan.Shot[] shots, float seconds)
    {
        int index = 0;
        while (index < shots.Length - 1 && seconds >= shots[index].Seconds)
        {
            seconds -= shots[index++].Seconds;
        }

        return (index, seconds);
    }

    internal static FirstPersonCamera LookAt(Vector3 from, Vector3 to, float viewDegrees)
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
