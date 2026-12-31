using Dustline.Engine.Resources.Textures;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Textures;

/// <summary>
/// Owns a GPU-resident (<c>HeapType.Default</c>) mipmapped 2D texture and creates Shader Resource Views
/// respecting sRGB vs Linear colour-space rules.
/// </summary>
public sealed class GpuTexture2D : IDisposable
{
    private const uint RowPitchAlignment = 256;       // D3D12_TEXTURE_DATA_PITCH_ALIGNMENT
    private const ulong SubresourceAlignment = 512;   // D3D12_TEXTURE_DATA_PLACEMENT_ALIGNMENT

    private readonly ID3D12Resource _textureResource;
    private bool _disposed;

    private GpuTexture2D(
        string key,
        ID3D12Resource textureResource,
        Format format,
        int width,
        int height,
        int mipCount,
        long gpuBytes)
    {
        Key = key;
        _textureResource = textureResource;
        Format = format;
        Width = width;
        Height = height;
        MipCount = mipCount;
        EstimatedGpuBytes = gpuBytes;
    }

    /// <summary>Unique texture cache key.</summary>
    public string Key { get; }

    /// <summary>DXGI texture format, plain or block-compressed.</summary>
    public Format Format { get; }

    /// <summary>Top-level width in pixels.</summary>
    public int Width { get; }

    /// <summary>Top-level height in pixels.</summary>
    public int Height { get; }

    /// <summary>Number of mipmap levels uploaded.</summary>
    public int MipCount { get; }

    /// <summary>Approximate GPU memory footprint in bytes across all mip levels.</summary>
    public long EstimatedGpuBytes { get; }

    /// <summary>
    /// Creates a DEFAULT-heap texture, copies all mip levels into a staging UPLOAD buffer, and records
    /// the GPU copy + <c>CopyDest -&gt; PixelShaderResource</c> transition onto <paramref name="commandList"/>.
    /// Caller must dispose the returned staging <see cref="ID3D12Resource"/> after the command list finishes executing.
    /// </summary>
    public static unsafe (GpuTexture2D Texture, ID3D12Resource StagingBuffer) RecordUpload(
        ID3D12Device device,
        ID3D12GraphicsCommandList commandList,
        DecodedTextureData source)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(commandList);
        ArgumentNullException.ThrowIfNull(source);

        bool srgb = source.ColorSpace == TextureColorSpace.Srgb;
        Format dxgiFormat = source.Encoding switch
        {
            TextureEncoding.Bc1 => srgb ? Format.BC1_UNorm_SRgb : Format.BC1_UNorm,
            TextureEncoding.Bc3 => srgb ? Format.BC3_UNorm_SRgb : Format.BC3_UNorm,
            TextureEncoding.Bc5 => Format.BC5_UNorm,
            _ => srgb ? Format.R8G8B8A8_UNorm_SRgb : Format.R8G8B8A8_UNorm
        };

        int mipCount = source.MipLevels.Count;
        var texDesc = ResourceDescription.Texture2D(
            dxgiFormat,
            (uint)source.Width,
            (uint)source.Height,
            arraySize: 1,
            mipLevels: (ushort)mipCount);

        ID3D12Resource gpuTexture = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            texDesc,
            ResourceStates.CopyDest);

        // Compute 512-byte aligned offsets and 256-byte aligned row pitches for every mip subresource.
        // A row is one line of pixels, or one line of 4x4 blocks for a compressed texture.
        bool isBlocks = source.Encoding != TextureEncoding.Rgba8;
        int unitSize = isBlocks ? 4 : 1;
        int unitBytes = isBlocks ? BlockCompressor.BytesPerBlock(source.Encoding) : 4;
        int UnitsIn(int pixels) => (pixels + unitSize - 1) / unitSize;
        var footprints = new PlacedSubresourceFootPrint[mipCount];
        ulong uploadBufferBytes = 0;

        for (int mip = 0; mip < mipCount; mip++)
        {
            TextureMipLevel level = source.MipLevels[mip];
            uint tightRowBytes = (uint)(UnitsIn(level.Width) * unitBytes);
            uint alignedRowPitch = (tightRowBytes + RowPitchAlignment - 1) & ~(RowPitchAlignment - 1);

            uploadBufferBytes = (uploadBufferBytes + SubresourceAlignment - 1) & ~(SubresourceAlignment - 1);
            footprints[mip] = new PlacedSubresourceFootPrint
            {
                Offset = uploadBufferBytes,
                Footprint = new SubresourceFootPrint(dxgiFormat,
                    (uint)(UnitsIn(level.Width) * unitSize), (uint)(UnitsIn(level.Height) * unitSize), 1, alignedRowPitch)
            };

            uploadBufferBytes += (ulong)alignedRowPitch * (ulong)UnitsIn(level.Height);
        }

        ID3D12Resource stagingBuffer;
        try
        {
            stagingBuffer = device.CreateCommittedResource(
                new HeapProperties(HeapType.Upload),
                HeapFlags.None,
                ResourceDescription.Buffer(uploadBufferBytes),
                ResourceStates.GenericRead);

            void* mapped = null;
            stagingBuffer.Map(0, &mapped);
            try
            {
                byte* dstBase = (byte*)mapped;
                for (int mip = 0; mip < mipCount; mip++)
                {
                    TextureMipLevel level = source.MipLevels[mip];
                    uint alignedPitch = footprints[mip].Footprint.RowPitch;
                    int tightPitch = UnitsIn(level.Width) * unitBytes;
                    byte* mipDst = dstBase + footprints[mip].Offset;

                    fixed (byte* srcBase = level.Bytes)
                    {
                        for (int row = 0; row < UnitsIn(level.Height); row++)
                        {
                            Buffer.MemoryCopy(
                                srcBase + ((long)row * tightPitch),
                                mipDst + ((long)row * alignedPitch),
                                alignedPitch,
                                tightPitch);
                        }
                    }
                }
            }
            finally
            {
                stagingBuffer.Unmap(0);
            }

            for (int mip = 0; mip < mipCount; mip++)
            {
                commandList.CopyTextureRegion(
                    new TextureCopyLocation(gpuTexture, (uint)mip),
                    0,
                    0,
                    0,
                    new TextureCopyLocation(stagingBuffer, footprints[mip]),
                    null);
            }

            // Transition CopyDest -> PixelShaderResource so pixel shaders can sample all mip levels safely.
            commandList.ResourceBarrierTransition(gpuTexture, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        }
        catch
        {
            gpuTexture.Dispose();
            throw;
        }

        var wrapped = new GpuTexture2D(
            source.Key,
            gpuTexture,
            dxgiFormat,
            source.Width,
            source.Height,
            mipCount,
            (long)uploadBufferBytes);

        return (wrapped, stagingBuffer);
    }

    /// <summary>Writes a 2D Shader Resource View for this texture into <paramref name="destinationDescriptor"/>.</summary>
    public void CreateShaderResourceView(ID3D12Device device, CpuDescriptorHandle destinationDescriptor)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var srvDesc = new ShaderResourceViewDescription
        {
            Format = Format,
            ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView
            {
                MostDetailedMip = 0,
                MipLevels = (uint)MipCount,
                PlaneSlice = 0,
                ResourceMinLODClamp = 0f
            }
        };

        device.CreateShaderResourceView(_textureResource, srvDesc, destinationDescriptor);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _textureResource.Dispose();
    }
}
