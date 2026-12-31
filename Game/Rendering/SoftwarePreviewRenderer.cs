using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Game.Rendering;

/// <summary>
/// Temporary CPU/GDI+ software geometry preview implementing <see cref="IRenderer"/>.
/// </summary>
/// <remarks>
/// Kept isolated behind <see cref="IRenderer"/> so Phase 2 can introduce DirectX 12 without
/// modifying simulation, camera math, or <see cref="Platform.GameWindow"/>.
/// Reuses an offscreen backbuffer, face list, and 4-vertex scratch array to achieve zero managed
/// allocations per steady-state frame. Owns unmanaged GDI+ resources and must be disposed explicitly.
/// </remarks>
public sealed class SoftwarePreviewRenderer : IRenderer
{
    private const float FogDistanceMeters = 145f;
    private const float MaxFogFactor = 0.95f;
    private const float TallStructureThresholdMeters = 4.0f;

    // Directional face shading weights simulate a fixed high sun without per-pixel lighting.
    private const float WestFaceShade = 0.67f;
    private const float EastFaceShade = 0.85f;
    private const float NorthFaceShade = 0.76f;
    private const float SouthFaceShade = 1.0f;

    private static readonly Vector3 TallStructureColor = new(190f, 159f, 122f);
    private static readonly Vector3 LowStructureColor = new(121f, 116f, 96f);
    private static readonly Vector3 HorizonFogColor = new(187f, 184f, 166f);

    private static readonly Color SkyTopColor = Color.FromArgb(63, 100, 127);
    private static readonly Color SkyHorizonColor = Color.FromArgb(255, 226, 185);
    private static readonly Color SandHorizonColor = Color.FromArgb(215, 183, 143);
    private static readonly Color SandNearColor = Color.FromArgb(93, 70, 55);

    private static readonly Comparison<ProjectedFace> CompareFarToNear =
        static (left, right) => right.Depth.CompareTo(left.Depth);

    private readonly List<ProjectedFace> _projectedFaces = new(512);
    private readonly PointF[] _quadScratch = new PointF[4];
    private readonly SolidBrush _wallBrush = new(Color.Black);
    private readonly Pen _edgePen = new(Color.FromArgb(50, 30, 25, 20));
    private readonly Pen _crosshairPen = new(Color.White);

    private Bitmap? _backbuffer;
    private Graphics? _backbufferGraphics;
    private LinearGradientBrush? _skyBrush;
    private LinearGradientBrush? _sandBrush;
    private int _viewportWidth;
    private int _viewportHeight;
    private int _brushWidth;
    private int _brushHeight;
    private bool _hasRenderedFrame;
    private bool _disposed;

    /// <inheritdoc />
    public void Resize(int viewportWidth, int viewportHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (viewportWidth < 2 || viewportHeight < 2)
        {
            DisposeBackbuffer();
            _viewportWidth = 0;
            _viewportHeight = 0;
            _hasRenderedFrame = false;
            return;
        }

        if (_backbuffer is not null && _viewportWidth == viewportWidth && _viewportHeight == viewportHeight)
        {
            return;
        }

        DisposeBackbuffer();

        // 32bppPArgb matches GDI+'s native composition format for fast unscaled blitting.
        _backbuffer = new Bitmap(viewportWidth, viewportHeight, PixelFormat.Format32bppPArgb);
        _backbufferGraphics = Graphics.FromImage(_backbuffer);
        _viewportWidth = viewportWidth;
        _viewportHeight = viewportHeight;
        _hasRenderedFrame = false;

        EnsureBackdropBrushes(viewportWidth, viewportHeight);
    }

    /// <inheritdoc />
    public void Render(in RenderFrameState frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_backbufferGraphics is null || _viewportWidth < 2 || _viewportHeight < 2)
        {
            return;
        }

