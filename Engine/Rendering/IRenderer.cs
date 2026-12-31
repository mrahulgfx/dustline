namespace Dustline.Engine.Rendering;

/// <summary>
/// Minimal graphics-API-agnostic renderer boundary shared by temporary preview backends
/// and future DirectX 12 renderers.
/// </summary>
/// <remarks>
/// Implementations own any unmanaged GPU or GDI+ resources they allocate and must release them
/// deterministically in <see cref="IDisposable.Dispose"/>. Callers own the lifetime of an
/// <see cref="IRenderer"/> instance and must stop issuing <see cref="Resize"/> or <see cref="Render"/>
/// calls before disposing it.
/// </remarks>
public interface IRenderer : IDisposable
{
    /// <summary>
    /// Updates the renderer's target surface or swap-chain dimensions to match the host viewport.
    /// Zero or tiny dimensions (such as when a window is minimized) must be handled without throwing.
    /// </summary>
    /// <param name="viewportWidth">Viewport width in pixels.</param>
    /// <param name="viewportHeight">Viewport height in pixels.</param>
    void Resize(int viewportWidth, int viewportHeight);

    /// <summary>
    /// Renders one frame from an immutable, backend-agnostic scene snapshot.
    /// </summary>
    /// <param name="frame">Camera pose and visible world geometry snapshot for the current frame.</param>
    void Render(in RenderFrameState frame);
}
