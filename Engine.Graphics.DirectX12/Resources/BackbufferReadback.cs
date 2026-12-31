using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Performs on-demand GPU-to-CPU backbuffer readback respecting DirectX 12's 256-byte row-pitch alignment.
/// </summary>
public static class BackbufferReadback
{
    private const uint RowPitchAlignment = 256;

    /// <summary>
    /// Creates a readback buffer sized for <paramref name="width"/> by <paramref name="height"/> RGBA8 pixels
    /// and records the copy from <paramref name="backbuffer"/> (which must be in <see cref="ResourceStates.CopySource"/>).
    /// </summary>
    public static (ID3D12Resource ReadbackBuffer, uint RowPitch) RecordCopy(
        ID3D12Device device,
        ID3D12GraphicsCommandList commandList,
        ID3D12Resource backbuffer,
        int width,
        int height)
    {
        uint unalignedRowBytes = (uint)(width * 4);
        uint alignedRowPitch = (unalignedRowBytes + RowPitchAlignment - 1) & ~(RowPitchAlignment - 1);
        ulong totalBytes = (ulong)alignedRowPitch * (ulong)height;

        ID3D12Resource readbackBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Readback),
            HeapFlags.None,
            ResourceDescription.Buffer(totalBytes),
            ResourceStates.CopyDest);

        var dstFootprint = new PlacedSubresourceFootPrint
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(
                SolidGeometryPipeline.RenderTargetFormat,
                (uint)width,
                (uint)height,
                depth: 1,
                rowPitch: alignedRowPitch)
        };

        commandList.CopyTextureRegion(
            new TextureCopyLocation(readbackBuffer, dstFootprint),
            0,
            0,
            0,
            new TextureCopyLocation(backbuffer, 0),
            null);

        return (readbackBuffer, alignedRowPitch);
    }

    /// <summary>
    /// Copies pixels out of a completed readback buffer into a tightly packed <see cref="CapturedFrameData"/>.
    /// Caller must ensure the GPU copy fence has completed first.
    /// </summary>
    public static unsafe CapturedFrameData ExtractPixels(
        ID3D12Resource readbackBuffer,
        int width,
        int height,
        uint rowPitch)
    {
        int tightRowBytes = width * 4;
        byte[] rgba = new byte[tightRowBytes * height];

        void* mapped = null;
        readbackBuffer.Map(0, &mapped);
        try
        {
            byte* sourceBase = (byte*)mapped;
            fixed (byte* dstBase = rgba)
            {
                for (int row = 0; row < height; row++)
                {
                    Buffer.MemoryCopy(
                        sourceBase + ((long)row * rowPitch),
                        dstBase + ((long)row * tightRowBytes),
                        tightRowBytes,
                        tightRowBytes);
                }
            }
        }
        finally
        {
            readbackBuffer.Unmap(0);
        }

        return new CapturedFrameData(width, height, rgba);
    }
}
