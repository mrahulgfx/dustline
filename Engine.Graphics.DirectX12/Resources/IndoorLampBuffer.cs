using System.Numerics;
using Dustline.Engine.Scene;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Constant buffer of ceiling lamps with the room each one lights, matching <c>cbuffer IndoorLamps : register(b3)</c>
/// in <c>Shaders/Materials/TexturedEnvironment.hlsl</c>. Written once because the lamps never move.
/// </summary>
internal sealed unsafe class IndoorLampBuffer : IDisposable
{
    private const int VectorsPerLamp = 3;
    // One vector for the count, then the lamps, rounded up to D3D12's 256-byte constant buffer placement.
    private const int SizeInBytes = ((((1 + (LevelEnvironment.MaxLamps * VectorsPerLamp)) * 16) + 255) / 256) * 256;

    private readonly ID3D12Resource _buffer;

    public IndoorLampBuffer(ID3D12Device device, LevelEnvironment environment)
    {
        _buffer = device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None,
            ResourceDescription.Buffer(SizeInBytes), ResourceStates.GenericRead);

        void* mapped = null;
        _buffer.Map(0, &mapped);
        var data = new Span<Vector4>(mapped, SizeInBytes / 16);
        data.Clear();
        int count = 0;
        foreach (LevelEnvironment.Room room in environment.Rooms)
        {
            foreach (float[] lamp in room.Lamps)
            {
                int first = 1 + (count++ * VectorsPerLamp);
                data[first] = new Vector4(new Vector3(lamp), room.IsOutdoors ? 2f : room.HasWhiteLight ? 0f : 1f);
                data[first + 1] = new Vector4(new Vector3(room.Min), 1f);
                data[first + 2] = new Vector4(new Vector3(room.Max), 1f);
            }
        }

        data[0].X = BitConverter.Int32BitsToSingle(count);
        _buffer.Unmap(0);
    }

    public ulong GpuAddress => _buffer.GPUVirtualAddress;

    public void Dispose() => _buffer.Dispose();
}
