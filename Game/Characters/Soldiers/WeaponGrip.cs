using Dustline.Engine.Core;
using Dustline.Game.Characters.Hands;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>How both hands close around a weapon: spread, three bends and roll in degrees for thumb to little finger.</summary>
public sealed class WeaponGrip
{
    public float[][] Left { get; init; } = [];

    public float[][] Right { get; init; } = [];

    /// <summary>The left hand on the magazine.</summary>
    public float[][] Magazine { get; init; } = [];

    /// <summary>The left hand on its way there.</summary>
    public float[][] Open { get; init; } = [];

    /// <summary>How far each palm lies from its place on the rifle's model. See <see cref="PalmOffset"/>.</summary>
    public float[] LeftOffset { get; init; } = new float[PalmOffset.Numbers];

    public float[] RightOffset { get; init; } = new float[PalmOffset.Numbers];

    public float[] MagazineOffset { get; init; } = new float[PalmOffset.Numbers];

    /// <summary>A hand that holds nothing.</summary>
    public float[][] Relaxed { get; init; } = [];

    public static WeaponGrip Load(string filePath) => JsonConfigurationLoader.Load<WeaponGrip>(filePath, static (grip, path) =>
    {
        Check(grip.Left, nameof(Left), path);
        Check(grip.Right, nameof(Right), path);
        Check(grip.Magazine, nameof(Magazine), path);
        Check(grip.Open, nameof(Open), path);
        Check(grip.Relaxed, nameof(Relaxed), path);
        foreach (var (offset, field) in new[] { (grip.LeftOffset, nameof(LeftOffset)), (grip.RightOffset, nameof(RightOffset)), (grip.MagazineOffset, nameof(MagazineOffset)) })
        {
            if (!PalmOffset.IsValid(offset))
            {
                throw new ConfigurationValidationException(path, field, "Needs three distances within 200 mm and three turns within 180 degrees.");
            }
        }
    });

    private static void Check(float[][]? fingers, string field, string path)
    {
        if (!FingerAngles.IsValid(fingers))
        {
            throw new ConfigurationValidationException(path, field, "Needs five fingers with five angles each, within [-180, 180] degrees.");
        }
    }
}
