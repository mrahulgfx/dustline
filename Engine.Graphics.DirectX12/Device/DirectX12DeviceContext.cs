using Dustline.Engine.Graphics.Abstractions;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.Direct3D12.Debug;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Device;

/// <summary>
/// Initializes the DXGI factory, selects the best DirectX 12 hardware adapter (preferring discrete GPUs
/// such as the GTX 1650 over integrated graphics), creates the <see cref="ID3D12Device"/>, and probes
/// runtime capabilities.
/// </summary>
public sealed class DirectX12DeviceContext : IDisposable
{
    private static readonly FeatureLevel[] PreferredFeatureLevels =
    [
        FeatureLevel.Level_12_1,
        FeatureLevel.Level_12_0,
        FeatureLevel.Level_11_1,
        FeatureLevel.Level_11_0
    ];

    private readonly IDXGIFactory4 _factory;
    private readonly IDXGIAdapter1 _adapter;
    private readonly IDXGIAdapter3? _adapter3;
    private readonly ID3D12Device _device;
    private bool _disposed;

    /// <summary>
    /// Creates a DirectX 12 device context and probes adapter capabilities.
    /// </summary>
    /// <param name="requestDebugLayer">
    /// Requests the D3D12 debug validation layer when available. If Windows Graphics Tools
    /// (<c>d3d12sdklayers.dll</c>) are not installed, startup continues cleanly with debug validation disabled.
    /// </param>
    public DirectX12DeviceContext(bool requestDebugLayer = false)
    {
        bool debugLayerEnabled = requestDebugLayer && TryEnableDebugLayer();

        bool createdFactory = DXGI.CreateDXGIFactory2(debugLayerEnabled, out IDXGIFactory4? factory).Success
            && factory is not null;

        if (!createdFactory)
        {
            throw new InvalidOperationException("Failed to create DXGI factory (IDXGIFactory4).");
        }

        _factory = factory!;

        try
        {
            bool supportsTearing = ProbeTearingSupport(_factory);
            (_adapter, _device, FeatureLevel negotiatedLevel, bool isHardware) = SelectAdapterAndCreateDevice(_factory);
            _adapter3 = _adapter.QueryInterfaceOrNull<IDXGIAdapter3>();

            AdapterDescription1 desc = _adapter.Description1;
            Capabilities = new GraphicsCapabilities(
                Backend: RendererBackendKind.DirectX12,
                AdapterName: desc.Description.Trim(),
                DedicatedVideoMemoryBytes: (ulong)desc.DedicatedVideoMemory,
                FeatureLevelName: FormatFeatureLevel(negotiatedLevel),
                IsHardwareAdapter: isHardware,
                SupportsTearing: supportsTearing,
                DebugLayerEnabled: debugLayerEnabled);
        }
        catch
        {
            _adapter3?.Dispose();
            _device?.Dispose();
            _adapter?.Dispose();
            _factory.Dispose();
            throw;
        }
    }

    /// <summary>DXGI factory used to create swap chains.</summary>
    public IDXGIFactory4 Factory => _factory;

    /// <summary>Selected DirectX 12 logical device.</summary>
    public ID3D12Device Device => _device;

    /// <summary>Probed capabilities and identity of the active adapter.</summary>
    public GraphicsCapabilities Capabilities { get; }

    /// <summary>
    /// Queries live dedicated GPU memory usage from DXGI, or returns <c>null</c> if unsupported.
    /// </summary>
    public ulong? QueryDedicatedVideoMemoryUsageBytes()
    {
        if (_disposed || _adapter3 is null)
        {
            return null;
        }

        try
        {
            QueryVideoMemoryInfo info = _adapter3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
            return info.CurrentUsage;
        }
        catch
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _adapter3?.Dispose();
        _device.Dispose();
        _adapter.Dispose();
        _factory.Dispose();
    }

