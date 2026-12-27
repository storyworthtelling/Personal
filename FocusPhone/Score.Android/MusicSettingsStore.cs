using System.Globalization;
using Android.Content;
using Codex.Domain.Music;

namespace Score;

/// <summary>
/// The music side's small settings: the signed-in Google account email and the
/// chosen Drive music-folder id. Static SharedPreferences via the application
/// context, so the token provider (which has no Activity) can read the account.
/// </summary>
public static class MusicSettingsStore
{
    private const string PreferencesName = "music";
    private const string AccountKey = "googleAccountEmail";
    private const string FolderKey = "musicFolderId";
    private const string LearningKey = "listeningGeniusEnabled";
    private const string LastRefreshKey = "tasteLastRefreshUtc";
    private const string FridayMusicKey = "fridayMusicCount";
    private const string FridayPodcastKey = "fridayPodcastCount";
    private const string TempoGapKey = "tempoGap";
    private const string LastGreetingDateKey = "lastGreetingLocalDate";
    private const string CrossfadeSecondsKey = "crossfadeSeconds";
    private const string AlbumsStraightThroughKey = "albumsStraightThrough";
    private const string CrossfadePodcastsKey = "crossfadePodcasts";
    private const string PlayingShowsWordsKey = "playingShowsWords";
    private const string PlayingSideKey = "playingSide";
    private const string ChartPartKey = "chartPart";
    private const string TabletPartsKey = "tabletParts";
    private const string OtherStreamingKey = "usesOtherStreaming";

    private static ISharedPreferences Preferences =>
        global::Android.App.Application.Context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    public static string? GoogleAccountEmail
    {
        get => Preferences.GetString(AccountKey, null);
        set => Preferences.Edit()!.PutString(AccountKey, value)!.Apply();
    }

    /// <summary>Whether streamed songs play with the other service (<see cref="StreamingService.Switch"/>). Off to start.</summary>
    public static bool UsesOtherStreaming
    {
        get => Preferences.GetBoolean(OtherStreamingKey, false);
        set => Preferences.Edit()!.PutBoolean(OtherStreamingKey, value)!.Apply();
    }

    public static string? MusicFolderId
    {
        get => Preferences.GetString(FolderKey, null);
        set => Preferences.Edit()!.PutString(FolderKey, value)!.Apply();
    }

    /// <summary>The instrument a chart was last read for, so the next one opens on it.</summary>
    public static Codex.Domain.Charts.ChartPart ChartPart
    {
        get => Enum.TryParse<Codex.Domain.Charts.ChartPart>(Preferences.GetString(ChartPartKey, null), out var part) ? part : default;
        set => Preferences.Edit()!.PutString(ChartPartKey, value.ToString())!.Apply();
    }

    /// <summary>The parts of a chart last sent to the reMarkable, ticked again next time; null before the first.</summary>
    public static IReadOnlyList<Codex.Domain.Charts.TabletPart>? TabletParts
    {
        get => Preferences.GetString(TabletPartsKey, null)?.Split(',')
            .Select(name => Enum.TryParse<Codex.Domain.Charts.TabletPart>(name, out var part) ? part : (Codex.Domain.Charts.TabletPart?)null)
            .OfType<Codex.Domain.Charts.TabletPart>().ToList();
        set => Preferences.Edit()!.PutString(TabletPartsKey, value is null ? null : string.Join(',', value))!.Apply();
    }

    /// <summary>Listening Genius kill switch. On by default — the owner asked for the feature; off stops
    /// all passive learning and the recorder derives nothing.</summary>
    public static bool ListeningGeniusEnabled
    {
        get => Preferences.GetBoolean(LearningKey, true);
        set => Preferences.Edit()!.PutBoolean(LearningKey, value)!.Apply();
    }

