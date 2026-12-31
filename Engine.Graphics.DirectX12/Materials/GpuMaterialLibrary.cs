using Dustline.Engine.Graphics.DirectX12.Textures;
using Dustline.Engine.Resources.Caching;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Textures;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Materials;

/// <summary>
/// Deduplicates and builds <see cref="GpuMaterial"/> instances, binding their semantic textures
/// (<c>BaseColor</c>, <c>Normal</c>, <c>ORM</c>, <c>Emissive</c>, <c>Overlay</c>, <c>OverlayNormal</c>) into contiguous slots of <see cref="ShaderVisibleSrvHeap"/>.
/// </summary>
public sealed class GpuMaterialLibrary : IDisposable
{
    private readonly ID3D12Device _device;
    private readonly ShaderVisibleSrvHeap _srvHeap;
    private readonly GpuTextureLibrary _textures;
    private readonly AssetCache<GpuMaterial> _cache = new();
    private bool _disposed;

    /// <summary>Initializes a GPU material library backed by <paramref name="srvHeap"/> and <paramref name="textures"/>.</summary>
    public GpuMaterialLibrary(
        ID3D12Device device,
        ShaderVisibleSrvHeap srvHeap,
        GpuTextureLibrary textures)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _srvHeap = srvHeap ?? throw new ArgumentNullException(nameof(srvHeap));
        _textures = textures ?? throw new ArgumentNullException(nameof(textures));
    }

    /// <summary>Number of unique GPU materials created.</summary>
    public int UniqueMaterialCount => _cache.Count;

    /// <summary>
    /// Returns an existing cached <see cref="GpuMaterial"/> matching <paramref name="definition"/>,
    /// or uploads its missing textures onto <paramref name="uploadCommandList"/> and allocates its 6-SRV block.
    /// </summary>
    public GpuMaterial GetOrCreate(
        SurfaceMaterialDefinition definition,
        ID3D12GraphicsCommandList uploadCommandList,
        List<IDisposable> stagingTrash)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(definition);

        string signatureKey = BuildSignatureKey(definition);
        return _cache.GetOrAdd(signatureKey, _ =>
        {
            GpuTexture2D baseTex = _textures.ResolveOrUpload(definition.BaseColorTextureKey, SemanticTextureSlot.BaseColor, uploadCommandList, stagingTrash);
            GpuTexture2D normalTex = _textures.ResolveOrUpload(definition.NormalTextureKey, SemanticTextureSlot.Normal, uploadCommandList, stagingTrash);
            GpuTexture2D ormTex = _textures.ResolveOrUpload(definition.OrmTextureKey, SemanticTextureSlot.MetallicRoughnessOrm, uploadCommandList, stagingTrash);
            GpuTexture2D emissiveTex = _textures.ResolveOrUpload(definition.EmissiveTextureKey, SemanticTextureSlot.Emissive, uploadCommandList, stagingTrash);

            GpuTexture2D overlay = _textures.ResolveOrUpload(definition.OverlayTextureKey, SemanticTextureSlot.BaseColor, uploadCommandList, stagingTrash);
            GpuTexture2D overlayNormal = _textures.ResolveOrUpload(definition.OverlayNormalTextureKey, SemanticTextureSlot.Normal, uploadCommandList, stagingTrash);
            int firstSlot = _srvHeap.AllocateBlock(6);
            baseTex.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 0));
            normalTex.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 1));
            ormTex.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 2));
            emissiveTex.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 3));

            overlay.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 4));
            overlayNormal.CreateShaderResourceView(_device, _srvHeap.GetCpuHandle(firstSlot + 5));
            GpuMaterialConstants constants = GpuMaterialConstants.FromDefinition(definition);
            return new GpuMaterial(
                definition.Name,
                _device,
                constants,
                _srvHeap.GetGpuHandle(firstSlot),
                definition.DoubleSided);
        });
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cache.Dispose();
    }

    private static string BuildSignatureKey(SurfaceMaterialDefinition d) =>
        $"{d.Name}|{d.BaseColorTextureKey}|{d.OverlayTextureKey}|{d.OverlayNormalTextureKey}|{d.Weathering:F3}|{d.WindSwayMeters:F3}|{d.NormalTextureKey}|{d.OrmTextureKey}|{d.EmissiveTextureKey}|{d.BaseColorFactor}|{d.MetallicFactor:F3}|{d.RoughnessFactor:F3}|{d.NormalScale:F3}|{d.OcclusionStrength:F3}|{d.EmissiveFactor}|{d.AlphaMode}|{d.AlphaCutoff:F3}|{d.DoubleSided}|{d.HasOcclusionInOrm}";
}
