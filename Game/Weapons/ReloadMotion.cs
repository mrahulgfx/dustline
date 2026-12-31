using System.Numerics;
using Dustline.Game.Characters.Hands;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>
/// What everything does during a magazine change: the gun turns over, the magazine comes out, the hand fetches a full
/// one, and if the gun was dry it slaps the bolt catch.
/// </summary>
/// <param name="Part">How far the reload is, from 0 to 1. 0 while there is none.</param>
/// <param name="IsDry">Whether the last round was gone. The empty magazine is then thrown out with a turn of the gun.</param>
/// <remarks>The timing is ported from the rifles in <c>GameInRust/native/src/arms.rs</c>, whose sounds fit it.</remarks>
internal readonly record struct ReloadMotion(float Part, bool IsDry)
{
    private const float ClearMeters = 0.035f;

    private float At(float from, float to) => Ramp(Part, from, to);

    /// <summary>The gun comes up and turns over to be loaded.</summary>
    public float Lift => At(0f, 0.24f) - (IsDry ? At(0.84f, 1f) : At(0.75f, 1f));

    /// <summary>The turn of the gun that throws the empty magazine out.</summary>
    public float Fling => IsDry ? At(0.02f, 0.09f) - At(0.12f, 0.26f) : 0f;

    /// <summary>The jolt when the bolt runs home.</summary>
    public float Slap => IsDry ? At(0.765f, 0.82f) - At(0.82f, 0.86f) : 0f;

    /// <summary>The jolt when the magazine goes home.</summary>
    public float Seat
    {
        get
        {
            float at = IsDry ? 0.66f : 0.7f;
            return At(at - 0.04f, at) - At(at, at + 0.1f);
        }
    }

    /// <summary>How far the magazine has moved, and how it tips.</summary>
    public (Vector3 Move, Quaternion Tip) Magazine(float tip)
    {
        if (IsDry && Part < 0.33f)
        {
            float fall = MathF.Max(0f, (Part - 0.06f) / 0.12f);
            return (new Vector3(-0.12f * fall, (-0.25f * fall) - (0.7f * fall * fall), 0.03f * fall),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f * MathF.Min(fall, 3f)));
        }

        return InHand(tip);
    }

    /// <summary>
    /// The left hand: from its place on the gun to the magazine, out with it, back with a full one, to the bolt
    /// catch if the gun was dry, and home. Also how much of it is still at its place.
    /// </summary>
    public (HandHold Hand, float AtHome) LeftHand(
        in HandHold home, in HandHold magazine, in HandHold boltCatch, in FingerAngles open, Vector3 magazinePivot, float tip)
    {
        (Vector3 move, Quaternion turn) = InHand(tip);
        HandHold onMagazine = magazine with
        {
            Place = magazinePivot + move + Vector3.Transform(magazine.Place - magazinePivot, turn),
            Turn = turn * magazine.Turn
        };

        // How far the hand is on each way, and how firmly it holds what it has.
        float go = At(0.04f, 0.19f);
        float bolt = IsDry ? At(0.68f, 0.755f) : 0f;
        float back = IsDry ? At(0.87f, 0.975f) : At(0.735f, 0.93f);
        float firm = 1f - At(0f, 0.05f) + At(0.17f, 0.225f);
        firm += IsDry
            ? At(0.955f, 1f) - At(0.665f, 0.695f) + At(0.74f, 0.768f) - At(0.85f, 0.88f)
            : At(0.9f, 0.98f) - At(0.7f, 0.75f);
        firm = Math.Clamp(firm, 0f, 1f);

        HandHold hand = HandHold.Mix(home, onMagazine, go);
        FingerAngles fingers = go < 0.5f ? home.Fingers : magazine.Fingers;
        if (IsDry)
        {
            hand = HandHold.Mix(hand, boltCatch, bolt);
            hand.Place += Vector3.UnitX * (0.017f * Slap);
            fingers = bolt > 0.5f ? boltCatch.Fingers : fingers;
        }

        hand = HandHold.Mix(hand, home, back);
        fingers = back > 0.5f ? home.Fingers : fingers;

        // Ways between things swing out to the side, and an open hand keeps a little clear of what it leaves or takes.
        static float Arc(float part) => MathF.Sin(part * MathF.PI);
        hand.Place += (new Vector3(-0.06f, -0.035f, 0.02f) * (Arc(go) + Arc(bolt) + Arc(back)))
            - (Vector3.Transform(Vector3.UnitY, hand.Turn) * (ClearMeters * (1f - firm)));
        hand.Fingers = FingerAngles.Mix(open, fingers, firm);
        return (hand, MathF.Max(1f - go, back));
    }

    /// <summary>The way of the magazine while the hand has it.</summary>
    private (Vector3 Move, Quaternion Tip) InHand(float tip)
    {
        float away = IsDry ? 1f - At(0.36f, 0.66f) : At(0.22f, 0.43f) - At(0.5f, 0.72f);
        return (new Vector3(-0.075f, -0.48f, 0.086f) * away,
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, tip * Ramp(away, 0f, 0.5f)));
    }
}
