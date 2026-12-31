using System.Numerics;
using Dustline.Game.Characters.Hands;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>
/// What everything does while a gun is loaded: the gun turns over, the magazine comes out, the hand fetches a full one,
/// and if the gun was dry it works the bolt. Shells go in one by one.
/// </summary>
/// <param name="Part">How far the reload is, from 0 to 1. 0 while there is none.</param>
/// <param name="IsDry">Whether the last round was gone.</param>
/// <param name="Tilt">How far the gun is turned over for shells, from 0 to 1.</param>
/// <param name="Gun">How this gun is loaded.</param>
/// <remarks>The timing is that of <c>Reload</c> in <c>GameInRust/native/src/arms.rs</c>, whose sounds fit it.</remarks>
internal readonly record struct ReloadMotion(float Part, bool IsDry, float Tilt, WeaponDefinition Gun)
{
    /// <summary>When an empty pistol's slide runs home.</summary>
    public const float SlideHome = 0.725f;

    /// <summary>When an empty shotgun's bolt runs home.</summary>
    public const float ShellBoltHome = 0.8f;

    private const float ClearUnits = 0.035f;

    private bool IsPistol => Gun.Feed == WeaponFeed.Pistol;

    private bool IsShells => Gun.Feed == WeaponFeed.Shells;

    /// <summary>The empty magazine is thrown out with a turn of the gun while the hand already fetches the next one.</summary>
    private bool Flicks => Gun.DropsMagazine && IsDry;

    private float At(float from, float to) => Ramp(Part, from, to);

    /// <summary>The gun comes up and turns over to be loaded.</summary>
    public float Lift => IsShells ? Ramp(Tilt, 0f, 1f)
        : IsPistol ? At(0f, 0.2f) - (IsDry ? At(0.76f, 0.97f) : At(0.7f, 0.94f))
        : At(0f, 0.24f) - (IsDry ? At(0.84f, 1f) : At(0.75f, 1f));

    /// <summary>The turn of the gun that throws the empty magazine out.</summary>
    public float Fling => Flicks ? At(0.02f, 0.09f) - At(0.12f, 0.26f) : 0f;

    /// <summary>How far the left hand has the bolt back, or the jolt when it slaps the catch.</summary>
    public float Rack => IsDry && !IsShells && !IsPistol ? At(0.765f, 0.82f) - At(0.82f, 0.86f) : 0f;

    /// <summary>The jolt when an empty pistol's slide runs home.</summary>
    public float Snap => IsPistol && IsDry ? At(0.725f, 0.745f) - At(0.745f, 0.84f) : 0f;

    /// <summary>The jolt when the magazine or a shell goes home.</summary>
    public float Seat
    {
        get
        {
            if (IsShells)
            {
                return At(0.62f, 0.7f) - At(0.7f, 0.9f);
            }

            float at = IsPistol ? 0.63f : IsDry ? 0.66f : 0.7f;
            return At(at - 0.04f, at) - At(at, at + 0.1f);
        }
    }

    /// <summary>How far the magazine has moved, and how it tips.</summary>
    public (Vector3 Move, Quaternion Tip) Magazine()
    {
        if (IsShells && Part < 0.38f)
        {
            // The next shell only shows once the hand has fetched it.
            return (Vector3.Zero, Quaternion.Identity);
        }

        if (IsPistol)
        {
            if (Part >= 0.33f)
            {
                return FromBelt();
            }

            // The empty one drops out by itself. It is out of the picture before the next one enters.
            float drop = MathF.Max(0f, (Part - 0.215f) / 0.1f);
            return (Well * ((0.1f * drop) + (0.9f * drop * drop)), Quaternion.Identity);
        }

        if (Flicks && Part < 0.33f)
        {
            float fall = MathF.Max(0f, (Part - 0.06f) / 0.12f);
            return (new Vector3(-0.12f * fall, (-0.25f * fall) - (0.7f * fall * fall), 0.03f * fall),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f * MathF.Min(fall, 3f)));
        }

        return InHand();
    }

    /// <summary>
    /// The left hand: from its place on the gun to the magazine, out with it, back with a full one, to the bolt if the
    /// gun was dry, and home. Also how much of it is still at its place.
    /// </summary>
    public (HandHold Hand, float AtHome) LeftHand(
        in HandHold home, in HandHold magazine, HandHold? bolt, in FingerAngles open, Vector3 magazinePivot)
    {
        HandHold? handle = IsDry && !IsShells ? bolt : null;
        (Vector3 move, Quaternion turn) = IsPistol ? FromBelt() : InHand();
        HandHold onMagazine = magazine;
        if (IsPistol)
        {
            // It cups the magazine from below. Turned about it, the wrist stays straighter while the gun is raised.
            var pivot = new Vector3(0f, -0.14f, 0.14f);
            Quaternion cupped = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.35f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.52f);
            onMagazine.Place = pivot + Vector3.Transform(magazine.Place - pivot, cupped);
            onMagazine.Turn = cupped * magazine.Turn;
        }

        onMagazine.Place = magazinePivot + move + Vector3.Transform(onMagazine.Place - magazinePivot, turn);
        onMagazine.Turn = turn * onMagazine.Turn;

        // How far the hand is on each way, and how firmly it holds what it has.
        float go;
        float work = 0f;
        float back;
        float firm;
        if (IsShells)
        {
            go = Ramp(Tilt, 0f, 1f);
            back = 0f;
            firm = 1f - Ramp(Tilt, 0f, 0.3f) + At(0.26f, 0.37f) - At(0.68f, 0.76f);
        }
        else if (IsPistol)
        {
            go = At(0.03f, 0.27f);
            back = At(0.68f, 0.87f);
            firm = 1f - At(0f, 0.06f) + At(0.83f, 0.92f) + At(0.2f, 0.28f) - At(0.64f, 0.7f);
        }
        else if (handle is not null)
        {
            go = At(0.04f, 0.19f);
            work = At(0.68f, 0.755f);
            back = At(0.87f, 0.975f);
            firm = 1f - At(0f, 0.05f) + At(0.955f, 1f) + At(0.17f, 0.225f) - At(0.665f, 0.695f) + At(0.74f, 0.768f) - At(0.85f, 0.88f);
        }
        else
        {
            go = At(0.04f, 0.19f);
            back = At(0.735f, 0.93f);
            firm = 1f - At(0f, 0.05f) + At(0.9f, 0.98f) + At(0.17f, 0.225f) - At(0.7f, 0.75f);
        }

        firm = Math.Clamp(firm, 0f, 1f);
        HandHold hand = HandHold.Mix(home, onMagazine, go);
        FingerAngles fingers = go < 0.5f ? home.Fingers : magazine.Fingers;
        if (handle is HandHold catchHold)
        {
            hand = HandHold.Mix(hand, catchHold, work);
            hand.Place += (Gun.SlapsBolt ? new Vector3(0.017f, 0f, 0f) : new Vector3(0f, 0f, FirstPersonWeapon.HandleTravel)) * Rack;
            fingers = work > 0.5f ? catchHold.Fingers : fingers;
        }

        hand = HandHold.Mix(hand, home, back);
        fingers = back > 0.5f ? home.Fingers : fingers;

        // Ways between things swing out to the side, and an open hand keeps a little clear of what it leaves or takes.
        static float Arc(float part) => MathF.Sin(part * MathF.PI);
        hand.Place += (new Vector3(-0.06f, -0.035f, 0.02f) * (Arc(go) + Arc(work) + Arc(back)))
            - (Vector3.Transform(Vector3.UnitY, hand.Turn) * (ClearUnits * (1f - firm)));
        hand.Fingers = FingerAngles.Mix(open, fingers, firm);
        return (hand, MathF.Max(1f - go, back));
    }

    private Vector3 Well => new(Gun.MagazineWell);

    /// <summary>The way of a rifle's magazine or a shell while the hand has it.</summary>
    private (Vector3 Move, Quaternion Tip) InHand()
    {
        float away = Flicks ? 1f - At(0.36f, 0.66f)
            : IsShells ? At(0f, 0.36f) - At(0.42f, 0.7f)
            : At(0.22f, 0.43f) - (IsDry ? At(0.48f, 0.67f) : At(0.5f, 0.72f));
        return (new Vector3(-0.075f, -0.48f, 0.086f) * away,
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, Gun.MagazineTip * Ramp(away, 0f, 0.5f)));
    }

    /// <summary>The way of a pistol's next magazine: up from the belt into view, below the grip, and home.</summary>
    private (Vector3 Move, Quaternion Tip) FromBelt()
    {
        float up = At(0.3f, 0.5f);
        float home = At(0.54f, 0.63f);
        Vector3 way = Vector3.Lerp(new Vector3(-0.42f, -0.62f, 0.2f), Well * 0.2f, up) + (new Vector3(-0.05f, 0f, 0.03f) * MathF.Sin(up * MathF.PI));
        return (way * (1f - home), Euler(new Vector3(0.35f, 0f, -0.45f) * (1f - up)));
    }
}
