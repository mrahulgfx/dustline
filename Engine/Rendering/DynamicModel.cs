using System.Numerics;

namespace Dustline.Engine.Rendering;

/// <summary>A model that moves. The simulation rewrites it every step and the renderer only reads it.</summary>
/// <param name="ModelIndex">Which of the dynamic models given to the renderer to draw.</param>
/// <param name="Matrices">One world matrix for a rigid model, or one per joint for a skinned model.</param>
public sealed record DynamicModel(int ModelIndex, Matrix4x4[] Matrices)
{
    /// <summary>Middle of the model in world meters, for culling, detail and shadows.</summary>
    public Vector3 Centre { get; set; }

    /// <summary>Radius around <see cref="Centre"/> that holds the whole model.</summary>
    public required float RadiusMeters { get; init; }

    /// <summary>
    /// Belongs to the viewer, like the gun in their own hands: drawn in front of the world, never through a wall, and
    /// without a shadow.
    /// </summary>
    public bool IsViewModel { get; init; }
}