    private static bool TryEnableDebugLayer()
    {
        try
        {
            if (D3D12.D3D12GetDebugInterface(out ID3D12Debug? debugInterface).Success && debugInterface is not null)
            {
                using (debugInterface)
                {
                    debugInterface.EnableDebugLayer();
                }

                return true;
            }
        }
        catch
        {
            // Optional debug layer is unavailable when Windows Graphics Tools are not installed.
        }

        return false;
    }

    private static bool ProbeTearingSupport(IDXGIFactory4 factory)
    {
        using IDXGIFactory5? factory5 = factory.QueryInterfaceOrNull<IDXGIFactory5>();
        if (factory5 is null)
        {
            return false;
        }

        return factory5.PresentAllowTearing;
    }

    private static (IDXGIAdapter1 Adapter, ID3D12Device Device, FeatureLevel Level, bool IsHardware)
        SelectAdapterAndCreateDevice(IDXGIFactory4 factory)
    {
        using IDXGIFactory6? factory6 = factory.QueryInterfaceOrNull<IDXGIFactory6>();

        // Prefer high-performance discrete GPUs (such as GTX 1650 on dual-GPU laptops).
        if (factory6 is not null)
        {
            for (uint index = 0;
                 factory6.EnumAdapterByGpuPreference(index, GpuPreference.HighPerformance, out IDXGIAdapter1? candidate).Success
                 && candidate is not null;
                 index++)
            {
                if (TryCreateDeviceOnHardwareAdapter(candidate, out ID3D12Device? device, out FeatureLevel level))
                {
                    return (candidate, device!, level, true);
                }

                candidate.Dispose();
            }
        }

        // Fallback enumeration when IDXGIFactory6 is unavailable.
        for (uint index = 0;
             factory.EnumAdapters1(index, out IDXGIAdapter1? candidate).Success && candidate is not null;
             index++)
        {
            if (TryCreateDeviceOnHardwareAdapter(candidate, out ID3D12Device? device, out FeatureLevel level))
            {
                return (candidate, device!, level, true);
            }

            candidate.Dispose();
        }

        // Final fallback: Microsoft WARP software rasterizer.
        if (factory.EnumWarpAdapter(out IDXGIAdapter1? warpAdapter).Success && warpAdapter is not null)
        {
            if (TryCreateDeviceOnAdapter(warpAdapter, out ID3D12Device? warpDevice, out FeatureLevel level))
            {
                return (warpAdapter, warpDevice!, level, false);
            }

            warpAdapter.Dispose();
        }

        throw new InvalidOperationException(
            "No DirectX 12 compatible hardware adapter or WARP fallback could be initialized (minimum feature level 11_0).");
    }

    private static bool TryCreateDeviceOnHardwareAdapter(
        IDXGIAdapter1 adapter,
        out ID3D12Device? device,
        out FeatureLevel level)
    {
        AdapterDescription1 description = adapter.Description1;
        if ((description.Flags & AdapterFlags.Software) != AdapterFlags.None)
        {
            device = null;
            level = default;
            return false;
        }

        return TryCreateDeviceOnAdapter(adapter, out device, out level);
    }

    private static bool TryCreateDeviceOnAdapter(
        IDXGIAdapter1 adapter,
        out ID3D12Device? device,
        out FeatureLevel level)
    {
        for (int i = 0; i < PreferredFeatureLevels.Length; i++)
        {
            FeatureLevel candidateLevel = PreferredFeatureLevels[i];
            if (D3D12.D3D12CreateDevice(adapter, candidateLevel, out ID3D12Device? created).Success
                && created is not null)
            {
                device = created;
                level = candidateLevel;
                return true;
            }
        }

        device = null;
        level = default;
        return false;
    }

    private static string FormatFeatureLevel(FeatureLevel level) => level switch
    {
        FeatureLevel.Level_12_2 => "12_2",
        FeatureLevel.Level_12_1 => "12_1",
        FeatureLevel.Level_12_0 => "12_0",
        FeatureLevel.Level_11_1 => "11_1",
        FeatureLevel.Level_11_0 => "11_0",
        _ => level.ToString()
    };
}
