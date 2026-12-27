using System.Text.RegularExpressions;
using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>A queued song as a streaming service's player is told of it: the service's own id, and the title it goes by.</summary>
public sealed record StreamSong(string Id, string Title);

/// <summary>What another app's media session says right now.</summary>
public sealed record AppReading(string? Title, bool Playing, double PositionSeconds, double? LengthSeconds);

/// <summary>How to get the wanted song playing in YouTube Music's app.</summary>
public enum AppStep
{
    /// <summary>Its next button: the song follows the one playing in the run the app was handed.</summary>
    SkipNext,

    /// <summary>The song's link, which brings the app to the front.</summary>
    Open,
}

/// <summary>What one look at the app's session came to.</summary>
public enum AppWord
{
    Nothing,

    /// <summary>The wanted song is loaded and paused, and has to be told to play.</summary>
    Nudge,

    /// <summary>The wanted song has begun.</summary>
    Started,

    /// <summary>The app went on to another song of the run by itself: <see cref="YouTubeMusicRun.Wanted"/> is now that one.</summary>
    Moved,

    /// <summary>The song is over and the app is about to go on to the next by itself.</summary>
    Between,

    /// <summary>The song is over and the app is quiet.</summary>
    Finished,

    /// <summary>The song is over and the app has gone on to something nobody asked for, to be stopped.</summary>
    Strayed,

    /// <summary>The person is playing something of their own in the app. It is left alone.</summary>
    TakenOver,

    /// <summary>The next button didn't bring the song, so its link has to.</summary>
    Reopen,
}

/// <summary>
/// Follows YouTube Music's own app while it plays Score's songs (the owner's choice, Dec 2026: Google offers no player for
/// other apps). Android says only what is playing there now, so a song that begins, ends or gives way to another is read
/// from the title and position moving. Pure: the caller hands in each reading and the time.
/// </summary>
public sealed class YouTubeMusicRun
{
    /// <summary>How long the app's next button has to bring the song. Not evidenced on a device.</summary>
    public static readonly TimeSpan SkipPatience = TimeSpan.FromSeconds(5);

    /// <summary>How long the app has to go on by itself from one song of the run to the next. Not evidenced on a device.</summary>
    public static readonly TimeSpan ToTheNext = TimeSpan.FromSeconds(4);

    // A song this near its end is over when the title changes. Readings are a second apart.
    private const double NearEndSeconds = 5;

    private IReadOnlyList<StreamSong> songs = [];
    private (int From, int To)? handed;
    private int? heard;
    private DateTimeOffset? skipDue;
    private DateTimeOffset? overSince;
    private AppReading? last;

    /// <summary>The place in the queue of the song Score wants.</summary>
    public int Wanted { get; private set; }

    public bool Started { get; private set; }

    public StreamSong? Song => At(Wanted);

    /// <summary>A new queue. What the app was handed before belongs to the old one.</summary>
    public void Queue(IReadOnlyList<StreamSong> queued)
    {
        songs = queued;
        handed = null;
        heard = null;
    }

    public void Want(int index)
    {
        Wanted = index;
        Started = false;
        skipDue = null;
        last = null;
    }

    /// <summary>How to bring the wanted song.</summary>
    public AppStep Next(DateTimeOffset now)
    {
        if (handed is { } run && heard is { } playing && Wanted == playing + 1 && Wanted <= run.To)
        {
            skipDue = now + SkipPatience;
            return AppStep.SkipNext;
        }

        return AppStep.Open;
    }

    /// <summary>The songs a link can hand over at once, from the wanted one on.</summary>
    public IReadOnlyList<StreamSong> ToHand() =>
        [.. songs.Skip(Wanted).TakeWhile(song => YouTubeMusicLinks.IsId(song.Id)).Take(YouTubeMusicLinks.MostInAList)];

    /// <summary>The app was opened on the wanted song with this many songs, itself included.</summary>
    public void Opened(int count)
    {
        handed = (Wanted, Wanted + count - 1);
        heard = null;
        skipDue = null;
    }

