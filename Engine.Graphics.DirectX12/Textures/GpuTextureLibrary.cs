using Dustline.Engine.Resources.Caching;
using Dustline.Engine.Resources.Textures;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Textures;

/// <summary>
/// Deduplicates, uploads, and owns GPU textures across an entire scene, providing neutral 1x1 fallback
/// textures and non-fatal diagnostics whenever an external texture file is missing.
/// </summary>
public sealed class GpuTextureLibrary : IDisposable
{
    private readonly ID3D12Device _device;
    private readonly string _assetsRootDirectory;
    private readonly AssetCache<GpuTexture2D> _cache = new();
    private readonly Dictionary<string, DecodedTextureData> _preDecoded = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _missingWarnings = [];

    private GpuTexture2D? _whiteBaseFallback;
    private GpuTexture2D? _flatNormalFallback;
    private GpuTexture2D? _neutralOrmFallback;
    private GpuTexture2D? _blackEmissiveFallback;
    private bool _disposed;

    /// <summary>Creates a GPU texture library rooted at <paramref name="assetsRootDirectory"/>.</summary>
    public GpuTextureLibrary(ID3D12Device device, string assetsRootDirectory)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsRootDirectory);
        _assetsRootDirectory = assetsRootDirectory;
    }

    /// <summary>Number of unique non-fallback GPU textures uploaded into VRAM.</summary>
    public int UniqueTextureCount => _cache.Count;

    /// <summary>Number of cache hits where an existing GPU texture was reused across materials/models.</summary>
    public int CacheHitCount => _cache.HitCount;

    /// <summary>Total estimated GPU texture memory uploaded (in bytes).</summary>
    public long TotalUploadedBytes { get; private set; }

    /// <summary>Diagnostic warnings recorded for any missing external textures that fell back to neutral 1x1 maps.</summary>
    public IReadOnlyList<string> MissingTextureWarnings => _missingWarnings;

    /// <summary>
    /// Registers pre-decoded embedded GLB textures so they can be uploaded in a single batched GPU submission.
    /// </summary>
    public void RegisterPreDecoded(IReadOnlyDictionary<string, DecodedTextureData> embeddedTextures)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach ((string key, DecodedTextureData data) in embeddedTextures)
        {
            _preDecoded.TryAdd(NormalizeKey(key), data);
        }
    }

    /// <summary>
    /// Lets go of every registered texture once the models are uploaded. The parts of a split model register the same
    /// ones again after the first part has used them.
    /// </summary>
    public void ForgetPreDecoded() => _preDecoded.Clear();

    /// <summary>
    /// Ensures the four neutral 1x1 fallback textures are uploaded onto <paramref name="commandList"/>.
    /// Appends temporary upload buffers to <paramref name="stagingTrash"/> for disposal after fence wait.
    /// </summary>
    public void EnsureFallbacksUploaded(ID3D12GraphicsCommandList commandList, List<IDisposable> stagingTrash)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_whiteBaseFallback is not null)
        {
            return;
        }

        _whiteBaseFallback = RecordSingle(MipChainGenerator.CreateWhiteBaseColorFallback(), commandList, stagingTrash);
        _flatNormalFallback = RecordSingle(MipChainGenerator.CreateFlatNormalFallback(), commandList, stagingTrash);
        _neutralOrmFallback = RecordSingle(MipChainGenerator.CreateNeutralOrmFallback(), commandList, stagingTrash);
        _blackEmissiveFallback = RecordSingle(MipChainGenerator.CreateBlackEmissiveFallback(), commandList, stagingTrash);
    }

    /// <summary>
    /// Resolves a texture key for <paramref name="slot"/>, recording its GPU upload onto <paramref name="commandList"/>
    /// on first use, or returning the appropriate neutral fallback texture if <paramref name="textureKey"/> is null or missing.
    /// </summary>
    public GpuTexture2D ResolveOrUpload(
        string? textureKey,
        SemanticTextureSlot slot,
        ID3D12GraphicsCommandList commandList,
        List<IDisposable> stagingTrash)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureFallbacksUploaded(commandList, stagingTrash);

        if (string.IsNullOrWhiteSpace(textureKey))
        {
            // A factor without an emissive map is a constant radiance. Missing named files still use black.
            return slot == SemanticTextureSlot.Emissive ? _whiteBaseFallback! : GetFallback(slot);
        }

        string normalizedKey = NormalizeKey(textureKey);
        TextureColorSpace requiredSpace = SemanticTextureColorSpace.GetColorSpace(slot);
        string cacheKey = normalizedKey.EndsWith($"_{requiredSpace}", StringComparison.OrdinalIgnoreCase)
            || normalizedKey.EndsWith($"#{requiredSpace}", StringComparison.OrdinalIgnoreCase)
            || normalizedKey.EndsWith("_StandaloneAoOrm", StringComparison.OrdinalIgnoreCase)
            ? normalizedKey
            : $"{normalizedKey}#{requiredSpace}";

        if (_cache.Contains(cacheKey))
        {
            return _cache.GetOrAdd(cacheKey, static _ => throw new InvalidOperationException("Unreachable."));
        }

        // 1. Check pre-decoded embedded GLB textures.
        if (_preDecoded.TryGetValue(normalizedKey, out DecodedTextureData? embedded))
        {
            _preDecoded.Remove(normalizedKey);
            return _cache.GetOrAdd(cacheKey, _ => RecordSingle(BlockCompressor.Compress(embedded, slot), commandList, stagingTrash));
        }

        // 2. Load external texture relative to Assets/ root.
        string candidatePath = Path.IsPathRooted(normalizedKey)
            ? normalizedKey
            : Path.Combine(_assetsRootDirectory, normalizedKey.Replace('/', Path.DirectorySeparatorChar));

        if (!File.Exists(candidatePath))
        {
            string warning = $"Missing texture '{textureKey}' (looked in '{candidatePath}'); using neutral {slot} fallback.";
            if (!_missingWarnings.Contains(warning, StringComparer.Ordinal))
            {
                _missingWarnings.Add(warning);
            }

            return GetFallback(slot);
        }

        // A shared finish is known by its name, its size and when it was written.
        var file = new FileInfo(candidatePath);
        DecodedTextureData decoded = PackedTextureStore.Take($"{normalizedKey}|{file.Length}|{file.LastWriteTimeUtc.Ticks}", slot,
            () => ImageTextureDecoder.DecodeFromFile(candidatePath, slot, cacheKey));
        return _cache.GetOrAdd(cacheKey, _ => RecordSingle(BlockCompressor.Compress(decoded, slot), commandList, stagingTrash));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _preDecoded.Clear();
        _cache.Dispose();
        _whiteBaseFallback?.Dispose();
        _flatNormalFallback?.Dispose();
        _neutralOrmFallback?.Dispose();
        _blackEmissiveFallback?.Dispose();
    }

    private GpuTexture2D RecordSingle(
        DecodedTextureData data,
        ID3D12GraphicsCommandList commandList,
        List<IDisposable> stagingTrash)
    {
        (GpuTexture2D gpuTex, ID3D12Resource staging) = GpuTexture2D.RecordUpload(_device, commandList, data);
        stagingTrash.Add(staging);
        TotalUploadedBytes += gpuTex.EstimatedGpuBytes;
        return gpuTex;
    }

    private GpuTexture2D GetFallback(SemanticTextureSlot slot) => slot switch
    {
        SemanticTextureSlot.BaseColor => _whiteBaseFallback!,
        SemanticTextureSlot.Normal => _flatNormalFallback!,
        SemanticTextureSlot.MetallicRoughnessOrm => _neutralOrmFallback!,
        SemanticTextureSlot.Occlusion => _neutralOrmFallback!,
        SemanticTextureSlot.Emissive => _blackEmissiveFallback!,
        _ => _whiteBaseFallback!
    };

    private static string NormalizeKey(string key) => key.Trim().Replace('\\', '/');
}
