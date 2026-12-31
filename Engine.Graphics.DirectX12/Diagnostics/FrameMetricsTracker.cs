using Dustline.Engine.Graphics.Abstractions;

namespace Dustline.Engine.Graphics.DirectX12.Diagnostics;

/// <summary>
/// Tracks per-frame CPU/GPU timings and computes median FPS and 1% low FPS over a fixed-capacity ring
/// buffer without allocating on the hot render path.
/// </summary>
public sealed class FrameMetricsTracker
{
    private readonly double[] _frameDurationsMs;
    private readonly double[] _sortScratch;
    private int _writeIndex;
    private int _sampleCount;

    /// <summary>Creates a frame metrics tracker with a fixed rolling sample window.</summary>
    public FrameMetricsTracker(int windowSize = 240)
    {
        if (windowSize < 10)
        {
            throw new ArgumentOutOfRangeException(nameof(windowSize), windowSize, "Window size must be at least 10 frames.");
        }

        _frameDurationsMs = new double[windowSize];
        _sortScratch = new double[windowSize];
    }

    /// <summary>Most recent per-frame telemetry snapshot.</summary>
    public RenderStatistics Latest { get; private set; }

    /// <summary>Number of frame intervals currently recorded in the rolling window.</summary>
    public int SampleCount => _sampleCount;

    /// <summary>Records one completed frame without heap allocations.</summary>
    public void RecordFrame(double frameIntervalMs, in RenderStatistics statistics)
    {
        Latest = statistics;

        if (double.IsFinite(frameIntervalMs) && frameIntervalMs > 0.0)
        {
            _frameDurationsMs[_writeIndex] = frameIntervalMs;
            _writeIndex = (_writeIndex + 1) % _frameDurationsMs.Length;
            if (_sampleCount < _frameDurationsMs.Length)
            {
                _sampleCount++;
            }
        }
    }

    /// <summary>
    /// Computes median FPS and 1% low FPS from recorded frame intervals.
    /// Returns <c>(0, 0)</c> when no samples have been recorded.
    /// </summary>
    public (double MedianFps, double OnePercentLowFps) ComputeFpsSummary()
    {
        if (_sampleCount == 0)
        {
            return (0.0, 0.0);
        }

        Array.Copy(_frameDurationsMs, _sortScratch, _sampleCount);
        Array.Sort(_sortScratch, 0, _sampleCount);

        double medianMs = _sortScratch[_sampleCount / 2];
        int p99Index = Math.Clamp((int)Math.Ceiling(_sampleCount * 0.99) - 1, 0, _sampleCount - 1);
        double p99Ms = _sortScratch[p99Index];

        double medianFps = medianMs > 0.0 ? 1000.0 / medianMs : 0.0;
        double onePercentLowFps = p99Ms > 0.0 ? 1000.0 / p99Ms : 0.0;
        return (medianFps, onePercentLowFps);
    }

    /// <summary>Clears accumulated samples.</summary>
    public void Reset()
    {
        _writeIndex = 0;
        _sampleCount = 0;
    }
}
