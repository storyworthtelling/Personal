using System.Text.RegularExpressions;
using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>A queued song as a streaming service's player is told of it: the service's own id, and the title it goes by.</summary>
public sealed record StreamSong(string Id, string Title);

/// <summary>What another app's media session says right now.</summary>
public sealed record AppReading(string? Title, bool Playing, double PositionSeconds, double? LengthSeconds, bool Loading = false);

/// <summary>How to get the wanted song playing in YouTube Music's app.</summary>
public enum AppStep
{
    /// <summary>Its next button: the song follows the one playing in the run the app was handed.</summary>
    SkipNext,

    /// <summary>The song's link, which brings the app to the front.</summary>
    Open,

    /// <summary>Its play button: it waits at the very end of the song before, and goes on into this one.</summary>
    Resume,

    /// <summary>The start of the song it already holds.</summary>
    Restart,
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

    /// <summary>The app went on past a song of the queue that isn't its own: it has to stop, and the one skipped plays.</summary>
    Overran,

    /// <summary>The person is playing something of their own in the app. It is left alone.</summary>
    TakenOver,

    /// <summary>The next button, or the first link, didn't bring the song, so its link is sent.</summary>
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

    /// <summary>How long a link has to bring its song before it is sent once more. Not evidenced on a device.</summary>
    public static readonly TimeSpan LinkPatience = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a reading has to hold before it is believed when it could be half the old song's and half the new's: the
    /// app says its title and its place apart, in either order. Not evidenced on a device.
    /// </summary>
    public static readonly TimeSpan Settling = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long before its end a song is stopped when the app mustn't go on by itself: short enough to lose only silence,
    /// long enough that the app hasn't begun another. Not evidenced on a device.
    /// </summary>
    public static readonly TimeSpan StopsBefore = TimeSpan.FromSeconds(0.3);

    // A song this near its end is over when the title changes. Readings are a second apart.
    private const double NearEndSeconds = 5;

    private readonly Dictionary<int, string> namedByTheApp = [];
    private IReadOnlyList<StreamSong> songs = [];

    // The places of the queue the app was handed, in order. Songs that aren't its own are left out between them.
    private IReadOnlyList<int> handed = [];

    // The song the app stands on, and whether it was stopped at that song's very end.
    private int? standsOn;
    private bool atItsEnd;
    private DateTimeOffset? skipDue;
    private DateTimeOffset? overSince;
    private DateTimeOffset? againSince;
    private (DateTimeOffset At, string? Showing)? opened;
    private bool linkSentAgain;
    private (string Title, DateTimeOffset Since)? stranger;
    private bool underWay;
    private (AppReading Reading, DateTimeOffset At)? last;

    /// <summary>The place in the queue of the song Score wants.</summary>
    public int Wanted { get; private set; }

    public bool Started { get; private set; }

    public StreamSong? Song => At(Wanted);

    /// <summary>A new queue. What the app was handed before belongs to the old one.</summary>
    public void Queue(IReadOnlyList<StreamSong> queued)
    {
        songs = queued;
        handed = [];
        standsOn = null;
        atItsEnd = false;
        namedByTheApp.Clear();
    }

    /// <summary>
    /// Songs were added to the queue or taken out while it plays. The app's own list can't be changed, so what it was
    /// handed still stands up to the first song of it that is gone.
    /// </summary>
    public void Edit(IReadOnlyList<StreamSong> queued, PlaceShift edit)
    {
        songs = queued;
        handed = [.. handed.Select(edit.Moved).TakeWhile(place => place is not null).Select(place => place!.Value)];
        standsOn = standsOn is { } on ? edit.Moved(on) : null;
        Wanted = edit.Moved(Wanted) ?? Wanted;
        var named = namedByTheApp.ToList();
        namedByTheApp.Clear();
        foreach (var (place, name) in named)
        {
            if (edit.Moved(place) is { } moved)
            {
                namedByTheApp[moved] = name;
            }
        }
    }

    public void Want(int index)
    {
        Wanted = index;
        skipDue = null;
        opened = null;
        linkSentAgain = false;
        stranger = null;
        Rest();
    }

    /// <summary>Score moved the place in the song, so a jump back to the start is no repeat.</summary>
    public void Sought()
    {
        last = null;
        againSince = null;
        overSince = null;
    }

    /// <summary>How the app would be brought to the song at this place.</summary>
    public AppStep StepTo(int place) => standsOn is not { } on ? AppStep.Open
        : on == place ? AppStep.Restart
        : NextHanded(on) != place ? AppStep.Open
        : atItsEnd ? AppStep.Resume
        : AppStep.SkipNext;

