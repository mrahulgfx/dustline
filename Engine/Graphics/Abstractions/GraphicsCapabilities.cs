namespace Dustline.Engine.Graphics.Abstractions;

/// <summary>
/// Immutable description of the selected graphics adapter and probed runtime capabilities.
/// </summary>
/// <param name="Backend">Active rendering backend kind.</param>
/// <param name="AdapterName">Display name of the selected GPU adapter (or software fallback name).</param>
/// <param name="DedicatedVideoMemoryBytes">Dedicated GPU VRAM reported by DXGI in bytes, or 0 for software fallback.</param>
/// <param name="FeatureLevelName">Negotiated Direct3D feature level (for example <c>12_0</c> or <c>11_0</c>).</param>
/// <param name="IsHardwareAdapter"><c>true</c> when running on a physical hardware GPU; <c>false</c> for WARP or software fallback.</param>
/// <param name="SupportsTearing"><c>true</c> when DXGI variable-refresh / tearing presentation is supported.</param>
/// <param name="DebugLayerEnabled"><c>true</c> when the D3D12 debug validation layer is active.</param>
public readonly record struct GraphicsCapabilities(
    RendererBackendKind Backend,
    string AdapterName,
    ulong DedicatedVideoMemoryBytes,
    string FeatureLevelName,
    bool IsHardwareAdapter,
    bool SupportsTearing,
    bool DebugLayerEnabled);
