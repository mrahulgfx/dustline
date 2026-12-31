using System.Runtime.CompilerServices;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Materials;

/// <summary>
/// Owns a material's 256-byte GPU constant buffer and references its 6-SRV descriptor table block
/// (<c>t0..t4</c>, <c>t7</c>) inside <see cref="Textures.ShaderVisibleSrvHeap"/>.
/// </summary>
public sealed unsafe class GpuMaterial : IDisposable
{
    private readonly ID3D12Resource _constantBuffer;
    private bool _disposed;

    /// <summary>Creates and uploads a static GPU material constant buffer.</summary>
    public GpuMaterial(
        string name,
        ID3D12Device device,
        in GpuMaterialConstants constants,
        GpuDescriptorHandle textureTableGpuHandle,
        bool doubleSided)
    {
        ArgumentNullException.ThrowIfNull(device);

        Name = name;
        TextureTableGpuHandle = textureTableGpuHandle;
        DoubleSided = doubleSided;

        _constantBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(GpuMaterialConstants.SizeInBytes),
            ResourceStates.GenericRead);

        void* mapped = null;
        _constantBuffer.Map(0, &mapped);
        try
        {
            Unsafe.WriteUnaligned(mapped, constants);
        }
        finally
        {
            _constantBuffer.Unmap(0);
        }

        ConstantBufferGpuAddress = _constantBuffer.GPUVirtualAddress;
    }

    /// <summary>Diagnostic material name.</summary>
    public string Name { get; }

    /// <summary>GPU virtual address of the 256-byte <c>GpuMaterialConstants</c> buffer (<c>register(b1)</c>).</summary>
    public ulong ConstantBufferGpuAddress { get; }

    /// <summary>Starting GPU descriptor handle of the 6-texture SRV block (<c>t0..t4</c>, <c>t7</c>).</summary>
    public GpuDescriptorHandle TextureTableGpuHandle { get; }

    /// <summary><c>true</c> when this material requires the double-sided (<c>CullMode.None</c>) PSO.</summary>
    public bool DoubleSided { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _constantBuffer.Dispose();
    }
}
