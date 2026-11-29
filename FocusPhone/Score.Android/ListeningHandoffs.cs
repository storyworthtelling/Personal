using Codex.Domain.Music;

namespace Score;

/// <summary>What the wrist did to a play on the phone that the phone's recorder is to know of (P14 C2).</summary>
internal enum HandoffKind
{
    /// <summary>A play moved to the watch: the phone's recorder lets it go, uncounted, since the watch counts it.</summary>
    HandOver,

    /// <summary>A play moved here from the watch, mid-way: the phone's recorder counts it from where it was.</summary>
    TakeOver,

    /// <summary>The wrist started a queue item on the phone: a selection the phone's recorder counts as its own.</summary>
    Begin,
}

/// <summary>One such change: the item (for a hand-over), or the selection and where in it, and when.</summary>
internal sealed record Handoff(HandoffKind Kind, string MediaId, IReadOnlyList<Track> Tracks, int Index, TimeSpan Position, DateTimeOffset At);

/// <summary>
/// The bridge from Score's listener to its listening recorder (P14 C2): the recorder lives with Score's screen
/// (<see cref="ListeningLog"/>), which samples the player while it is open, and a control from the wrist lands in the
/// playback service, so the service leaves a note here and the recorder takes it on its next sample. In memory only, the
/// newest <see cref="Most"/>; a note older than <see cref="Life"/> is let go, since the play it was about has moved on.
/// </summary>
internal static class ListeningHandoffs
{
    public const int Most = 32;

    public static readonly TimeSpan Life = TimeSpan.FromMinutes(5);

    private static readonly object Gate = new();
    private static readonly Queue<Handoff> Notes = new();

    public static void Leave(Handoff handoff)
    {
        lock (Gate)
        {
            Notes.Enqueue(handoff);
            while (Notes.Count > Most)
            {
                Notes.Dequeue();
            }
        }
    }

    /// <summary>Every note still fresh at <paramref name="now"/>, in the order left, and none kept.</summary>
    public static IReadOnlyList<Handoff> Drain(DateTimeOffset now)
    {
        lock (Gate)
        {
            var fresh = Notes.Where(note => now - note.At <= Life).ToList();
            Notes.Clear();
            return fresh;
        }
    }
}
