namespace Dustline.Engine.Core;

/// <summary>
/// Accumulates real frame durations and advances simulation in deterministic fixed-size steps.
/// </summary>
/// <remarks>
/// Incoming frame deltas are clamped to <see cref="MaxFrameDeltaSeconds"/> to prevent a spiral of
/// death after debugger pauses, window drags, or temporary frame hitches.
/// </remarks>
public sealed class FixedTimestepLoop
{
    /// <summary>Default fixed simulation step duration in seconds (60 Hz).</summary>
    public const double DefaultStepSeconds = 1.0 / 60.0;

    /// <summary>Default upper bound applied to a single frame delta in seconds.</summary>
    public const double DefaultMaxFrameDeltaSeconds = 0.1;

    private double _accumulatedSeconds;

    /// <summary>
    /// Creates a fixed-timestep accumulator.
    /// </summary>
    /// <param name="stepSeconds">Duration of each simulation tick in seconds. Must be positive and finite.</param>
    /// <param name="maxFrameDeltaSeconds">Maximum elapsed time accepted per frame in seconds. Must be at least <paramref name="stepSeconds"/>.</param>
    public FixedTimestepLoop(
        double stepSeconds = DefaultStepSeconds,
        double maxFrameDeltaSeconds = DefaultMaxFrameDeltaSeconds)
    {
        if (!double.IsFinite(stepSeconds) || stepSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(stepSeconds), stepSeconds, "Step duration must be positive and finite.");
        }

        if (!double.IsFinite(maxFrameDeltaSeconds) || maxFrameDeltaSeconds < stepSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxFrameDeltaSeconds),
                maxFrameDeltaSeconds,
                "Max frame delta must be finite and greater than or equal to step duration.");
        }

        StepSeconds = stepSeconds;
        StepSecondsSingle = (float)stepSeconds;
        MaxFrameDeltaSeconds = maxFrameDeltaSeconds;
    }

    /// <summary>Fixed duration of one simulation tick in seconds.</summary>
    public double StepSeconds { get; }

    /// <summary>Fixed duration of one simulation tick as a single-precision float in seconds.</summary>
    public float StepSecondsSingle { get; }

    /// <summary>Maximum frame delta accepted per <see cref="Advance"/> call in seconds.</summary>
    public double MaxFrameDeltaSeconds { get; }

    /// <summary>
    /// Fraction of the next simulation step currently accumulated, in the range [0, 1).
    /// Useful for frame-rate-independent render interpolation.
    /// </summary>
    public double InterpolationAlpha => _accumulatedSeconds / StepSeconds;

    /// <summary>
    /// Advances the accumulator by <paramref name="elapsedSeconds"/> and invokes <paramref name="stepAction"/>
    /// once for each full fixed step.
    /// </summary>
    /// <param name="elapsedSeconds">Wall-clock time since the previous frame in seconds. Non-positive values are ignored.</param>
    /// <param name="stepAction">Simulation callback invoked with <see cref="StepSecondsSingle"/>.</param>
    /// <returns>The number of fixed simulation steps executed during this call.</returns>
    public int Advance(double elapsedSeconds, Action<float> stepAction)
    {
        ArgumentNullException.ThrowIfNull(stepAction);

        if (!double.IsFinite(elapsedSeconds) || elapsedSeconds <= 0.0)
        {
            return 0;
        }

        _accumulatedSeconds += Math.Min(MaxFrameDeltaSeconds, elapsedSeconds);

        int stepsExecuted = 0;
        while (_accumulatedSeconds >= StepSeconds)
        {
            stepAction(StepSecondsSingle);
            _accumulatedSeconds -= StepSeconds;
            stepsExecuted++;
        }

        return stepsExecuted;
    }

    /// <summary>
    /// Clears any unconsumed sub-step time. Call when resuming from a pause or loading a new level.
    /// </summary>
    public void Reset() => _accumulatedSeconds = 0.0;
}