    /// <summary>How to bring the wanted song.</summary>
    public AppStep Next(DateTimeOffset now)
    {
        var step = StepTo(Wanted);
        if (step != AppStep.Open)
        {
            skipDue = now + SkipPatience;
        }

        return step;
    }

    /// <summary>
    /// The songs a link can hand over at once, from the wanted one on, with any that aren't the app's own left out. A link
    /// sent again carries its song alone.
    /// </summary>
    public IReadOnlyList<StreamSong> ToHand() => [.. PlacesToHand().Select(place => songs[place])];

    private IEnumerable<int> PlacesToHand() =>
        !IsTheApps(Wanted) ? []
        : Enumerable.Range(Wanted, songs.Count - Wanted).Where(IsTheApps).Take(linkSentAgain ? 1 : YouTubeMusicLinks.MostInAList);

    /// <summary>The app was opened on the wanted song with this many songs, itself included.</summary>
    /// <param name="showing">The title the app showed just before.</param>
    public void Opened(int count, DateTimeOffset now, string? showing)
    {
        handed = [.. PlacesToHand().Take(count)];
        standsOn = null;
        skipDue = null;
        stranger = null;
        opened = (now, showing);
        Rest();
    }

    /// <summary>
    /// How long until the app has to be stopped, or null when it may go on: the queue's next song isn't the one the app
    /// would go to, or there is none and it would pick something itself.
    /// </summary>
    public TimeSpan? UntilItStops(AppReading reading) =>
        Started && underWay && reading.Playing && reading.LengthSeconds is { } length
        && (NextHanded(Wanted) is not { } next || next != Wanted + 1)
            ? TimeSpan.FromSeconds(length - reading.PositionSeconds) - StopsBefore
            : null;

    /// <summary>The app was stopped at the very end of its song. Playing it again goes on into the next it was handed.</summary>
    public void Stopped()
    {
        standsOn = Wanted;
        atItsEnd = true;
        Rest();
    }

    /// <summary>The app was brought to its song ahead of time and waits at the start of it.</summary>
    public void Waits()
    {
        standsOn = Wanted;
        atItsEnd = false;
        Rest();
    }

    /// <param name="playing">Whether Score wants sound.</param>
    public AppWord Observe(AppReading? reading, bool playing, DateTimeOffset now)
    {
        var word = Read(reading, playing, now);
        if (reading?.Title is not null && word is not (AppWord.Finished or AppWord.Strayed or AppWord.TakenOver))
        {
            last = (reading, now);
            underWay |= Started && !NearEnd(reading);
        }

        return word;
    }

    private AppWord Read(AppReading? reading, bool playing, DateTimeOffset now)
    {
        if (reading?.Title is not { Length: > 0 } title)
        {
            return Started && playing && WasEnding(now) ? Over(now) : NotYet(now);
        }

        var shown = Which(title);
        if (!Started)
        {
            return shown == Wanted ? Arrived(reading, playing, now) : Waiting(reading, title, shown, now);
        }

        if (shown == Wanted)
        {
            return playing ? Along(reading, now) : AppWord.Nothing;
        }

        if (shown is { } other)
        {
            return GoneOnTo(other);
        }

        var ending = WasEnding(now);
        if (playing && ending && NextHanded(Wanted) is { } next)
        {
            // The app went on to the next song and calls it something else.
            namedByTheApp[next] = title;
            return GoneOnTo(next);
        }

        handed = [];
        return Finish(playing && ending ? AppWord.Strayed : AppWord.TakenOver);
    }

    private AppWord Arrived(AppReading reading, bool playing, DateTimeOffset now)
    {
        // Further in than the link could have brought it: the same song from before, until the link lands or the app just goes on.
        if (opened is { } link && now - link.At < Settling && !CouldBeFrom(link.At, reading, now))
        {
            return AppWord.Nothing;
        }

        if (reading.Loading)
        {
            return NotYet(now);
        }

        if (!reading.Playing)
        {
            return playing ? AppWord.Nudge : AppWord.Nothing;
        }

        return Start();
    }

    // Something else shows. One that began after the link and holds is the wanted song under the app's own name for it.
    private AppWord Waiting(AppReading reading, string title, int? shown, DateTimeOffset now)
    {
        if (shown is null && opened is { } link && title != link.Showing && reading.Playing && CouldBeFrom(link.At, reading, now))
        {
            if (stranger is not { } seen || seen.Title != title)
            {
                stranger = (title, now);
            }
            else if (now - seen.Since >= Settling)
            {
                namedByTheApp[Wanted] = title;
                return Start();
            }

            return AppWord.Nothing;
        }

        stranger = null;
        return NotYet(now);
    }

