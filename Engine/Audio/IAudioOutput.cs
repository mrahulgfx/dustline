namespace Dustline.Engine.Audio;

/// <summary>Preloaded stereo playback. The caller owns and disposes the device.</summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>Whether the slot still has samples to play.</summary>
    bool Playing(int slot);

    /// <summary>Start a cached clip on an idle slot at the given playback ratio and stereo gains.</summary>
    void Start(int slot, string name, float speed, float left, float right, bool loop);

    /// <summary>Adjust linear stereo gains while playing.</summary>
    void SetGain(int slot, float left, float right);

    /// <summary>Hold all slots where they are, or let them go on.</summary>
    void Pause(bool isPaused);

    /// <summary>Stop and empty one slot.</summary>
    void Stop(int slot);
}
