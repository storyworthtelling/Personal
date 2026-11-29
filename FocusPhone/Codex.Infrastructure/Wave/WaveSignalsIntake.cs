using Codex.Domain.Music;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// What the wrist heard, as Score's listening history keeps it (A18, P14 C2, W-6.1.8): each signal for a track the library
/// holds becomes the same <see cref="ListeningEvent"/> the phone's own recorder makes, its tags read from Score's track,
/// in a sitting of its own (<see cref="ListeningOnce.WristSessionId"/>), so plays on the watch count toward the taste
/// profile as plays on the phone do. A track the library does not hold is let go. The history takes them through
/// <see cref="ListeningOnce.Admit"/>, so a play is counted once.
/// </summary>
public static class WaveSignalsIntake
{
    public static IReadOnlyList<ListeningEvent> Events(WaveSignals signals, WaveLibrary library) =>
        signals.Heard
            .Select(heard => (Heard: heard, Track: library.Track(heard.Track)))
            .Where(pair => pair.Track is not null)
            .Select(pair => new ListeningEvent(
                pair.Track!.Id, pair.Track.DisplayGenre, pair.Track.DisplayArtist, pair.Track.DisplayAlbumArtist, Signal(pair.Heard.Signal),
                pair.Heard.Hour, ListeningOnce.WristSessionId(pair.Heard.Session), pair.Heard.At))
            .ToList();

    /// <summary>Score's answer: how many of the batch the history now holds, the ones it already held among them.</summary>
    public static SignalsKept Kept(WaveSignals signals, ListeningAdmission admission) =>
        new(signals.Id, Math.Min(admission.Admitted.Count + admission.AlreadyHeld, WaveLimits.Signals));

    // The wrist's words for Score's own passive signals.
    private static ListeningSignal Signal(WaveSignal signal) => signal switch
    {
        WaveSignal.Completed => ListeningSignal.Completed,
        WaveSignal.Skipped => ListeningSignal.Skipped,
        WaveSignal.Replayed => ListeningSignal.Replayed,
        WaveSignal.FromAlbum => ListeningSignal.PlayedFromAlbum,
        _ => ListeningSignal.PlayedFromShuffle,
    };
}
