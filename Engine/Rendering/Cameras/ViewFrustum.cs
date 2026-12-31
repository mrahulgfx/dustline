using System.Numerics;
using Dustline.Engine.Physics;

namespace Dustline.Engine.Rendering.Cameras;

/// <summary>
/// Six-plane view frustum extracted from a row-major <c>View * Projection</c> matrix (DirectX <c>[0, 1]</c> depth)
/// for fast CPU bounding-box culling before draw submission.
/// </summary>
public readonly struct ViewFrustum
{
    private readonly Plane _left;
    private readonly Plane _right;
    private readonly Plane _bottom;
    private readonly Plane _top;
    private readonly Plane _near;
    private readonly Plane _far;

    private ViewFrustum(Plane left, Plane right, Plane bottom, Plane top, Plane near, Plane far)
    {
        _left = left;
        _right = right;
        _bottom = bottom;
        _top = top;
        _near = near;
        _far = far;
    }

    /// <summary>
    /// Extracts inward-facing normalized frustum planes from a row-vector <paramref name="viewProjection"/>
    /// matrix using DirectX <c>[0, 1]</c> NDC clip-space conventions.
    /// </summary>
    public static ViewFrustum FromViewProjection(in Matrix4x4 viewProjection)
    {
        // For row-vector clip = v * M, clip components are dot(v, column_i):
        //   -w <= x <= w,  -w <= y <= w,  0 <= z <= w.
        Vector4 col0 = new(viewProjection.M11, viewProjection.M21, viewProjection.M31, viewProjection.M41);
        Vector4 col1 = new(viewProjection.M12, viewProjection.M22, viewProjection.M32, viewProjection.M42);
        Vector4 col2 = new(viewProjection.M13, viewProjection.M23, viewProjection.M33, viewProjection.M43);
        Vector4 col3 = new(viewProjection.M14, viewProjection.M24, viewProjection.M34, viewProjection.M44);

        return new ViewFrustum(
            left: NormalizePlane(col3 + col0),
            right: NormalizePlane(col3 - col0),
            bottom: NormalizePlane(col3 + col1),
            top: NormalizePlane(col3 - col1),
            near: NormalizePlane(col2),
            far: NormalizePlane(col3 - col2));
    }

    /// <summary>
    /// Returns <c>true</c> if <paramref name="box"/> is at least partially inside all six frustum planes.
    /// </summary>
    public bool Intersects(in AxisAlignedBox box) =>
        IsBoxOnOrInsidePlane(_left, box)
        && IsBoxOnOrInsidePlane(_right, box)
        && IsBoxOnOrInsidePlane(_bottom, box)
        && IsBoxOnOrInsidePlane(_top, box)
        && IsBoxOnOrInsidePlane(_near, box)
        && IsBoxOnOrInsidePlane(_far, box);

    private static Plane NormalizePlane(Vector4 coefficients)
    {
        Vector3 normal = new(coefficients.X, coefficients.Y, coefficients.Z);
        float length = normal.Length();
        if (length <= 1e-6f)
        {
            return new Plane(Vector3.UnitZ, 0f);
        }

        float invLength = 1f / length;
        return new Plane(normal * invLength, coefficients.W * invLength);
    }

    private static bool IsBoxOnOrInsidePlane(in Plane plane, in AxisAlignedBox box)
    {
        // Test the "positive vertex" (corner farthest along the inward plane normal).
        Vector3 positiveCorner = new(
            plane.Normal.X >= 0f ? box.Max.X : box.Min.X,
            plane.Normal.Y >= 0f ? box.Max.Y : box.Min.Y,
            plane.Normal.Z >= 0f ? box.Max.Z : box.Min.Z);

        return (Vector3.Dot(plane.Normal, positiveCorner) + plane.D) >= 0f;
    }
}
