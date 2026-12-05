namespace Watch.Domain.Wave;

/// <summary>What stood between the wrist and an answer from the phone.</summary>
public enum WaveTrouble
{
    /// <summary>No phone carrying Score was in reach.</summary>
    NoPhone,

    /// <summary>The phone was asked and did not answer within the wait.</summary>
    NoAnswer,

    /// <summary>An answer came that would not read.</summary>
    Unreadable,

    /// <summary>The library kept changing on the phone while its pages were gathered.</summary>
    Changing,
}

/// <summary>What an ask waits for and what an answer is for: its path, and the key that tells one ask's answer from another's.</summary>
public readonly record struct WaveTicket(string Path, string? Id);

/// <summary>
/// The wrist's half of Wave's exchange (P14 C3), as <c>DashExchange</c> is Dash's: Score answers on the path it was asked on,
/// once, to the node that asked (C2), so each answer is matched to the ask waiting for it, a library page by its part and
/// number, a queue by its medium (the wrist's own edit is answered with the merged queue, so it is an ask too), a control and
/// a batch of signals by the wrist's own name for them, a picture by its item. A position report of the watch's own is told,
/// and nothing answers it.
/// </summary>
public static class WaveExchange
{
    public static WaveTicket? Awaits(WaveMessage asked) => asked switch
    {
        LibraryAsk ask => new WaveTicket(ask.Path, PageOf(ask.Part, ask.Page)),
        QueueAsk ask => new WaveTicket(ask.Path, WaveCodec.Word(ask.Medium)),
        WaveQueue edit => new WaveTicket(edit.Path, WaveCodec.Word(edit.Medium)),
        PositionAsk ask => new WaveTicket(ask.Path, null),
        WaveRemote remote => new WaveTicket(remote.Path, remote.Id),
        WaveSignals signals => new WaveTicket(signals.Path, signals.Id),
        SettingsAsk ask => new WaveTicket(ask.Path, null),
        ArtAsk ask => new WaveTicket(ask.Path, ask.Id),
        _ => null,
    };

    public static WaveTicket? Answers(WaveMessage answer) => answer switch
    {
        LibraryTracks page => new WaveTicket(page.Path, PageOf(LibraryPart.Tracks, page.Page)),
        LibraryPlaylists page => new WaveTicket(page.Path, PageOf(LibraryPart.Playlists, page.Page)),
        LibraryEpisodes page => new WaveTicket(page.Path, PageOf(LibraryPart.Episodes, page.Page)),
        WaveQueue queue => new WaveTicket(queue.Path, WaveCodec.Word(queue.Medium)),
        WavePosition position => new WaveTicket(position.Path, null),
        RemoteDone done => new WaveTicket(done.Path, done.Id),
        SignalsKept kept => new WaveTicket(kept.Path, kept.Id),
        WaveSettings settings => new WaveTicket(settings.Path, null),
        WaveArt art => new WaveTicket(art.Path, art.Id),
        _ => null,
    };

    public static TimeSpan WaitFor(WaveMessage asked) => asked is WaveRemote ? WaveWaits.RemoteAnswer : WaveWaits.Answer;

    // A page is told from another by its part and its number.
    private static string PageOf(LibraryPart part, int page) => $"{WaveCodec.Word(part)}:{page.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
}
