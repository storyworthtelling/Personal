using Watch.Domain.Keys;

namespace Watch.Domain.Wave.Sources;

/// <summary>How a start on the watch goes.</summary>
public enum StartStep
{
    /// <summary>The watch fetches it and plays.</summary>
    Play,

    /// <summary>The phone plays it instead (A62; or no token, and the phone is near).</summary>
    OnPhone,

    /// <summary>Nothing plays: say why.</summary>
    Say,
}

/// <summary>The step, and the sentence when it is <see cref="StartStep.Say"/>.</summary>
public sealed record StartDecision(StartStep Step, string? Sentence);

/// <summary>
/// Whether the watch can play an item itself (W-6.1.2, A62, A83): it needs where to fetch it from (held, or asked of the phone)
/// and, for an owned track, a read-only token (the watch's own account first, the phone's handover second). With neither
/// token, or a track that plays only through the phone, the phone plays it when it is near; otherwise the wrist says why in
/// one plain sentence.
/// </summary>
public static class WristStart
{
    public static bool NeedsToken(SourceMessage? source) => source is TrackSource;

    public static StartDecision Decide(SourceMessage? source, WatchTokenAnswer? token, bool phoneNear, bool phoneReachable)
    {
        var phone = phoneNear && phoneReachable;
        return source switch
        {
            EpisodeSource => Play,
            TrackSource when token?.Token is not null => Play,
            TrackSource when phone => OnPhone,
            TrackSource => Say(WaveWords.For(token?.Trouble is { } trouble and not TokenTrouble.None ? trouble : TokenTrouble.Unreachable)!),
            NoSource { Why: SourceRefusal.Unknown } => Say(WaveWords.CantPlay),
            _ when phone => OnPhone,
            _ => Say(WaveWords.NeedsPhone),
        };
    }

    private static readonly StartDecision Play = new(StartStep.Play, null);

    private static readonly StartDecision OnPhone = new(StartStep.OnPhone, null);

    private static StartDecision Say(string sentence) => new(StartStep.Say, sentence);
}
