using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Score.Google;

namespace Score;

/// <summary>
/// Listens to the middle of a song in the owner's Drive for its tempo (<see cref="TempoDetector"/>), fetching only the part
/// of the file it needs. Nothing it hears is kept but the tempo.
/// </summary>
public sealed class DriveTempoListener(
    DeviceAccountTokenProvider tokens, IReadOnlyDictionary<string, MusicFileVersion> files) : ITempoListener
{
    // A song is a few seconds' work; past this the codec or the connection has stuck.
    private static readonly TimeSpan LongestListen = TimeSpan.FromSeconds(90);

    public Task<TempoReading?> ListenAsync(Track track, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var (from, length) = TempoDetector.PassageOf(track);
        var samples = new List<float>();
        var rate = DriveSound.Read(track, from, length, tokens, files, LongestListen, (sound, _) => samples.AddRange(sound), cancellationToken);
        return TempoDetector.Read(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(samples), rate);
    }, cancellationToken);
}
