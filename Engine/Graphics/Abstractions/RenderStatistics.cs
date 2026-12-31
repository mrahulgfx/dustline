namespace Dustline.Engine.Graphics.Abstractions;

/// <summary>
/// Per-frame renderer performance and memory telemetry snapshot.
/// </summary>
/// <remarks>
/// Hardware metrics that cannot be queried on the active backend (such as GPU timestamp duration
/// or dedicated VRAM usage on the software fallback) are left <c>null</c> rather than fabricated.
/// </remarks>
/// <param name="CpuFrameTimeMilliseconds">CPU time spent preparing and submitting the frame in milliseconds.</param>
/// <param name="GpuFrameTimeMilliseconds">Measured GPU frame execution time in milliseconds, or <c>null</c> if unsupported.</param>
/// <param name="DrawCallCount">Number of draw calls submitted for this frame.</param>
/// <param name="TriangleCount">Number of triangles submitted for this frame.</param>
/// <param name="ManagedBytesAllocated">Managed heap bytes allocated on the render thread during this frame.</param>
/// <param name="DedicatedVideoMemoryUsageBytes">Current DXGI dedicated VRAM usage in bytes, or <c>null</c> if unavailable.</param>
public readonly record struct RenderStatistics(
    double CpuFrameTimeMilliseconds,
    double? GpuFrameTimeMilliseconds,
    int DrawCallCount,
    int TriangleCount,
    long ManagedBytesAllocated,
    ulong? DedicatedVideoMemoryUsageBytes);
