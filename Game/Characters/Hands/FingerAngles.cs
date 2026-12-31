using System.Runtime.CompilerServices;

namespace Dustline.Game.Characters.Hands;

/// <summary>Spread, three bends and roll in degrees for the thumb and four fingers. A value, so mixing allocates nothing.</summary>
[InlineArray(FingerCount * AnglesPerFinger)]
public struct FingerAngles
{
    public const int FingerCount = 5;
    public const int AnglesPerFinger = 5;

    private float _first;

    public static FingerAngles From(float[][] fingers)
    {
        FingerAngles angles = default;
        for (int i = 0; i < FingerCount * AnglesPerFinger; i++)
        {
            angles[i] = fingers[i / AnglesPerFinger][i % AnglesPerFinger];
        }

        return angles;
    }

    /// <summary>Whether <paramref name="fingers"/> holds five fingers with five sensible angles each.</summary>
    public static bool IsValid(float[][]? fingers) => fingers?.Length == FingerCount
        && fingers.All(finger => finger?.Length == AnglesPerFinger && finger.All(angle => angle is >= -180f and <= 180f));

    public static FingerAngles Mix(in FingerAngles from, in FingerAngles to, float amount)
    {
        FingerAngles mixed = default;
        for (int i = 0; i < FingerCount * AnglesPerFinger; i++)
        {
            mixed[i] = from[i] + ((to[i] - from[i]) * amount);
        }

        return mixed;
    }
}
