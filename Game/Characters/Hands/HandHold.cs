using System.Numerics;
using Dustline.Engine.Animation;

namespace Dustline.Game.Characters.Hands;

/// <summary>A palm somewhere, X along the fingers and Y out of the skin, and how its fingers bend.</summary>
public record struct HandHold(Vector3 Place, Quaternion Turn, FingerAngles Fingers)
{
    public readonly BoneTransform Palm => new(Place, Turn, 1f);

    public static HandHold Mix(in HandHold from, in HandHold to, float amount) => new(
        Vector3.Lerp(from.Place, to.Place, amount),
        Quaternion.Slerp(from.Turn, to.Turn, amount),
        FingerAngles.Mix(from.Fingers, to.Fingers, amount));
}