    /// <summary>
    /// How many songs and albums the Friday crate holds. Clamped on the way out as well
    /// as in, so a value written by a future build can never hand the worker a count
    /// the owner could not have chosen.
    /// </summary>
    public static int FridayMusicCount
    {
        get => FridayStack.Clamp(Preferences.GetInt(FridayMusicKey, FridayStack.DefaultMusic));
        set => Preferences.Edit()!.PutInt(FridayMusicKey, FridayStack.Clamp(value))!.Apply();
    }

    /// <summary>How many podcast shows the Friday crate holds. Zero is a real setting.</summary>
    public static int FridayPodcastCount
    {
        get => FridayStack.Clamp(Preferences.GetInt(FridayPodcastKey, FridayStack.DefaultPodcasts));
        set => Preferences.Edit()!.PutInt(FridayPodcastKey, FridayStack.Clamp(value))!.Apply();
    }

    /// <summary>
    /// What the workout could not find enough of — "more tracks near 165 BPM".
    ///
    /// A measurement rather than a preference, which is what lets it cross into the
    /// weekly crate without breaking the promise that a workout teaches the taste
    /// profile nothing. Friday reads it and clears it, so a tempo tried twice does not
    /// stack up into a demand.
    /// </summary>
    public static string? TempoGap
    {
        get => Preferences.GetString(TempoGapKey, null);
        set => Preferences.Edit()!.PutString(TempoGapKey, value)!.Apply();
    }

    /// <summary>
    /// The Listening group's crossfade (the Score card's board 7). Read by the playback service on every song
    /// change, so a change here takes effect at the next one; the length is clamped on the way out as well as in.
    /// </summary>
    public static CrossfadeSettings Crossfade
    {
        get => new(
            CrossfadeSettings.Clamp(Preferences.GetInt(CrossfadeSecondsKey, CrossfadeSettings.Default.Seconds)),
            Preferences.GetBoolean(AlbumsStraightThroughKey, CrossfadeSettings.Default.AlbumsStraightThrough),
            Preferences.GetBoolean(CrossfadePodcastsKey, CrossfadeSettings.Default.Podcasts));
        set => Preferences.Edit()!
            .PutInt(CrossfadeSecondsKey, CrossfadeSettings.Clamp(value.Seconds))!
            .PutBoolean(AlbumsStraightThroughKey, value.AlbumsStraightThrough)!
            .PutBoolean(CrossfadePodcastsKey, value.Podcasts)!
            .Apply();
    }

    /// <summary>
    /// The side Playing's clipping was last turned to, so the next song opens on the same one once it arrives. The cover
    /// to start.
    /// </summary>
    public static Codex.Domain.Music.PlayingSide PlayingSide
    {
        get => Codex.Domain.Music.PlayingSides.Read(Preferences.GetString(PlayingSideKey, null), Preferences.GetBoolean(PlayingShowsWordsKey, false));
        set => Preferences.Edit()!.PutString(PlayingSideKey, value.ToString())!.Apply();
    }

    /// <summary>When the Taste Profile was last refreshed, so the app throttles the Claude refine.</summary>
    public static DateTimeOffset? TasteLastRefreshUtc
    {
        get
        {
            var ticks = Preferences.GetLong(LastRefreshKey, 0);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
        set => Preferences.Edit()!.PutLong(LastRefreshKey, value?.UtcTicks ?? 0)!.Apply();
    }

    /// <summary>
    /// The owner's-local calendar date the owner's-voice greeting last actually displayed
    /// something (not merely attempted — see <see cref="Codex.Domain.Music.FirstOpenOfDay"/>),
    /// so <c>ScoreActivity.ShowGreetingAsync</c> knows whether this open is the day's first —
    /// the one the nightly rescan's findings ride in on.
    /// </summary>
    public static DateOnly? LastGreetingLocalDate
    {
        get
        {
            var stored = Preferences.GetString(LastGreetingDateKey, null);
            return stored is not null && DateOnly.TryParseExact(
                stored, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null;
        }
        set => Preferences.Edit()!
            .PutString(LastGreetingDateKey, value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))!
            .Apply();
    }
}
