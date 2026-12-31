using System.Numerics;
using Dustline.Engine.Rendering;

namespace Dustline.Editor;

/// <summary>
/// Something to look at that repeats itself: every step follows from the ones before, so any moment can be shown again
/// after a change by playing it once more from the beginning.
/// </summary>
public abstract class Bench
{
    protected const float StepSeconds = 1f / 60f;

    /// <summary>Steps since it began.</summary>
    public int Frame { get; private set; }

    /// <summary>Steps until it begins again.</summary>
    public abstract int Length { get; }

    /// <summary>How far each palm is from where it belongs, left first, in meters.</summary>
    public abstract (float Left, float Right) GripErrors { get; }

    /// <summary>Shoulder, elbow and wrist of an arm in the world.</summary>
    public abstract (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist) Arm(bool isLeft);

    public abstract RenderFrameState Frames(float aspect);

    public void Begin()
    {
        Frame = 0;
        Prepare();
    }

    public void Step()
    {
        if (Frame >= Length)
        {
            Begin();
        }

        Advance();
        Frame++;
    }

    /// <summary>Plays it from the beginning up to this step.</summary>
    public void GoTo(int frame)
    {
        Begin();
        while (Frame < Math.Clamp(frame, 1, Length))
        {
            Step();
        }
    }

    protected abstract void Prepare();

    protected abstract void Advance();
}
