using System.Security.Cryptography;
using System.Text;
using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// The ids Wave's contracts carry (P14 C1): Score's keys as digests, so the watch never holds a Drive file id, a streaming
/// service's id or a feed's address, a streamed track and an owned one are named alike (A73), and the watch's own names for
/// its controls, batches and sittings.
/// </summary>
public class WaveIdsTests
{
    private static string Expected(char letter, string value) =>
        letter + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{letter}\n{value}")))[..16].ToLowerInvariant();

    [Fact]
    public void AnIdIsALetterAndSixteenHexDigits()
    {
        Assert.Matches("^t[0-9a-f]{16}$", WaveIds.Track("1AbCdEfGhIjKlMnOp-file"));
        Assert.Matches("^l[0-9a-f]{16}$", WaveIds.Playlist("playlist-road-trip"));
        Assert.Matches("^s[0-9a-f]{16}$", WaveIds.Show("https://feeds.example.com/long-field.xml"));
        Assert.Matches("^p[0-9a-f]{16}$", WaveIds.Episode("https://feeds.example.com/long-field.xml#42"));
        Assert.Matches("^e[0-9a-f]{16}$", WaveIds.Edition("edition-1"));
        Assert.Equal(16, WaveIds.DigestLength);
    }

    [Fact]
    public void TheDigestIsTheFrozenOne()
    {
        // The watch keeps what it was shown by these ids, so how they are made is a wire shape. Worked out apart, in Python.
        Assert.Equal("tb9735d595ab597f2", WaveIds.Track("1AbCdEfGhIjKlMnOp-file"));
        Assert.Equal("le90ea573fc47b11e", WaveIds.Playlist("playlist-road-trip"));
        Assert.Equal("sa89b7af176ec4eef", WaveIds.Show("https://feeds.example.com/long-field.xml"));
        Assert.Equal("p952c88c7dffe5744", WaveIds.Episode("https://feeds.example.com/long-field.xml#42"));
        Assert.Equal("e62af48ed546e9327", WaveIds.Edition("edition-1"));
        Assert.Equal(Expected('t', "x"), WaveIds.Track("x"));
    }

    [Fact]
    public void TheSameThingKeepsItsId()
    {
        Assert.Equal(WaveIds.Track("1AbC"), WaveIds.Track("1AbC"));
        Assert.NotEqual(WaveIds.Track("1AbC"), WaveIds.Track("1AbD"));
    }

    [Fact]
    public void KindsNeverShareADigest()
    {
        Assert.NotEqual(WaveIds.Track("k")[1..], WaveIds.Episode("k")[1..]);
        Assert.NotEqual(WaveIds.Show("k")[1..], WaveIds.Playlist("k")[1..]);
    }

    [Fact]
    public void NoKeyIsInAnId()
    {
        Assert.DoesNotContain("example", WaveIds.Show("https://feeds.example.com/long-field.xml"), StringComparison.Ordinal);
        Assert.DoesNotContain("123456", WaveIds.Track("tidal:track:123456"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("t0123456789abcdef", "track")]
    [InlineData("l0123456789abcdef", "playlist")]
    [InlineData("s0123456789abcdef", "show")]
    [InlineData("p0123456789abcdef", "episode")]
    [InlineData("e0123456789abcdef", "edition")]
    [InlineData("T0123456789ABCDEF", "")]
    [InlineData("t0123456789abcde", "")]
    [InlineData("t0123456789abcdef0", "")]
    [InlineData("t0123456789abcdeg", "")]
    [InlineData("c0123456789abcdef", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void TheShapesAreChecked(string? id, string kind)
    {
        Assert.Equal(kind == "track", WaveIds.IsTrack(id));
        Assert.Equal(kind == "playlist", WaveIds.IsPlaylist(id));
        Assert.Equal(kind == "show", WaveIds.IsShow(id));
        Assert.Equal(kind == "episode", WaveIds.IsEpisode(id));
        Assert.Equal(kind == "edition", WaveIds.IsEdition(id));
    }

    [Fact]
    public void AnItemIsItsMediumsKind()
    {
        Assert.True(WaveIds.IsItem(WaveMedium.Music, "t0123456789abcdef"));
        Assert.False(WaveIds.IsItem(WaveMedium.Music, "p0123456789abcdef"));
        Assert.True(WaveIds.IsItem(WaveMedium.Podcast, "p0123456789abcdef"));
        Assert.False(WaveIds.IsItem(WaveMedium.Podcast, "t0123456789abcdef"));
    }

    [Theory]
    [InlineData("ctl-1", true)]
    [InlineData("heard-2026-11-28", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("Ctl-1", false)]
    [InlineData("ctl 1", false)]
    [InlineData("ctl_1", false)]
    public void AnActIsTheWatchsOwnName(string? id, bool act)
    {
        Assert.Equal(act, WaveIds.IsAct(id));
    }

    [Fact]
    public void AnActIsAtMostSixtyFour()
    {
        Assert.Equal(64, WaveIds.MaxActLength);
        Assert.True(WaveIds.IsAct(new string('a', 64)));
        Assert.False(WaveIds.IsAct(new string('a', 65)));
    }
}
