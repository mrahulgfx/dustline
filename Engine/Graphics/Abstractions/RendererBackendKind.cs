namespace Dustline.Engine.Graphics.Abstractions;

/// <summary>
/// Identifies the active rendering backend driving the game viewport.
/// </summary>
public enum RendererBackendKind
{
    /// <summary>Hardware-accelerated DirectX 12 rendering backend.</summary>
    DirectX12 = 0,

    /// <summary>Temporary CPU/GDI+ software geometry preview retained as a diagnostic fallback.</summary>
    SoftwareFallback = 1
}
