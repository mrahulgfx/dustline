using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>
/// Chooses and mixes the recordings that fit what a soldier does: standing, aiming, kneeling, and walking,
/// running or creeping in any direction.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/rig.rs</c>.</remarks>
internal sealed class SoldierMovement
{
    private const float MovingSpeed = 0.2f;
    private const float RunFrom = 1.7f;
    private const float RunFully = 3.3f;
    private const float KneelSeconds = 0.65f;
    // Standing, the waist takes a turn up to this angle before the feet step round.
    private const float WaistTurnRadians = 0.75f;
    private const float StepRoundSeconds = 0.62f;
    // The recorded patrol scans through 260 degrees, too far for someone at ease.
    private const float ScanAmount = 0.48f;
    // The walks behind the sights were recorded in a deep crouch. Upright legs do not span such long steps.
    private const float BriskStride = 0.78f;

    private readonly MovementClips _clips;
    private readonly SoldierPoseMix _mix = new();
    private readonly SoldierPose _atEase = new();
    private readonly SoldierPose _shown = new();
    private readonly SoldierPose _held = new();
    private Vector2 _previous;
    private float _yaw;
    private float _clock;
    private float _way;
    private float _pace;
    private float _gait;
    private float _down;
    private float _cut;

    public SoldierMovement(MovementClips clips, float startSeconds)
    {
        _clips = clips;
        _clock = startSeconds;
    }

    /// <summary>Speed to the left and forwards in meters per second.</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The round of two steps, from 0 to 1. The left foot comes down at 0.</summary>
    public float Cycle { get; private set; }

    /// <summary>Getting anywhere (1) or standing (0).</summary>
    public float Pace => _pace;

    public float Standing => (1f - Low) * (1f - Pace);

    /// <summary>Weight of the directional run in the final pose.</summary>
    public float Running => _pace * _gait * (1f - Low);

    /// <summary>Length of the steps compared to the recorded ones.</summary>
    public float Stride { get; private set; } = 1f;

    /// <summary>The rifle's way from carried (0) to in the shoulder (1).</summary>
    public float Raise { get; private set; }

    /// <summary>How far down on a knee, from 0 to 1.</summary>
    public float Low { get; private set; }

    /// <summary>Where the feet of someone standing point. The body turns above them.</summary>
    public float FeetYaw { get; private set; }

    /// <summary>How far a turn on the spot has come, or 0 without one.</summary>
    public float Round { get; private set; }

    /// <summary>Whether that turn goes to the left.</summary>
    public bool RoundLeft { get; private set; }

    /// <summary>Moves on by one step and writes the mixed pose.</summary>
    /// <param name="motion">What the soldier does.</param>
    /// <param name="deltaSeconds">Time since the last step.</param>
    /// <param name="fresh">Whether there is nothing to blend from.</param>
    /// <param name="into">Receives the pose.</param>
    public void Update(in SoldierMotion motion, float deltaSeconds, bool fresh, SoldierPose into)
    {
        float Ease(float rate) => fresh ? 1f : MathF.Min(1f, deltaSeconds * rate);

        bool changesWay = Follow(motion, deltaSeconds, fresh);
        float speed = Velocity.Length();
        _clock += deltaSeconds;
        _pace += ((speed > MovingSpeed ? 1f : 0f) - _pace) * Ease(8f);
        _gait += (Smooth(speed, RunFrom, RunFully) - _gait) * Ease(6f);
        Raise += ((motion.AimPitchRadians is null ? 0f : 1f) - Raise) * Ease(7f);
        // The body goes down no faster than the feet find their places.
        float kneel = fresh ? 1f : deltaSeconds / KneelSeconds;
        _down += Math.Clamp((motion.Crouch ? 1f : 0f) - _down, -kneel, kneel);
        Low = Smooth(_down, 0f, 1f);

        _mix.Clear();
        AddStanding();
        AddMoving(speed, deltaSeconds, fresh);
        if (changesWay && !fresh)
        {
            // From one recording to a quite different one: the last pose fades out over the new one.
            _cut = 1f;
            _held.CopyFrom(_shown);
        }

        _mix.WriteTo(into);
        FlattenKneelingToes(into);
        _cut = fresh ? 0f : MathF.Max(0f, _cut - (deltaSeconds * 4f));
        if (_cut > 0f)
        {
            float held = Smooth(_cut, 0f, 1f);
            _mix.Clear();
            _mix.Add(_held, held);
            _mix.Add(into, 1f - held);
            _mix.WriteTo(into);
        }

        _shown.CopyFrom(into);
    }

