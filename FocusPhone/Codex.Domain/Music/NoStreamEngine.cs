namespace Codex.Domain.Music;

/// <summary>Stands in for a streaming service where it can't play: every song is refused, and the queue steps past it.</summary>
/// <param name="service">What the log calls whatever plays the rest of the queue.</param>
/// <param name="patience">How long that may take to its first sound.</param>
public sealed class NoStreamEngine(string service, TimeSpan patience) : IStreamEngine
{
    public string Service => service;

    public TimeSpan Patience => patience;

    public event Action<string?>? TrackEnded
    {
        add { }
        remove { }
    }

    public event Action<StreamFailure, string?>? PlaybackError;

    public event Action? StateChanged
    {
        add { }
        remove { }
    }

    public event Action<bool>? PlayingChanged
    {
        add { }
        remove { }
    }

    public StreamEngineState State => StreamEngineState.Paused;

    public string? StateName => null;

    public double PositionSeconds => 0;

    public double? DurationSeconds => null;

    public StreamPreview? Preview => null;

    public void Load(string songId)
    {
    }

    public void Play() => PlaybackError?.Invoke(StreamFailure.NotAllowed, null);

    public void Pause()
    {
    }

    public void Seek(double seconds)
    {
    }

    public void Release()
    {
    }
}
