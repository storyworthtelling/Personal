namespace Codex.Domain.Music;

/// <summary>What <see cref="ListeningOnce.Admit"/> made of a batch: the events to keep, and how many it left out and why.</summary>
/// <param name="AlreadyHeld">Events the history already holds: heard again, and still counted once.</param>
/// <param name="CountedElsewhere">Events for a play the other device already counted, and so left out.</param>
public sealed record ListeningAdmission(IReadOnlyList<ListeningEvent> Admitted, int AlreadyHeld, int CountedElsewhere);

/// <summary>
/// One play is counted once (P14 C2, W-6.1.8): the phone's recorder counts what the phone played, Wave counts what the
/// watch played, and Score's one history takes both. Every event that reaches the history goes through
/// <see cref="Admit"/>, from either side, so the history never holds two records of one play: an event it already holds
/// (a batch heard again) is not added twice, and an event for a track the other device counted within
/// <see cref="SamePlay"/> of it is left out, since that is the same play heard from both ends (the first record stands).
/// A sitting heard on the watch is told apart by its session id (<see cref="WristSession"/>), so no stored shape changes.
/// The window is chosen, not measured: a track played on one device and again on the other within it counts once.
/// </summary>
public static class ListeningOnce
{
    /// <summary>What a session id heard on the watch starts with; the phone's own are bare hex.</summary>
    public const string WristSession = "wave:";

    /// <summary>How near in time two records of one track, one from each device, are taken for the same play.</summary>
    public static readonly TimeSpan SamePlay = TimeSpan.FromMinutes(15);

    /// <summary>Whether an event was heard on the watch.</summary>
    public static bool FromWrist(ListeningEvent listening) => listening.SessionId.StartsWith(WristSession, StringComparison.Ordinal);

    /// <summary>The session id Score keeps for a sitting the wrist named.</summary>
    public static string WristSessionId(string sitting) => WristSession + sitting;

    /// <summary>The events of <paramref name="incoming"/> to add beside <paramref name="held"/>, each play counted once.</summary>
    public static ListeningAdmission Admit(IReadOnlyList<ListeningEvent> held, IReadOnlyList<ListeningEvent> incoming)
    {
        var known = held.Select(Key).ToHashSet();
        var plays = held.ToList();
        var admitted = new List<ListeningEvent>();
        var again = 0;
        var elsewhere = 0;
        foreach (var listening in incoming)
        {
            if (!known.Add(Key(listening)))
            {
                again++;
                continue;
            }
            if (plays.Any(play => SamePlayElsewhere(play, listening)))
            {
                elsewhere++;
                continue;
            }
            admitted.Add(listening);
            plays.Add(listening);
        }
        return new ListeningAdmission(admitted, again, elsewhere);
    }

    // One event, whatever tags it was read with: the track, the signal, the sitting and the moment.
    private static (string Track, ListeningSignal Signal, string Session, DateTimeOffset At) Key(ListeningEvent listening) =>
        (listening.TrackId, listening.Signal, listening.SessionId, listening.AtUtc);

    // The same track, near enough in time, recorded by the other device.
    private static bool SamePlayElsewhere(ListeningEvent held, ListeningEvent listening) =>
        FromWrist(held) != FromWrist(listening)
        && string.Equals(held.TrackId, listening.TrackId, StringComparison.Ordinal)
        && (held.AtUtc - listening.AtUtc).Duration() <= SamePlay;
}
