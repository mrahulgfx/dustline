using Dustline.Game.World;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Rendering.Geometry;
using Dustline.Engine.Resources;
using Dustline.Engine.Scene;

namespace Dustline.Tests.Engine;

internal static class GraphicsResourcesAndMeshTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Graphics: nearby sun casters project onto receivers from every camera", LightProjection);
        runner.Run("Graphics: GeometryVertex is 48 bytes matching HLSL VSInput", VertexLayoutSize);
        runner.Run("Graphics: SceneFrameConstants is 256-byte aligned for D3D12 CBV", ConstantBufferAlignment);
        runner.Run("Graphics: FirstPersonCamera projection maps near to NDC Z=0 and far to Z=1", DirectXDepthRange);
        runner.Run("Geometry: MeshBuilder validation meshes have valid outward CCW winding", ValidationMeshesWinding);
        runner.Run("Geometry: Outpost 07 solid 3D mesh builds every box plus ground with valid winding", Outpost3DMeshValid);
    }

    private static void LightProjection()
    {
        var light = SceneFrameConstants.CreateSunProjection(SceneFrameConstants.DefaultSunDirection);
        var receiver = Vector3.Transform(new Vector3(-5, 0, 13), light);
        var caster = Vector3.Transform(new Vector3(-5, 0, 13) + SceneFrameConstants.DefaultSunDirection * 5, light);
        TestRunner.AssertTrue(MathF.Abs(caster.X - receiver.X) < 1e-5f && MathF.Abs(caster.Y - receiver.Y) < 1e-5f
            && caster.Z > 0 && caster.Z < receiver.Z && receiver.Z < 1, "Sun depth comparison would miss the caster.");
    }

    private static void VertexLayoutSize()
    {
        int size = Unsafe.SizeOf<GeometryVertex>();
        TestRunner.AssertTrue(
            size == GeometryVertex.SizeInBytes && size == 48,
            $"Expected GeometryVertex size 48 bytes, got {size}.");
    }

    private static void ConstantBufferAlignment()
    {
        int size = Unsafe.SizeOf<SceneFrameConstants>();
        TestRunner.AssertTrue(
            size == SceneFrameConstants.RequiredAlignmentBytes && size % 256 == 0,
            $"Expected SceneFrameConstants size 256 bytes, got {size}.");

        var camera = new FirstPersonCamera(new Vector2(0f, 26f), 1.65f, 0f);
        SceneFrameConstants constants = SceneFrameConstants.Create(Matrix4x4.Identity, camera, 16f / 9f);

        TestRunner.AssertTrue(float.IsFinite(constants.ViewProjection.M11), "ViewProjection must be finite.");
        TestRunner.AssertNear(constants.SunDirectionAndAmbient.AsVector3().Length(), 1f, 1e-4f, "Sun direction unit length");
        TestRunner.AssertNear(constants.CameraWorldPositionAndMaxFog.Y, 1.65f, 1e-5f, "Camera world Y");
    }

    private static void DirectXDepthRange()
    {
        var camera = new FirstPersonCamera(Vector2.Zero, 0f, 0f, nearPlaneMeters: 0.1f, farPlaneMeters: 200f);
        Matrix4x4 viewProj = camera.CreateViewMatrix() * camera.CreateProjectionMatrix(16f / 9f);

        // At yaw = 0, camera looks toward -Z from origin.
        Vector4 nearClip = Vector4.Transform(new Vector4(0f, 0f, -0.1f, 1f), viewProj);
        Vector4 farClip = Vector4.Transform(new Vector4(0f, 0f, -200f, 1f), viewProj);

        float nearNdcZ = nearClip.Z / nearClip.W;
        float farNdcZ = farClip.Z / farClip.W;

        TestRunner.AssertNear(nearNdcZ, 0f, 1e-4f, "Near plane NDC Z (DirectX [0, 1])");
        TestRunner.AssertNear(farNdcZ, 1f, 1e-4f, "Far plane NDC Z (DirectX [0, 1])");
    }

    private static void ValidationMeshesWinding()
    {
        IndexedMeshData triangle = MeshBuilder.CreateValidationTriangle();
        TestRunner.AssertTrue(triangle.VertexCount == 3 && triangle.TriangleCount == 1, "Triangle counts.");
        AssertOutwardCounterClockwiseWinding(triangle);

        IndexedMeshData cube = MeshBuilder.CreateUnitCube(Vector4.One);
        TestRunner.AssertTrue(cube.VertexCount == 24 && cube.TriangleCount == 12, "Unit cube counts.");
        AssertOutwardCounterClockwiseWinding(cube);

        IndexedMeshData depthScene = MeshBuilder.CreateDepthTestScene();
        TestRunner.AssertTrue(depthScene.VertexCount == 72 && depthScene.TriangleCount == 36, "Depth test scene counts.");
        AssertOutwardCounterClockwiseWinding(depthScene);
    }

    private static void Outpost3DMeshValid()
    {
        LevelData level = OutpostAssets.LoadLevel();
        IndexedMeshData mesh = MeshBuilder.CreateOutpostBoxesMesh(level.CollisionBoxes);

        int expectedVertices = 4 + (level.CollisionBoxes.Count * 24);
        int expectedIndices = 6 + (level.CollisionBoxes.Count * 36);
        TestRunner.AssertTrue(mesh.VertexCount == expectedVertices, $"Expected {expectedVertices} vertices, got {mesh.VertexCount}.");
        TestRunner.AssertTrue(mesh.IndexCount == expectedIndices, $"Expected {expectedIndices} indices, got {mesh.IndexCount}.");
        AssertOutwardCounterClockwiseWinding(mesh);
    }

    private static void AssertOutwardCounterClockwiseWinding(IndexedMeshData mesh)
    {
        ReadOnlySpan<GeometryVertex> vertices = mesh.Vertices;
        ReadOnlySpan<uint> indices = mesh.Indices;

        for (int i = 0; i < indices.Length; i += 3)
        {
            GeometryVertex a = vertices[(int)indices[i]];
            GeometryVertex b = vertices[(int)indices[i + 1]];
            GeometryVertex c = vertices[(int)indices[i + 2]];

            Vector3 geometricNormal = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            float alignment = Vector3.Dot(geometricNormal, a.Normal);
            TestRunner.AssertTrue(
                alignment > 0f,
                $"Triangle {i / 3} in '{mesh.Name}' is inverted or degenerate (dot={alignment}).");
        }
    }
}
