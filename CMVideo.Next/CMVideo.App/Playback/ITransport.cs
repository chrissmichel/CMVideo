namespace CMVideo.App.Playback;

/// <summary>What the player bar can control. Music and video both implement it.</summary>
public interface ITransport
{
    bool IsPlaying { get; }
    TimeSpan Position { get; }
    TimeSpan Duration { get; }

    /// <summary>0 to 1.</summary>
    double Volume { get; set; }

    /// <summary>The part to play over and over, or null to play on to the end.</summary>
    LoopRange? Loop { get; set; }

    void Pause();
    void Resume();
    void Stop();
    void Seek(TimeSpan position);
}
