using Dustline.Engine.Physics;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Engine.Rendering;

/// <summary>
/// Backend-agnostic snapshot of scene state required to draw one frame.
/// </summary>
/// <param name="Camera">Active first-person camera for this frame.</param>
/// <param name="CollisionBoxes">Static world collision boxes available for preview or debug visualization.</param>
/// <param name="DynamicModels">Models that move, such as characters and what they carry.</param>
public readonly record struct RenderFrameState(
    FirstPersonCamera Camera,
    IReadOnlyList<AxisAlignedBox> CollisionBoxes,
    DynamicModel[]? DynamicModels = null)
{
    /// <summary>Flashes, smoke, holes and the crosshair, drawn over the scene in this order.</summary>
    public ArraySegment<EffectSprite> Sprites { get; init; }

    /// <summary>Vertical field of view in radians for models that belong to the viewer. 0 uses the camera's.</summary>
    public float ViewModelFieldOfViewRadians { get; init; }

    /// <summary>Whether the air is left out, as in a picture from high above.</summary>
    public bool IsHazeless { get; init; }

    /// <summary>The HUD or a menu, drawn over everything in this order.</summary>
    public ArraySegment<OverlayQuad> Overlay { get; init; }
}