    /// <summary>Works out speed, direction and how the feet stand. Returns whether the direction changed sharply.</summary>
    private bool Follow(in SoldierMotion motion, float deltaSeconds, bool fresh)
    {
        var place = new Vector2(motion.Position.X, motion.Position.Z);
        Vector2 moved = place - _previous;
        float waist = Wrap(_yaw - FeetYaw);
        _previous = place;
        _yaw = motion.YawRadians;

        (float sin, float cos) = MathF.SinCos(_yaw);
        Vector2 velocity = fresh || deltaSeconds <= 0f
            ? Vector2.Zero
            : new Vector2((cos * moved.X) - (sin * moved.Y), (sin * moved.X) + (cos * moved.Y)) / deltaSeconds;
        Velocity = fresh ? Vector2.Zero : Vector2.Lerp(Velocity, velocity, MathF.Min(1f, deltaSeconds * 12f));
        float speed = Velocity.Length();

        bool sharp = false;
        if (speed > 0.25f)
        {
            float way = MathF.Atan2(Velocity.X, Velocity.Y);
            sharp = MathF.Abs(Wrap(way - _way)) > 0.7f;
            _way = way;
        }

        if (fresh || speed > MovingSpeed)
        {
            // Walking off, the legs come round to where the body faces.
            FeetYaw = _yaw - (fresh ? 0f : waist * (1f - MathF.Min(1f, deltaSeconds * 10f)));
            Round = 0f;
            return sharp;
        }

        float off = Wrap(_yaw - FeetYaw);
        if (Round == 0f && MathF.Abs(off) > WaistTurnRadians)
        {
            Round = 0.001f;
            RoundLeft = off > 0f;
        }

        if (Round > 0f)
        {
            // Whatever is left to turn is shared over what is left of the step.
            float step = deltaSeconds / StepRoundSeconds;
            FeetYaw += off * MathF.Min(1f, step / MathF.Max(step, 1f - Round));
            Round += step;
            if (Round >= 1f)
            {
                Round = 0f;
            }
        }

        return sharp;
    }

    private void AddStanding()
    {
        float still = 1f - _pace;
        float up = still * (1f - Low);
        AddIdle(_clips.Crouch, still * Low * (1f - Raise));
        AddIdle(_clips.CrouchAim, still * Low * Raise);
        AddIdle(_clips.Aim, up * Raise);

        (SoldierPose from, SoldierPose to, float amount) = _clips.Idle.Around(RoundOf(_clips.Idle));
        _atEase.Hips = Vector3.Lerp(from.Hips, to.Hips, amount);
        for (int i = 0; i < _atEase.Turns.Length; i++)
        {
            _atEase.Turns[i] = Quaternion.Lerp(from.Turns[i], to.Turns[i], amount);
        }

        ref Quaternion head = ref _atEase.Turns[SoldierPose.Head];
        head = Quaternion.Slerp(Quaternion.Identity, head, ScanAmount);
        _mix.Add(_atEase, up * (1f - Raise));
    }

    private void AddMoving(float speed, float deltaSeconds, bool fresh)
    {
        // One of eight ways to go, or something between two of them.
        float eighth = _way / (MathF.Tau / MovementClips.Directions);
        eighth -= MovementClips.Directions * MathF.Floor(eighth / MovementClips.Directions);
        int first = (int)eighth % MovementClips.Directions;
        int second = (first + 1) % MovementClips.Directions;
        float part = eighth - MathF.Floor(eighth);

        // Patrolling, the rifle hangs across the body.
        float strolling = (1f - Raise) * Smooth(MathF.Cos(_way), 0.4f, 0.9f);
        float running = _gait * (1f - Low);
        float walking = MathF.Max(0f, 1f - Low - running);
        float brisk = walking * (1f - strolling);

        ReadOnlySpan<(MovementClips.Clip Clip, float Weight)> going =
        [
            (_clips.Stroll, walking * strolling),
            (_clips.Creep(first), Low * (1f - part)), (_clips.Creep(second), Low * part),
            (_clips.Run(first), running * (1f - part)), (_clips.Run(second), running * part),
            (_clips.Walk(first), brisk * (1f - part)), (_clips.Walk(second), brisk * part)
        ];
        float length = 0f;
        foreach ((MovementClips.Clip clip, float weight) in going)
        {
            length += clip.Travel.Length() * weight;
        }

        // The round advances with the ground covered, so a planted foot stays where it is.
        Stride = float.Lerp(1f, BriskStride, brisk);
        Cycle = (Cycle + (fresh ? 0f : speed * deltaSeconds / MathF.Max(0.5f, length * Stride))) % 1f;
        foreach ((MovementClips.Clip clip, float weight) in going)
        {
            _mix.Add(clip, Cycle, _pace * weight);
        }
    }

    // Kneeling, the toes bend and lie flat on the ground; the recording stands on their tips.
    private void FlattenKneelingToes(SoldierPose pose)
    {
        float amount = Low * (1f - _pace);
        if (amount <= 0f)
        {
            return;
        }

        static float Heading(Quaternion turn)
        {
            Vector3 side = Vector3.Transform(Vector3.UnitX, turn);
            return MathF.Atan2(side.Z, side.X);
        }

        for (int leg = 0; leg < 2; leg++)
        {
            int toe = SoldierPose.LeftToe + (leg * SoldierPose.BonesPerLeg);
            Quaternion was = pose.Turns[toe];
            Quaternion flat = _clips.Aim.Poses[0].Turns[toe];
            Quaternion turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Wrap(Heading(flat) - Heading(was))) * flat;
            pose.Turns[toe] = Quaternion.Slerp(was, turned, amount);
        }
    }

    private float RoundOf(MovementClips.Clip clip) => _clock / clip.Seconds % 1f;

    private void AddIdle(MovementClips.Clip clip, float weight) => _mix.Add(clip, RoundOf(clip), weight);

    internal static float Wrap(float radians) => MathF.IEEERemainder(radians, MathF.Tau);

    internal static float Smooth(float value, float from, float to)
    {
        float t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}
