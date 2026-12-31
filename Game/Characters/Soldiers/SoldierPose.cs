using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>Where the hips are and which way each recorded bone points, in the soldier's own space (Y up, facing +Z).</summary>
public sealed class SoldierPose
{
    /// <summary>The recorded bones, every one after its parent.</summary>
    public static readonly string[] Bones =
    [
        "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
        "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase"
    ];

    // Places of single bones in the list above.
    internal const int Spine = 1;
    internal const int Spine1 = 2;
    internal const int Chest = 3;
    internal const int Neck = 4;
    internal const int Head = 5;
    internal const int LeftShoulder = 6;
    internal const int RightShoulder = 10;
    internal const int LeftUpLeg = 14;
    internal const int LeftFoot = 16;
    internal const int LeftToe = 17;
    internal const int BonesPerLeg = 4;

    public Vector3 Hips { get; set; }

    public Quaternion[] Turns { get; } = new Quaternion[Bones.Length];

    public void CopyFrom(SoldierPose other)
    {
        Hips = other.Hips;
        other.Turns.CopyTo(Turns, 0);
    }
}