        RenderCore(_backbufferGraphics, frame, _viewportWidth, _viewportHeight);
        _hasRenderedFrame = true;
    }

    /// <summary>
    /// Copies the latest rendered backbuffer to a Windows Forms paint surface.
    /// </summary>
    public void PresentTo(Graphics targetGraphics)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(targetGraphics);

        if (_backbuffer is not null && _hasRenderedFrame)
        {
            targetGraphics.DrawImageUnscaled(_backbuffer, 0, 0);
        }
    }

    /// <summary>
    /// Renders directly into an external <see cref="Graphics"/> surface (for offscreen captures and tests).
    /// </summary>
    public void RenderTo(Graphics targetGraphics, in RenderFrameState frame, int viewportWidth, int viewportHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(targetGraphics);

        if (viewportWidth < 2 || viewportHeight < 2)
        {
            return;
        }

        RenderCore(targetGraphics, frame, viewportWidth, viewportHeight);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposeBackbuffer();
        _skyBrush?.Dispose();
        _sandBrush?.Dispose();
        _wallBrush.Dispose();
        _edgePen.Dispose();
        _crosshairPen.Dispose();
    }

    private void DisposeBackbuffer()
    {
        _backbufferGraphics?.Dispose();
        _backbufferGraphics = null;
        _backbuffer?.Dispose();
        _backbuffer = null;
    }

    private void RenderCore(Graphics graphics, in RenderFrameState frame, int viewportWidth, int viewportHeight)
    {
        EnsureBackdropBrushes(viewportWidth, viewportHeight);
        DrawBackdrop(graphics, viewportWidth, viewportHeight);
        CollectProjectedWalls(frame.Camera, frame.CollisionBoxes, viewportWidth, viewportHeight);
        DrawProjectedWalls(graphics);
        DrawCrosshair(graphics, viewportWidth, viewportHeight);
    }

    private void EnsureBackdropBrushes(int viewportWidth, int viewportHeight)
    {
        if (_skyBrush is not null
            && _sandBrush is not null
            && _brushWidth == viewportWidth
            && _brushHeight == viewportHeight)
        {
            return;
        }

        _skyBrush?.Dispose();
        _sandBrush?.Dispose();

        int horizonY = viewportHeight / 2;
        _skyBrush = new LinearGradientBrush(
            new Rectangle(0, 0, viewportWidth, viewportHeight),
            SkyTopColor,
            SkyHorizonColor,
            90f);

        // Span the sand brush across the full viewportHeight starting at horizonY so the lower half
        // of the screen samples only the lighter upper half of the gradient, matching the Outpost 07 look.
        _sandBrush = new LinearGradientBrush(
            new Rectangle(0, horizonY, viewportWidth, viewportHeight),
            SandHorizonColor,
            SandNearColor,
            90f);

        _brushWidth = viewportWidth;
        _brushHeight = viewportHeight;
    }

    private void DrawBackdrop(Graphics graphics, int viewportWidth, int viewportHeight)
    {
        int horizonY = viewportHeight / 2;
        graphics.FillRectangle(_skyBrush!, 0, 0, viewportWidth, viewportHeight);
        graphics.FillRectangle(_sandBrush!, 0, horizonY, viewportWidth, viewportHeight - horizonY);
    }

    private void CollectProjectedWalls(
        in FirstPersonCamera camera,
        IReadOnlyList<AxisAlignedBox> boxes,
        int viewportWidth,
        int viewportHeight)
    {
        _projectedFaces.Clear();

        float eyeX = camera.HorizontalPosition.X;
        float eyeZ = camera.HorizontalPosition.Y;
        float focalLength = camera.ComputeFocalLength(viewportWidth);

        for (int index = 0; index < boxes.Count; index++)
        {
            AxisAlignedBox box = boxes[index];
            Vector3 min = box.Min;
            Vector3 max = box.Max;
            Vector3 baseColor = max.Y > TallStructureThresholdMeters ? TallStructureColor : LowStructureColor;

            // Backface culling in world space: emit only outward-facing box sides visible from (eyeX, eyeZ).
            if (eyeX < min.X)
            {
                TryAddWall(camera, new Vector2(min.X, min.Z), new Vector2(min.X, max.Z), min.Y, max.Y, baseColor, WestFaceShade, viewportWidth, viewportHeight, focalLength);
            }

            if (eyeX > max.X)
            {
                TryAddWall(camera, new Vector2(max.X, min.Z), new Vector2(max.X, max.Z), min.Y, max.Y, baseColor, EastFaceShade, viewportWidth, viewportHeight, focalLength);
            }

            if (eyeZ < min.Z)
            {
                TryAddWall(camera, new Vector2(min.X, min.Z), new Vector2(max.X, min.Z), min.Y, max.Y, baseColor, NorthFaceShade, viewportWidth, viewportHeight, focalLength);
            }

            if (eyeZ > max.Z)
            {
                TryAddWall(camera, new Vector2(min.X, max.Z), new Vector2(max.X, max.Z), min.Y, max.Y, baseColor, SouthFaceShade, viewportWidth, viewportHeight, focalLength);
            }
        }

        // Painter's algorithm: approximate occlusion by drawing farthest wall centroids first.
        _projectedFaces.Sort(CompareFarToNear);
    }

    private void TryAddWall(
        in FirstPersonCamera camera,
        Vector2 startWorld,
        Vector2 endWorld,
        float bottomY,
        float topY,
        Vector3 baseColor,
        float directionalLight,
        int viewportWidth,
        int viewportHeight,
        float focalLength)
    {
        if (!camera.TryClipHorizontalSegment(
                startWorld,
                endWorld,
                out Vector2 relativeStart,
                out Vector2 relativeEnd,
                out float startDepth,
                out float endDepth))
        {
            return;
        }

        float startScreenX = camera.ProjectHorizontal(relativeStart, startDepth, viewportWidth, focalLength);
        float endScreenX = camera.ProjectHorizontal(relativeEnd, endDepth, viewportWidth, focalLength);

        if (MathF.Max(startScreenX, endScreenX) < 0f || MathF.Min(startScreenX, endScreenX) > viewportWidth)
        {
            return;
        }

        float topStartY = camera.ProjectVertical(topY, startDepth, viewportHeight, focalLength);
        float topEndY = camera.ProjectVertical(topY, endDepth, viewportHeight, focalLength);
        float bottomEndY = camera.ProjectVertical(bottomY, endDepth, viewportHeight, focalLength);
        float bottomStartY = camera.ProjectVertical(bottomY, startDepth, viewportHeight, focalLength);

        float averageDepth = (startDepth + endDepth) * 0.5f;
        float fogFactor = MathF.Min(MaxFogFactor, averageDepth / FogDistanceMeters);
        Vector3 shaded = Vector3.Lerp(baseColor * directionalLight, HorizonFogColor, fogFactor);

        Color faceColor = Color.FromArgb(
            Math.Clamp((int)shaded.X, 0, 255),
            Math.Clamp((int)shaded.Y, 0, 255),
            Math.Clamp((int)shaded.Z, 0, 255));

        _projectedFaces.Add(new ProjectedFace(
            averageDepth,
            new PointF(startScreenX, topStartY),
            new PointF(endScreenX, topEndY),
            new PointF(endScreenX, bottomEndY),
            new PointF(startScreenX, bottomStartY),
            faceColor));
    }

    private void DrawProjectedWalls(Graphics graphics)
    {
        for (int index = 0; index < _projectedFaces.Count; index++)
        {
            ProjectedFace face = _projectedFaces[index];
            _quadScratch[0] = face.TopLeft;
            _quadScratch[1] = face.TopRight;
            _quadScratch[2] = face.BottomRight;
            _quadScratch[3] = face.BottomLeft;

            _wallBrush.Color = face.FillColor;
            graphics.FillPolygon(_wallBrush, _quadScratch);
            graphics.DrawPolygon(_edgePen, _quadScratch);
        }
    }

    private void DrawCrosshair(Graphics graphics, int viewportWidth, int viewportHeight)
    {
        int centerX = viewportWidth / 2;
        int centerY = viewportHeight / 2;
        graphics.DrawEllipse(_crosshairPen, centerX - 2, centerY - 2, 4, 4);
    }

    // Store the four quad vertices inline by value to avoid allocating a PointF[4] per visible wall each frame.
    private readonly record struct ProjectedFace(
        float Depth,
        PointF TopLeft,
        PointF TopRight,
        PointF BottomRight,
        PointF BottomLeft,
        Color FillColor);
}
