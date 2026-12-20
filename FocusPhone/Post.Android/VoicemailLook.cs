using Android.Content;
using Android.Provider;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// Finds out where a voicemail's recording is (Release 2, the owner's answer "Not sure, find out"): after every sync it
/// looks at the voicemails in the call log (whether the dialer left words and a recording link on the row) and the ones
/// Google Fi sent as texts, and the notification listener hands over any notification about a voicemail. Each is
/// counted once (prefs <c>voicemailFindings</c>, the newest <see cref="VoicemailFindings.Keep"/> ids) and a pass that
/// saw something new logs one line, counts and roads only (<see cref="VoicemailFindings.Line"/>). Nothing is played,
/// fetched or kept beyond the ids.
/// </summary>
internal static class VoicemailLook
{
    private const string PrefsName = "voicemailFindings"; // not copy: a preferences file name
    private const string SeenKey = "seen"; // not copy: a preferences key
    private static readonly object Gate = new();

    /// <summary>One look after a sync. Never throws: a log line is never worth a failed sync.</summary>
    public static void AfterSync(Context context)
    {
        try
        {
            var seen = new List<VoicemailSeen>();
            seen.AddRange(CallLogVoicemails(context));
            seen.AddRange(MailboxSources.LiveTail(context)
                .Where(item => item.Kind == TimelineItemKind.Voicemail && item.SourceId.StartsWith("fivm:", StringComparison.Ordinal)) // not copy: FiVoicemail's id prefix
                .Select(item => new VoicemailSeen(item.SourceId, VoicemailRoute.FiText, Words: !string.IsNullOrWhiteSpace(item.Snippet), Recording: false)));
            Note(context, seen);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Voicemail", "VOICEMAILS look failed", e); // not copy: a log line
        }
    }

    /// <summary>A notification about a voicemail: counted by its key and when it was posted, never its words.</summary>
    public static void Notice(Context context, string key, long postedAt, bool words) =>
        Note(context, [new VoicemailSeen(StableId($"notice:{key}:{postedAt}"), VoicemailRoute.Notification, words, Recording: false)]);

    // A string's own hash changes with every process, so a notice is remembered by a digest of its key instead.
    private static string StableId(string value) =>
        "notice:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)))[..16]; // not copy: an id

    private static void Note(Context context, IReadOnlyList<VoicemailSeen> seen)
    {
        string? line;
        lock (Gate)
        {
            var prefs = context.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
            var remembered = (prefs.GetString(SeenKey, null) ?? string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var (fresh, memory) = VoicemailFindings.Sort(seen, remembered);
            if (fresh.Count == 0)
            {
                return;
            }
            prefs.Edit()!.PutString(SeenKey, string.Join('\n', memory))!.Apply();
            line = VoicemailFindings.Line(fresh);
        }
        if (line is not null)
        {
            PostDiagnostics.LogInfo("Voicemail", line);
        }
    }

    // The call log's voicemail rows: whether the dialer wrote a transcription and left a link to the recording.
    private static IEnumerable<VoicemailSeen> CallLogVoicemails(Context context)
    {
        var found = new List<VoicemailSeen>();
        using var cursor = context.ContentResolver!.Query(
            CallLog.Calls.ContentUri!,
            [CallLog.Calls.InterfaceConsts.Id, CallLog.Calls.Transcription, CallLog.Calls.VoicemailUri],
            $"{CallLog.Calls.Type} = ?", [((int)CallType.Voicemail).ToString(System.Globalization.CultureInfo.InvariantCulture)], null);
        while (cursor is not null && cursor.MoveToNext())
        {
            found.Add(new VoicemailSeen(
                "calllog:" + cursor.GetString(0), // not copy: an id
                VoicemailRoute.CallLog,
                Words: !cursor.IsNull(1) && !string.IsNullOrWhiteSpace(cursor.GetString(1)),
                Recording: !cursor.IsNull(2) && !string.IsNullOrWhiteSpace(cursor.GetString(2))));
        }
        return found;
    }
}