    private static bool CouldBeFrom(DateTimeOffset from, AppReading reading, DateTimeOffset now) =>
        reading.PositionSeconds <= (now - from).TotalSeconds + 1;

    private AppWord Along(AppReading reading, DateTimeOffset now)
    {
        // Back at the start of the same song: the app has its repeat on, unless the next title is only a moment behind.
        if (againSince is null && WasEnding(now) && reading.PositionSeconds < NearEndSeconds
            && reading.LengthSeconds > NearEndSeconds * 2)
        {
            againSince = now;
        }

        if (againSince is { } since)
        {
            return now - since >= Settling ? Finish(AppWord.Strayed) : AppWord.Nothing;
        }

        if (underWay && !reading.Playing && NearEnd(reading))
        {
            return Over(now);
        }

        overSince = null;
        return AppWord.Nothing;
    }

    private AppWord Start()
    {
        Rest();
        Started = true;
        standsOn = Wanted;
        atItsEnd = false;
        skipDue = null;
        opened = null;
        return AppWord.Started;
    }

    private AppWord GoneOnTo(int place)
    {
        var overran = place > Wanted && Enumerable.Range(Wanted + 1, place - Wanted - 1).Any(between => !IsTheApps(between));
        standsOn = place;
        atItsEnd = false;
        Rest();
        if (overran)
        {
            return AppWord.Overran;
        }

        Wanted = place;
        Started = true;
        return AppWord.Moved;
    }

    private AppWord NotYet(DateTimeOffset now)
    {
        if (Started)
        {
            return AppWord.Nothing;
        }

        if (skipDue is { } due && now >= due)
        {
            skipDue = null;
            handed = [];
            return AppWord.Reopen;
        }

        if (opened is { } link && !linkSentAgain && now - link.At >= LinkPatience)
        {
            opened = null;
            linkSentAgain = true;
            return AppWord.Reopen;
        }

        return AppWord.Nothing;
    }

    // Quiet at the end of a song with more of the run to come is usually the app on its way there.
    private AppWord Over(DateTimeOffset now)
    {
        overSince ??= now;
        return NextHanded(Wanted) is not null && now - overSince < ToTheNext ? AppWord.Between : Finish(AppWord.Finished);
    }

    private AppWord Finish(AppWord word)
    {
        if (word is AppWord.Strayed or AppWord.TakenOver)
        {
            standsOn = null;
        }

        Rest();
        return word;
    }

    private void Rest()
    {
        Started = false;
        underWay = false;
        overSince = null;
        againSince = null;
        last = null;
    }

    // Which song of the run a title is: the wanted one, a neighbour, or one further on when the app steps over a song it
    // can't play. A title that agrees exactly wins, since "Harbour" is also inside "Harbour Light".
    private int? Which(string title)
    {
        int[] near = [Wanted, .. handed.Where(place => place > Wanted).Take(1), .. handed.Where(place => place < Wanted).TakeLast(1)];
        return Find(near, index => namedByTheApp.GetValueOrDefault(index) == title)
            ?? Find(near, index => FilterMatch.Equals(title, At(index)!.Title))
            ?? Find(near, index => Alike(title, At(index)!.Title))
            ?? (Started ? Find(handed.Where(place => place > Wanted).Skip(1), index => FilterMatch.Equals(title, At(index)!.Title)) : null);
    }

    private int? NextHanded(int place) =>
        handed.Contains(place) ? handed.Where(other => other > place).Select(other => (int?)other).FirstOrDefault() : null;

    private bool IsTheApps(int place) => At(place) is { } song && YouTubeMusicLinks.IsId(song.Id);

    private int? Find(IEnumerable<int> places, Func<int, bool> same) =>
        places.Where(index => At(index) is not null && same(index)).Select(index => (int?)index).FirstOrDefault();

    // The app shows a video's whole title, "Mara Lind - Harbour Light (Official Video)", where Score keeps the song's.
    private static bool Alike(string shown, string wanted) =>
        FilterMatch.Equals(TrackIdentity.Simplify(shown), TrackIdentity.Simplify(wanted))
        || (wanted.Trim().Length > 0 && FilterMatch.Matches(shown, wanted));

    private static bool NearEnd(AppReading reading, double since = 0) =>
        reading.LengthSeconds is { } length && reading.PositionSeconds + since >= length - NearEndSeconds;

    // Whether the song should be at its end by now, from the last look at it. Before it has been seen under way, its place may
    // still be the last song's.
    private bool WasEnding(DateTimeOffset now) =>
        underWay && last is { } seen && NearEnd(seen.Reading, seen.Reading.Playing ? (now - seen.At).TotalSeconds : 0);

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
