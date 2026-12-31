using System.Numerics;
using Dustline.Engine.Resources.Models;
namespace Dustline.Engine.Scene;

/// <summary>One shared model and its static world transforms, in metres.</summary>
public sealed record ModelInstances(LoadedModelAsset Model, Matrix4x4[] Worlds)
{
    /// <summary>The camera's far plane: props without a budget of their own are drawn up to it.</summary>
    public const float DefaultMaxDistanceMeters = 400f;

    /// <summary>Instances further from the camera than this are not drawn.</summary>
    public float MaxDistanceMeters { get; init; } = DefaultMaxDistanceMeters;
}
