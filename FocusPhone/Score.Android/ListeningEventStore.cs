using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>
/// The on-device home of the raw listening history — SharedPreferences JSON via the unit-tested
/// <see cref="ListeningEventCodec"/>, capped to the most recent sessions by <see cref="ListeningHistory.Trim"/>.
/// The raw per-play history never leaves the phone by design; only the summarized Taste Profile syncs to
/// Drive. <see cref="Clear"/> backs the kill switch — turning learning off wipes what was gathered.
/// </summary>
public class ListeningEventStore
{
    private const string PreferencesName = "listeningHistory";
    private const string EventsKey = "events";
    private const int MaxSessions = 200;

    // The recorder on the main thread and the wrist's signals on the listener's both add to one history (P14 C2): each
    // read, admission and write is one step.
    private static readonly object OneHistory = new();

    private readonly ISharedPreferences preferences;

    public ListeningEventStore(Context context) =>
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    public IReadOnlyList<ListeningEvent> Load() =>
        ListeningEventCodec.Decode(preferences.GetString(EventsKey, null));

    /// <summary>
    /// Adds what was heard, each play counted once (<see cref="ListeningOnce.Admit"/>): a batch heard again, or a play the
    /// other device already counted, adds nothing. What was added and what was left out is the answer.
    /// </summary>
    public ListeningAdmission Append(IReadOnlyList<ListeningEvent> events)
    {
        if (events.Count == 0)
        {
            return new ListeningAdmission([], 0, 0);
        }

        lock (OneHistory)
        {
            var held = Load();
            var admission = ListeningOnce.Admit(held, events);
            if (admission.Admitted.Count == 0)
            {
                return admission;
            }

            var combined = new List<ListeningEvent>(held);
            combined.AddRange(admission.Admitted);
            var trimmed = ListeningHistory.Trim(combined, MaxSessions);
            preferences.Edit()!.PutString(EventsKey, ListeningEventCodec.Encode(trimmed))!.Apply();
            return admission;
        }
    }

    public void Clear() => preferences.Edit()!.Remove(EventsKey)!.Apply();
}
