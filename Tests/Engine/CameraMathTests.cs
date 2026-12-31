using System.Numerics;
using Dustline.Engine.Mathematics;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Tests.Engine;

internal static class CameraMathTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Orientation: forward and right basis vectors stay unit-length and orthogonal", BasisOrthogonality);
        runner.Run("Camera: segment behind near plane is rejected and straddling segment is clipped", NearPlaneClipping);
        runner.Run("Camera: centered point projects to exact viewport center", CenterProjection);
        runner.Run("Camera: 3D view and projection matrices are finite", MatricesAreFinite);
    }

    private static void BasisOrthogonality()
    {
        float[] testAngles = [0f, 0.35f, MathF.PI * 0.5f, -1.2f, MathF.PI];
        foreach (float yaw in testAngles)
        {
            Vector2 forward = PlanarOrientation.GetForward(yaw);
            Vector2 right = PlanarOrientation.GetRight(yaw);

            TestRunner.AssertNear(forward.Length(), 1f, 1e-5f, $"Forward length at yaw={yaw}");
            TestRunner.AssertNear(right.Length(), 1f, 1e-5f, $"Right length at yaw={yaw}");
            TestRunner.AssertNear(Vector2.Dot(forward, right), 0f, 1e-5f, $"Dot(forward, right) at yaw={yaw}");
        }
    }

    private static void NearPlaneClipping()
    {
        var camera = new FirstPersonCamera(Vector2.Zero, 1.65f, 0f);

        // At yaw = 0, forward is (0, -1), so positive Z is behind the camera.
        bool behindVisible = camera.TryClipHorizontalSegment(
            new Vector2(-1f, 2f),
            new Vector2(1f, 5f),
            out _,
            out _,
            out _,
            out _);
        TestRunner.AssertTrue(!behindVisible, "Segment completely behind camera must be culled.");

        bool straddlingVisible = camera.TryClipHorizontalSegment(
            new Vector2(0f, 2f),
            new Vector2(0f, -2f),
            out _,
            out _,
            out float startDepth,
            out float endDepth);
        TestRunner.AssertTrue(straddlingVisible, "Segment crossing near plane must survive clipping.");
        TestRunner.AssertNear(startDepth, camera.NearPlaneMeters, 1e-5f, "Clipped start depth");
        TestRunner.AssertNear(endDepth, 2f, 1e-5f, "Unclipped end depth");
    }

    private static void CenterProjection()
    {
        var camera = new FirstPersonCamera(Vector2.Zero, 1.65f, 0f);
        float focal = camera.ComputeFocalLength(1280);

        float screenX = camera.ProjectHorizontal(new Vector2(0f, -10f), 10f, 1280, focal);
        float screenY = camera.ProjectVertical(1.65f, 10f, 720, focal);

        TestRunner.AssertNear(screenX, 640f, 1e-4f, "Center screen X");
        TestRunner.AssertNear(screenY, 360f, 1e-4f, "Horizon screen Y at eye height");
    }

    private static void MatricesAreFinite()
    {
        var camera = new FirstPersonCamera(new Vector2(4f, 12f), 1.65f, 0.75f);
        Matrix4x4 view = camera.CreateViewMatrix();
        Matrix4x4 projection = camera.CreateProjectionMatrix(16f / 9f);

        TestRunner.AssertTrue(float.IsFinite(view.M11) && float.IsFinite(view.M44), "View matrix must be finite.");
        TestRunner.AssertTrue(float.IsFinite(projection.M11) && float.IsFinite(projection.M43), "Projection matrix must be finite.");
    }
}
