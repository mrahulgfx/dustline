using System.Numerics;
using System.Runtime.InteropServices;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Scene;

namespace Dustline.Engine.Graphics.Resources;

/// <summary>
/// Per-frame GPU constant buffer layout matching <c>cbuffer FrameConstants : register(b0)</c>
/// in <c>Shaders/Common/FrameConstants.hlsli</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Alignment:</b> Padded to exactly 256 bytes (<see cref="RequiredAlignmentBytes"/>) to satisfy
/// DirectX 12's <c>D3D12_CONSTANT_BUFFER_DATA_PLACEMENT_ALIGNMENT</c> requirement so frames-in-flight
/// can be indexed as consecutive 256-byte slots inside a single persistently mapped upload heap.
/// </para>
/// <para>
/// <b>Matrix convention:</b> Both <see cref="System.Numerics.Matrix4x4"/> and the HLSL shader
/// (<c>row_major float4x4</c>) store matrices in row-major order and use row-vector multiplication
/// (<c>mul(float4(position, 1.0), World)</c>). Matrices are therefore uploaded without CPU transposition.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct SceneFrameConstants(
    Matrix4x4 World,
    Matrix4x4 ViewProjection,
    Vector4 SunDirectionAndAmbient,
    Vector4 SunColor,
    Vector4 FogColorAndDistance,
    Vector4 CameraWorldPositionAndMaxFog,
    Matrix4x4 SunViewProjection)
{
    /// <summary>DirectX 12 required byte alignment and exact size of this constant buffer.</summary>
    public const int RequiredAlignmentBytes = 256;

    /// <summary>Default normalized vector pointing toward the desert sun in Outpost 07.</summary>
    public static readonly Vector3 DefaultSunDirection = Vector3.Normalize(new Vector3(0.42f, 0.78f, 0.46f));

    /// <summary>Fixed 144 m light volume covering the central compound, independent of camera movement.</summary>
    public static Matrix4x4 CreateSunProjection(Vector3 sunDirection) =>
        Matrix4x4.CreateLookAt(sunDirection * 200f, Vector3.Zero, Vector3.UnitY)
        * Matrix4x4.CreateOrthographic(144f, 144f, 1f, 400f);

    /// <summary>The same for a level whose buildings stand elsewhere or farther apart.</summary>
    public static Matrix4x4 CreateSunProjection(LevelEnvironment environment)
    {
        var middle = new Vector3(environment.ShadowCentre[0], 0f, environment.ShadowCentre[1]);
        return Matrix4x4.CreateLookAt(middle + (environment.SunDirection * 260f), middle, Vector3.UnitY)
            * Matrix4x4.CreateOrthographic(environment.ShadowWidthMeters, environment.ShadowWidthMeters, 1f, 560f);
    }

    /// <summary>Warm direct sunlight in linear RGB.</summary>
    public static readonly Vector3 DefaultSunColor = new(1.0f, 0.95f, 0.86f);

    /// <summary>Default desert horizon fog color matching the Phase 1 Outpost 07 palette.</summary>
    public static readonly Vector3 DefaultFogColor = new(187f / 255f, 184f / 255f, 166f / 255f);

    /// <summary>
    /// Builds a frame constant buffer from a world transform, camera snapshot, and viewport aspect ratio.
    /// </summary>
    public static SceneFrameConstants Create(
        Matrix4x4 world,
        in FirstPersonCamera camera,
        float aspectRatio,
        LevelEnvironment? environment = null,
        float timeSeconds = 0f)
    {
        const float AmbientStrength = 0.38f;
        const float DefaultFogDistanceMeters = 145f;
        const float MaxFogFactor = 0.95f;

        Vector3 sun = environment?.SunDirection ?? DefaultSunDirection;
        Matrix4x4 view = camera.CreateViewMatrix();
        Matrix4x4 projection = camera.CreateProjectionMatrix(aspectRatio);
        Matrix4x4 viewProjection = view * projection;

        return new SceneFrameConstants(
            World: world,
            ViewProjection: viewProjection,
            SunDirectionAndAmbient: new Vector4(sun, AmbientStrength * MathF.Sqrt(MathF.Min(1f, sun.Y / DefaultSunDirection.Y)) * (environment?.Brightness ?? 1f)),
            SunColor: new Vector4(DefaultSunColor * SunTransmittance(sun) / SunTransmittance(DefaultSunDirection) * (environment?.SunStrength ?? 1f), timeSeconds),
            FogColorAndDistance: environment is null ? new Vector4(DefaultFogColor, DefaultFogDistanceMeters)
                // A textured scene takes the colour of its haze from the sky, and the weather from here: wetness, snow, clouds.
                : new Vector4(environment.Rain, environment.SnowCover, environment.Clouds, environment.HazeDistanceMeters),
            CameraWorldPositionAndMaxFog: new Vector4(camera.WorldPosition, MaxFogFactor),
            SunViewProjection: environment is null ? CreateSunProjection(sun) : CreateSunProjection(environment));
    }

    // Sunlight left after crossing the air: the same optical depths as Shaders/Common/Atmosphere.hlsli.
    private static Vector3 SunTransmittance(Vector3 sun)
    {
        Vector3 depth = new Vector3(0.136f, 0.190f, 0.333f) * (0.8f / (sun.Y + 0.09f));
        return new Vector3(MathF.Exp(-depth.X), MathF.Exp(-depth.Y), MathF.Exp(-depth.Z));
    }
}
