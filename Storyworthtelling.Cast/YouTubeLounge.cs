using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Storyworthtelling.Cast;

/// <summary>Hands songs, by their YouTube ids, to YouTube's player on a speaker, which is a screen to it.</summary>
public interface IYouTubeQueue
{
    /// <summary>These in place of its whole queue. It keeps the first of a song that comes twice and drops the other.</summary>
    Task SetAsync(YouTubeScreen screen, IReadOnlyList<string> ids, TimeSpan at, CancellationToken cancellation);

    Task ChangeAsync(YouTubeScreen screen, IReadOnlyList<string> removed, IReadOnlyList<string> added, CancellationToken cancellation);
}

/// <summary>
/// The way YouTube's own apps tell a speaker what to play: through YouTube, not across the room. Google publishes nothing
/// about it, so this is what others have found (casttube, pyytlounge) and what YouTube was seen to pass on to a made-up
/// speaker (Jan 2027), and it can stop working on any day. Nobody is signed
/// in here, and nothing about the household is sent.
/// </summary>
public sealed partial class YouTubeLounge(HttpClient http) : IYouTubeQueue
{
    private const string Lounge = "https://www.youtube.com/api/lounge/";
    private const string TokenHeader = "X-YouTube-LoungeId-Token";

    private readonly string me = Guid.NewGuid().ToString("N")[..26];
    private (YouTubeScreen Screen, string Word)? token;

    public Task SetAsync(YouTubeScreen screen, IReadOnlyList<string> ids, TimeSpan at, CancellationToken cancellation) => TellAsync(screen,
    [
        [
            ("_sc", "setPlaylist"), ("videoId", ids[0]), ("videoIds", string.Join(',', ids)), ("currentTime", at.TotalSeconds.ToString(CultureInfo.InvariantCulture)),
            ("currentIndex", "0"), ("listId", string.Empty), ("audioOnly", "false"),
        ],
        [("_sc", "setAutoplayMode"), ("autoplayMode", "DISABLED")],
    ], cancellation);

    public Task ChangeAsync(YouTubeScreen screen, IReadOnlyList<string> removed, IReadOnlyList<string> added, CancellationToken cancellation) =>
        TellAsync(screen, [.. removed.Select(id => One("removeVideo", id)), .. added.Select(id => One("addVideo", id))], cancellation);

    private static (string, string)[] One(string act, string id) => [("_sc", act), ("videoId", id)];

    private async Task TellAsync(YouTubeScreen screen, IReadOnlyList<(string Name, string Value)[]> acts, CancellationToken cancellation)
    {
        var known = token is { } held && held.Screen == screen;
        try
        {
            await TellOnceAsync(screen, acts, cancellation);
        }
        catch (HttpRequestException no) when (known && no.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            token = null;
            await TellOnceAsync(screen, acts, cancellation);
        }
    }

    // Each of the two players hears only from its own theme, and is given a queue only by an app that says it keeps one.
    // A session goes stale within half a minute, so each time is a session of its own, joined to whatever is playing.
    private async Task TellOnceAsync(YouTubeScreen screen, IReadOnlyList<(string Name, string Value)[]> acts, CancellationToken cancellation)
    {
        var word = await TokenAsync(screen, cancellation);
        var said = await PostAsync("bc/bind?RID=0&VER=8&CVER=1", word,
        [
            ("device", "REMOTE_CONTROL"), ("id", me), ("name", "Score"), ("mdx-version", "3"), ("pairing_type", "cast"),
            ("app", "android-music-9.41.52"), ("theme", screen.Music ? "m" : "cl"), ("capabilities", "que"),
        ], cancellation);
        if (Session().Match(said) is not { Success: true } sid || Group().Match(said) is not { Success: true } group)
        {
            throw new HttpRequestException("YouTube opened no session.");
        }

        await PostAsync($"bc/bind?SID={Uri.EscapeDataString(sid.Groups[1].Value)}&gsessionid={Uri.EscapeDataString(group.Groups[1].Value)}&RID=1&VER=8&CVER=1", word,
        [
            ("count", acts.Count.ToString(CultureInfo.InvariantCulture)), ("ofs", "0"),
            .. acts.SelectMany((act, n) => act.Select(part => ($"req{n}_{part.Name}", part.Value))),
        ], cancellation);
    }

    private async Task<string> TokenAsync(YouTubeScreen screen, CancellationToken cancellation)
    {
        if (token is { } held && held.Screen == screen)
        {
            return held.Word;
        }

        var said = await PostAsync("pairing/get_lounge_token_batch", null, [("screen_ids", screen.Id)], cancellation);
        try
        {
            using var words = JsonDocument.Parse(said);
            var word = words.RootElement.GetProperty("screens")[0].GetProperty("loungeToken").GetString()!;
            token = (screen, word);
            return word;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new HttpRequestException("YouTube gave no token for the speaker.", e);
        }
    }

    private async Task<string> PostAsync(string to, string? word, IEnumerable<(string Name, string Value)> form, CancellationToken cancellation)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, Lounge + to)
        {
            Content = new FormUrlEncodedContent(form.Select(part => KeyValuePair.Create(part.Name, part.Value))),
        };
        ask.Headers.Add("Origin", "https://www.youtube.com");
        if (word is not null)
        {
            ask.Headers.Add(TokenHeader, word);
        }

        using var answer = await http.SendAsync(ask, cancellation);
        answer.EnsureSuccessStatusCode();
        return await answer.Content.ReadAsStringAsync(cancellation);
    }

    [GeneratedRegex("""\["c","(.*?)",""")]
    private static partial Regex Session();

    [GeneratedRegex("""\["S","(.*?)"\]""")]
    private static partial Regex Group();
}
