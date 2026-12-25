using Android.Content;
using Codex.Domain.Audio;
using Codex.Infrastructure.Podcasts;
using Codex.Infrastructure.Wave;

namespace Score;

/// <summary>
/// Persists a play queue — the ordered list of media ids the owner has lined up —
/// so a queue built by hand or by auto-arrange survives closing the app. A thin
/// <see cref="ISharedPreferences"/> adapter over <see cref="QueueCodec"/> (order
/// matters, so it is one JSON string, not a StringSet).
///
/// There are <b>two</b>, one per medium, in separate preference files. That is the
/// whole point: putting an album on must not cost the owner the run of episodes
/// they had assembled, and each queue has to still be there when they come back to
/// it. One store class rather than two because the shape is identical — only the
/// file name differs, and each is frozen, since renaming one orphans a queue the
/// owner built by hand.
///
/// Local only: a queue is re-derivable intent tied to what is on this device, so —
/// like the episode cache — it is deliberately excluded from the Drive backup.
/// </summary>
public class QueueStore
{
    private const string PodcastPreferencesName = "podcast-queue";
    private const string MusicPreferencesName = "music-queue";
    private const string QueueKey = "orderedEpisodeIds";
    private const string PinnedKey = "pinnedMediaIds";
    private const string ArrangementKey = "arrangement";
    private const string WaveEditKey = "waveEdit";
    private const string ChangedAtKey = "waveChangedAt";
    private const string RadioSeedKey = "radioSeed";

    private readonly ISharedPreferences preferences;

    private QueueStore(Context context, string preferencesName)
    {
        preferences = context.GetSharedPreferences(preferencesName, FileCreationMode.Private)!;
    }

    /// <summary>The run of episodes, which survives any amount of music.</summary>
    public static QueueStore ForPodcasts(Context context) => new(context, PodcastPreferencesName);

    /// <summary>The run of tracks, which survives any amount of podcast.</summary>
    public static QueueStore ForMusic(Context context) => new(context, MusicPreferencesName);

    public IReadOnlyList<string> Load() =>
        QueueCodec.Decode(preferences.GetString(QueueKey, null));

    /// <summary>The order, and when it last changed (a save of the same order keeps its moment; the release C fix round, finding 3).</summary>
    public void Save(IReadOnlyList<string> ids)
    {
        var changed = WaveQueues.ChangedAt(Load(), ids, LoadChangedAt(), DateTimeOffset.UtcNow);
        preferences.Edit()!
            .PutString(QueueKey, QueueCodec.Encode(ids))!
            .PutLong(ChangedAtKey, changed.ToUnixTimeMilliseconds())!
            .Apply();
    }

    /// <summary>
    /// When the stored order last changed, so a phone edit is dated by the owner's change rather than by the wrist's next ask;
    /// null for a queue saved before this was kept.
    /// </summary>
    public DateTimeOffset? LoadChangedAt() =>
        preferences.Contains(ChangedAtKey) ? DateTimeOffset.FromUnixTimeMilliseconds(preferences.GetLong(ChangedAtKey, 0)) : null;

    /// <summary>
    /// What the owner put in this queue by hand, in the order they did it. Kept apart
    /// from the queue itself because a standing arrangement rebuilds the queue and
    /// must not be able to throw these away.
    /// </summary>
    public IReadOnlyList<string> LoadPinned() =>
        QueueCodec.Decode(preferences.GetString(PinnedKey, null));

    public void SavePinned(IReadOnlyList<string> ids) =>
        preferences.Edit()!.PutString(PinnedKey, QueueCodec.Encode(ids))!.Apply();

    /// <summary>
    /// The standing rule that rebuilds this queue, or <see cref="QueueArrangement.Manual"/>
    /// for a queue that is only ever what was put in it. Music leaves this at Manual.
    /// </summary>
    public QueueArrangement LoadArrangement() =>
        (QueueArrangement)preferences.GetInt(ArrangementKey, (int)QueueArrangement.Manual);

    public void SaveArrangement(QueueArrangement arrangement) =>
        preferences.Edit()!.PutInt(ArrangementKey, (int)arrangement)!.Apply();

    /// <summary>
    /// The edit this queue last was on the one queue Score and Wave share (P14 C2): its run, who made it and the order it
    /// was, so a restart neither loses the run nor takes the stored order for a new edit. Null when none is held.
    /// </summary>
    public QueueEdit? LoadEdit() => QueueEditCodec.Decode(preferences.GetString(WaveEditKey, null));

    public void SaveEdit(QueueEdit edit) =>
        preferences.Edit()!.PutString(WaveEditKey, QueueEditCodec.Encode(edit))!.Apply();

    /// <summary>The song the stored music run is a radio from (board 4), or null when it is an ordinary queue.</summary>
    public string? LoadRadioSeed() => preferences.GetString(RadioSeedKey, null);

    public void SaveRadioSeed(string? seedId)
    {
        var edit = preferences.Edit()!;
        if (seedId is null)
        {
            edit.Remove(RadioSeedKey);
        }
        else
        {
            edit.PutString(RadioSeedKey, seedId);
        }

        edit.Apply();
    }
}
