namespace Codex.Domain.Post;

/// <summary>The road a voicemail reached Post by.</summary>
public enum VoicemailRoute
{
    /// <summary>A voicemail row in the phone's call log (the dialer's visual voicemail).</summary>
    CallLog,

    /// <summary>Google Fi's "Voicemails by text": the transcript as a text.</summary>
    FiText,

    /// <summary>A notification some app posted about a voicemail.</summary>
    Notification,
}

/// <summary>One voicemail as Post saw it: an id to count it once by, its road, and whether it brought words or a recording.</summary>
public sealed record VoicemailSeen(string Id, VoicemailRoute Route, bool Words, bool Recording);

/// <summary>
/// Where a voicemail's recording is (Release 2, the owner's answer "Not sure, find out"): every voicemail Post sees is
/// counted once, by the road it came and what it carried, and each pass that saw a new one logs one line, so the weekly
/// log loop shows where the audio lives before anything plays it. Counts and kinds only: never a number, a name or a
/// word of the message.
/// </summary>
public static class VoicemailFindings
{
    /// <summary>How many voicemails are remembered as already counted.</summary>
    public const int Keep = 200;

    /// <summary>The voicemails not counted before, and what to remember now (the newest <see cref="Keep"/>).</summary>
    public static (IReadOnlyList<VoicemailSeen> Fresh, IReadOnlyList<string> Remembered) Sort(
        IEnumerable<VoicemailSeen> seen, IReadOnlyList<string> remembered)
    {
        var known = remembered.ToHashSet(StringComparer.Ordinal);
        var fresh = new List<VoicemailSeen>();
        var memory = remembered.ToList();
        foreach (var voicemail in seen)
        {
            if (known.Add(voicemail.Id))
            {
                fresh.Add(voicemail);
                memory.Add(voicemail.Id);
            }
        }
        return (fresh, memory.Skip(Math.Max(0, memory.Count - Keep)).ToList());
    }

    /// <summary>"VOICEMAILS 2 new: call log 1 (0 with words, 1 with a recording); …", or null when nothing is new.</summary>
    public static string? Line(IReadOnlyList<VoicemailSeen> fresh)
    {
        if (fresh.Count == 0)
        {
            return null;
        }
        var roads = fresh.GroupBy(voicemail => voicemail.Route).OrderBy(road => road.Key).Select(road =>
            $"{Word(road.Key)} {road.Count()} ({road.Count(v => v.Words)} with words, {road.Count(v => v.Recording)} with a recording)");
        return $"VOICEMAILS {fresh.Count} new: {string.Join("; ", roads)}"; // not copy: a log line
    }

    /// <summary>Whether a notification is about a voicemail: its channel names one, or its category is the voicemail category.</summary>
    public static bool IsVoicemailNotice(string? channelId, string? category) =>
        (channelId?.Contains("voicemail", StringComparison.OrdinalIgnoreCase) ?? false) // not copy: a channel id
        || string.Equals(category, "voicemail", StringComparison.OrdinalIgnoreCase); // not copy: a category id

    private static string Word(VoicemailRoute route) => route switch
    {
        VoicemailRoute.CallLog => "call log", // not copy: a log line
        VoicemailRoute.FiText => "Fi text", // not copy: a log line
        _ => "notification", // not copy: a log line
    };
}