    /// <param name="playing">Whether Score wants sound.</param>
    public AppWord Observe(AppReading? reading, bool playing, DateTimeOffset now)
    {
        var word = Read(reading, playing, now);
        if (reading?.Title is not null)
        {
            last = reading;
        }

        return word;
    }

    private AppWord Read(AppReading? reading, bool playing, DateTimeOffset now)
    {
        if (reading?.Title is not { Length: > 0 } title)
        {
            return Started && playing && last is { } gone && NearEnd(gone) ? Over(now) : LateSkip(now);
        }

        var shown = Which(title);
        if (!Started)
        {
            if (shown != Wanted)
            {
                return LateSkip(now);
            }

            if (!reading.Playing)
            {
                return playing ? AppWord.Nudge : AppWord.Nothing;
            }

            Started = true;
            heard = Wanted;
            skipDue = null;
            return AppWord.Started;
        }

        if (shown == Wanted)
        {
            // Back at the start of the same song: the app has its repeat on.
            var again = last is { } before && NearEnd(before) && reading.PositionSeconds < NearEndSeconds
                && before.LengthSeconds > NearEndSeconds * 2;
            return !playing ? AppWord.Nothing
                : again ? Finish(AppWord.Strayed)
                : !reading.Playing && NearEnd(reading) ? Over(now)
                : Going();
        }

        if (shown is { } other)
        {
            Wanted = other;
            heard = other;
            overSince = null;
            return AppWord.Moved;
        }

        handed = null;
        return Finish(playing && last is { } ending && NearEnd(ending) ? AppWord.Strayed : AppWord.TakenOver);
    }

    private AppWord LateSkip(DateTimeOffset now)
    {
        if (Started || skipDue is not { } due || now < due)
        {
            return AppWord.Nothing;
        }

        skipDue = null;
        handed = null;
        return AppWord.Reopen;
    }

    private AppWord Going()
    {
        overSince = null;
        return AppWord.Nothing;
    }

    // Quiet at the end of a song with more of the run to come is usually the app on its way there.
    private AppWord Over(DateTimeOffset now)
    {
        overSince ??= now;
        return handed is { } run && Wanted < run.To && now - overSince < ToTheNext ? AppWord.Between : Finish(AppWord.Finished);
    }

    private AppWord Finish(AppWord word)
    {
        overSince = null;
        Started = false;
        last = null;
        return word;
    }

    // Which song of the run a title is: the wanted one, or a neighbour the app was handed. A title that agrees exactly wins,
    // since "Harbour" is also inside "Harbour Light".
    private int? Which(string title)
    {
        int[] near = handed is { } run
            ? [Wanted, .. new[] { Wanted + 1, Wanted - 1 }.Where(index => index >= run.From && index <= run.To)]
            : [Wanted];
        var known = near.Where(index => At(index) is not null).ToList();
        foreach (var same in new Func<string, string, bool>[] { FilterMatch.Equals, Alike })
        {
            if (known.FindIndex(index => same(title, At(index)!.Title)) is var found and >= 0)
            {
                return known[found];
            }
        }

        return null;
    }

    // The app shows a video's whole title, "Mara Lind - Harbour Light (Official Video)", where Score keeps the song's.
    private static bool Alike(string shown, string wanted) =>
        FilterMatch.Equals(TrackIdentity.Simplify(shown), TrackIdentity.Simplify(wanted))
        || (wanted.Trim().Length > 0 && FilterMatch.Matches(shown, wanted));

    private static bool NearEnd(AppReading reading) =>
        reading.LengthSeconds is { } length && reading.PositionSeconds >= length - NearEndSeconds;

    private StreamSong? At(int index) => index >= 0 && index < songs.Count ? songs[index] : null;
}

/// <summary>The addresses YouTube Music's app opens.</summary>
public static partial class YouTubeMusicLinks
{
    /// <summary>As many as YouTube takes in one unsaved list.</summary>
    public const int MostInAList = 50;

    public static bool IsId(string id) => VideoId().IsMatch(id);

