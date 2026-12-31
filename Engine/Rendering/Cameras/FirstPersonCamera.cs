using System.Numerics;
using Dustline.Engine.Mathematics;

namespace Dustline.Engine.Rendering.Cameras;

/// <summary>
/// Backend-agnostic first-person camera defining world pose, planar segment clipping, and projection math.
/// </summary>
/// <remarks>
/// Uses Dustline's right-handed Y-up coordinate system (meters): +X right, +Y up, -Z forward at yaw = 0.
/// Both the temporary software geometry preview and future DirectX 12 renderers share this camera math
/// so projection and field-of-view stay consistent across backends.
/// </remarks>
public readonly record struct FirstPersonCamera
{
    /// <summary>Default near clipping plane distance in meters.</summary>
    public const float DefaultNearPlaneMeters = 0.08f;

    /// <summary>Default far clipping plane distance in meters.</summary>
    public const float DefaultFarPlaneMeters = 400f;

    /// <summary>Default horizontal focal length as a fraction of viewport width.</summary>
    public const float DefaultHorizontalFocalScale = 0.57f;

    /// <summary>
    /// Creates an immutable first-person camera snapshot.
    /// </summary>
    /// <param name="horizontalPosition">Camera position (X, Z) on the horizontal ground plane in meters.</param>
    /// <param name="eyeHeightMeters">Eye elevation above ground (Y = 0) in meters.</param>
    /// <param name="yawRadians">Horizontal look yaw in radians. Positive turns clockwise toward +X.</param>
    /// <param name="horizontalFocalScale">Focal length divided by viewport width (controls horizontal FOV).</param>
    /// <param name="nearPlaneMeters">Near clipping distance in meters. Must be positive.</param>
    /// <param name="farPlaneMeters">Far clipping distance in meters. Must exceed <paramref name="nearPlaneMeters"/>.</param>
    /// <param name="pitchRadians">Vertical look pitch in radians (positive looks up, negative looks down; clamped below +/- pi/2).</param>
    public FirstPersonCamera(
        Vector2 horizontalPosition,
        float eyeHeightMeters,
        float yawRadians,
        float horizontalFocalScale = DefaultHorizontalFocalScale,
        float nearPlaneMeters = DefaultNearPlaneMeters,
        float farPlaneMeters = DefaultFarPlaneMeters,
        float pitchRadians = 0f)
    {
        if (!float.IsFinite(horizontalFocalScale) || horizontalFocalScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(horizontalFocalScale), horizontalFocalScale, "Focal scale must be positive.");
        }

        if (!float.IsFinite(nearPlaneMeters) || nearPlaneMeters <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(nearPlaneMeters), nearPlaneMeters, "Near plane must be positive.");
        }

        if (!float.IsFinite(farPlaneMeters) || farPlaneMeters <= nearPlaneMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(farPlaneMeters), farPlaneMeters, "Far plane must exceed near plane.");
        }

        if (!float.IsFinite(pitchRadians))
        {
            throw new ArgumentOutOfRangeException(nameof(pitchRadians), pitchRadians, "Pitch angle must be finite.");
        }

        HorizontalPosition = horizontalPosition;
        EyeHeightMeters = eyeHeightMeters;
        YawRadians = yawRadians;
        PitchRadians = Math.Clamp(pitchRadians, -1.55f, 1.55f);
        HorizontalFocalScale = horizontalFocalScale;
        NearPlaneMeters = nearPlaneMeters;
        FarPlaneMeters = farPlaneMeters;
    }

    /// <summary>Camera position (X, Z) on the ground plane in meters.</summary>
    public Vector2 HorizontalPosition { get; }

    /// <summary>Camera height above ground (Y) in meters.</summary>
    public float EyeHeightMeters { get; }

    /// <summary>Camera position in 3D world meters (X, EyeHeight, Z).</summary>
    public Vector3 WorldPosition => new(HorizontalPosition.X, EyeHeightMeters, HorizontalPosition.Y);

    /// <summary>Horizontal look yaw in radians.</summary>
    public float YawRadians { get; }

    /// <summary>Vertical look pitch in radians (positive up, negative down).</summary>
    public float PitchRadians { get; }

    /// <summary>How far the view tips to its left side, in radians.</summary>
    public float RollRadians { get; init; }

    /// <summary>Focal length expressed as a multiplier of viewport width.</summary>
    public float HorizontalFocalScale { get; }

    /// <summary>Near clipping plane distance in meters.</summary>
    public float NearPlaneMeters { get; }

    /// <summary>Far clipping plane distance in meters.</summary>
    public float FarPlaneMeters { get; }

    /// <summary>Unit horizontal forward direction (X, Z).</summary>
    public Vector2 ForwardHorizontal => PlanarOrientation.GetForward(YawRadians);

    /// <summary>Unit horizontal right direction (X, Z).</summary>
    public Vector2 RightHorizontal => PlanarOrientation.GetRight(YawRadians);

    /// <summary>
    /// Computes the horizontal focal length in pixels for a viewport of <paramref name="viewportWidth"/> pixels.
    /// </summary>
    public float ComputeFocalLength(int viewportWidth) => viewportWidth * HorizontalFocalScale;

    /// <summary>
    /// Clips a horizontal world-space wall segment against the camera near plane and outputs camera-relative
    /// endpoints and forward depths.
    /// </summary>
    /// <returns><c>false</c> when the entire segment lies behind <see cref="NearPlaneMeters"/>.</returns>
    public bool TryClipHorizontalSegment(
        Vector2 worldStart,
        Vector2 worldEnd,
        out Vector2 relativeStart,
        out Vector2 relativeEnd,
        out float startDepth,
        out float endDepth)
    {
        Vector2 forward = ForwardHorizontal;
        relativeStart = worldStart - HorizontalPosition;
        relativeEnd = worldEnd - HorizontalPosition;

        startDepth = Vector2.Dot(relativeStart, forward);
        endDepth = Vector2.Dot(relativeEnd, forward);

        if (startDepth < NearPlaneMeters && endDepth < NearPlaneMeters)
        {
            return false;
        }

        // Clip against the near plane in camera-forward depth space before perspective division
        // so vertices behind or on the eye plane never invert or blow up screen coordinates.
        if (startDepth < NearPlaneMeters)
        {
            float interpolation = (NearPlaneMeters - startDepth) / (endDepth - startDepth);
            relativeStart = Vector2.Lerp(relativeStart, relativeEnd, interpolation);
            startDepth = NearPlaneMeters;
        }

        if (endDepth < NearPlaneMeters)
        {
            float interpolation = (NearPlaneMeters - endDepth) / (startDepth - endDepth);
            relativeEnd = Vector2.Lerp(relativeEnd, relativeStart, interpolation);
            endDepth = NearPlaneMeters;
        }

        return true;
    }

    /// <summary>
    /// Projects a camera-relative horizontal point onto the screen X coordinate in pixels.
    /// </summary>
    public float ProjectHorizontal(
        Vector2 relativeHorizontal,
        float depthMeters,
        int viewportWidth,
        float focalLengthPixels)
    {
        float lateralOffset = Vector2.Dot(relativeHorizontal, RightHorizontal);
        return (viewportWidth * 0.5f) + (focalLengthPixels * lateralOffset / depthMeters);
    }

    /// <summary>
    /// Projects a world-space elevation <paramref name="worldHeightMeters"/> at <paramref name="depthMeters"/>
    /// onto the screen Y coordinate in pixels (origin at top-left, +Y downward).
    /// </summary>
    public float ProjectVertical(
        float worldHeightMeters,
        float depthMeters,
        int viewportHeight,
        float focalLengthPixels) =>
        // Subtract world height from EyeHeightMeters because screen Y increases downward while world Y increases upward.
        (viewportHeight * 0.5f) + ((EyeHeightMeters - worldHeightMeters) * focalLengthPixels / depthMeters);

    /// <summary>
    /// Computes the vertical field of view in radians corresponding to <see cref="HorizontalFocalScale"/>
    /// and the supplied viewport aspect ratio (width / height).
    /// </summary>
    public float ComputeVerticalFieldOfViewRadians(float aspectRatio)
    {
        if (!float.IsFinite(aspectRatio) || aspectRatio <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(aspectRatio), aspectRatio, "Aspect ratio must be positive.");
        }

        // horizontalFocalScale = focal / width, so half-height / focal = 1 / (2 * aspectRatio * horizontalFocalScale).
        return 2f * MathF.Atan(1f / (2f * aspectRatio * HorizontalFocalScale));
    }

    /// <summary>
    /// Returns the 3D unit look direction incorporating both <see cref="YawRadians"/> and <see cref="PitchRadians"/>.
    /// </summary>
    public Vector3 Forward3D
    {
        get
        {
            float cosPitch = MathF.Cos(PitchRadians);
            Vector2 planar = PlanarOrientation.GetForward(YawRadians);
            return new Vector3(planar.X * cosPitch, MathF.Sin(PitchRadians), planar.Y * cosPitch);
        }
    }

    /// <summary>
    /// Builds a right-handed look-at view matrix for 3D rendering backends (such as DirectX 12).
    /// </summary>
    public Matrix4x4 CreateViewMatrix()
    {
        Vector3 eye = WorldPosition;
        Vector3 target = eye + Forward3D;
        return Matrix4x4.CreateLookAt(eye, target, Vector3.UnitY) * Matrix4x4.CreateRotationZ(-RollRadians);
    }

    /// <summary>
    /// Builds a right-handed perspective projection matrix matching this camera's focal scale and clipping planes.
    /// </summary>
    public Matrix4x4 CreateProjectionMatrix(float aspectRatio) =>
        Matrix4x4.CreatePerspectiveFieldOfView(
            ComputeVerticalFieldOfViewRadians(aspectRatio),
            aspectRatio,
            NearPlaneMeters,
            FarPlaneMeters);
}