    /// <summary>A song, with the list it leads when there is one, so the app goes on through it by itself.</summary>
    public static string Watch(string id, string? list) =>
        $"https://music.youtube.com/watch?v={id}" + (list is null ? string.Empty : $"&list={list}");

    /// <summary>The page that makes an unsaved list of these songs and answers with its address.</summary>
    public static string MakeAList(IEnumerable<string> ids) =>
        "https://www.youtube.com/watch_videos?video_ids=" + string.Join(',', ids.Take(MostInAList));

    /// <summary>The list's id in the address that page answered with.</summary>
    public static string? ListIn(string? address) =>
        address is not null && ListId().Match(address) is { Success: true } match ? match.Groups[1].Value : null;

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoId();

    [GeneratedRegex("[?&]list=([A-Za-z0-9_-]+)")]
    private static partial Regex ListId();
}

/// <summary>What YouTube says of one video.</summary>
public sealed record YouTubeVideo(string Id, string Title, string Channel, string Description, TimeSpan Length);

/// <summary>
/// Reads a song out of a YouTube video. A label's own recording comes on a channel named "Mara Lind - Topic", with its
/// song, artists and album set out in the description; any other video has only its title.
/// </summary>
public static partial class YouTubeSongs
{
    private const string TopicEnding = " - Topic"; // not copy: YouTube's own channel name
    private const string LabelOpening = "Provided to YouTube by"; // not copy: YouTube's own description

    /// <summary>Whether this is the recording itself rather than a video of it.</summary>
    public static bool IsRecording(YouTubeVideo video) =>
        video.Channel.EndsWith(TopicEnding, StringComparison.Ordinal)
        || video.Description.StartsWith(LabelOpening, StringComparison.Ordinal);

    public static Track Read(YouTubeVideo video, string idPrefix)
    {
        var (title, artist, album) = IsRecording(video) ? Recording(video) : Video(video);
        return new Track(idPrefix + video.Id, title, artist, album, artist, 0, 1, string.Empty, video.Length,
            Availability: TrackAvailability.Streaming);
    }

    // "Provided to YouTube by A Label", a blank line, "Harbour Light · Mara Lind · Sol", a blank line, "Low Tide".
    private static (string Title, string Artist, string Album) Recording(YouTubeVideo video)
    {
        var channel = video.Channel.EndsWith(TopicEnding, StringComparison.Ordinal) ? video.Channel[..^TopicEnding.Length] : video.Channel;
        var lines = video.Description.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();
        if (lines.Count < 3 || !lines[0].StartsWith(LabelOpening, StringComparison.Ordinal))
        {
            return (video.Title, channel, string.Empty);
        }

        var credits = lines[1].Split(" · ");
        return (video.Title, credits.Length > 1 ? string.Join(", ", credits[1..]) : channel, lines[2]);
    }

    private static (string Title, string Artist, string Album) Video(YouTubeVideo video)
    {
        var title = VideoNoise().Replace(video.Title, string.Empty).Trim();
        var dash = title.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0
            ? (title[(dash + 3)..].Trim(), title[..dash].Trim(), string.Empty)
            : (title, video.Channel, string.Empty);
    }

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(official|video|audio|lyrics?|visuali[sz]er|HD|4K)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex VideoNoise();
}

/// <summary>What stands between Score and playing through YouTube Music's app.</summary>
public sealed record YouTubeMusicSetup(bool Installed, bool Blocked, bool SeesPlayback, bool ComesBack, bool HasKey)
{
    public bool IsReady => Installed && !Blocked && SeesPlayback && ComesBack && HasKey;
}

/// <summary>YouTube Music's log lines: counts and outcomes, never a song.</summary>
public static class YouTubeMusicLines
{
    public static string Opened(int songs) =>
        songs > 1 ? $"YOUTUBE MUSIC opened with {songs} songs" : "YOUTUBE MUSIC opened with one song";

    public static string NoList(string why) => $"YOUTUBE MUSIC no list, so it opens for each song ({why})";

    public static string Heard(AppWord word) => $"YOUTUBE MUSIC {word}";
}
