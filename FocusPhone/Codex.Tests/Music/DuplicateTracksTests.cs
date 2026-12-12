using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class DuplicateTracksTests
{
    private static Track T(string id, string title, string artist, string album, int bitrate = 0,
        TimeSpan? duration = null) =>
        new(id, title, artist, album, artist, 1, 1, "Rock", duration ?? TimeSpan.FromMinutes(3), Bitrate: bitrate);

    [Fact]
    public void FindLosingIds_KeepsTheHigherBitrateCopyAndDropsTheOther()
    {
        var tracks = new[]
        {
            T("mp3", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 128),
            T("flac", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 1000),
        };

        var losers = DuplicateTracks.FindLosingIds(tracks);

        Assert.Equal(["mp3"], losers);
    }

    // Same artist, same title, but a different album — a studio cut and a live-album
    // recording of the same song are not the same file, and must not be conflated.
    [Fact]
    public void FindLosingIds_DoesNotTreatTheSameSongOnADifferentAlbumAsADuplicate()
    {
        var tracks = new[]
        {
            T("studio", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 128),
            T("live", "Dare You To Move", "Switchfoot", "Live from Los Angeles", bitrate: 320),
        };

        Assert.Empty(DuplicateTracks.FindLosingIds(tracks));
    }

    [Fact]
    public void FindLosingIds_MatchesCaseAndWhitespaceInsensitively()
    {
        var tracks = new[]
        {
            T("a", "dare you to move", "switchfoot", "the beautiful letdown", bitrate: 128),
            T("b", " Dare You To Move ", " Switchfoot ", " The Beautiful Letdown ", bitrate: 320),
        };

        Assert.Equal(["a"], DuplicateTracks.FindLosingIds(tracks));
    }

    // An acoustic version shares a title fragment but is a genuinely different
    // recording — dedup must not apply the same loose edition-stripping TrackIdentity
    // uses for cross-service reconciliation, or a real alternate take would vanish.
    [Fact]
    public void FindLosingIds_DoesNotTreatAnEditionVariantAsADuplicate()
    {
        var tracks = new[]
        {
            T("a", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 320),
            T("b", "Dare You To Move (Acoustic)", "Switchfoot", "The Beautiful Letdown", bitrate: 320),
        };

        Assert.Empty(DuplicateTracks.FindLosingIds(tracks));
    }

    [Fact]
    public void FindLosingIds_DropsEveryLoserWhenThreeCopiesExist()
    {
        var tracks = new[]
        {
            T("worst", "Yellow", "Coldplay", "Parachutes", bitrate: 96),
            T("best", "Yellow", "Coldplay", "Parachutes", bitrate: 320),
            T("middle", "Yellow", "Coldplay", "Parachutes", bitrate: 192),
        };

        var losers = DuplicateTracks.FindLosingIds(tracks);

        Assert.Equal(2, losers.Count);
        Assert.Contains("worst", losers);
        Assert.Contains("middle", losers);
        Assert.DoesNotContain("best", losers);
    }

    // Neither file reports a usable bitrate (an unusual tag, or a format TagLib can't
    // measure) — fall back to duration, since a truncated rip is the more likely of
    // two identically-unmeasured copies to be the lesser one.
    [Fact]
    public void FindLosingIds_FallsBackToDurationWhenBitrateIsTiedOrUnknown()
    {
        var tracks = new[]
        {
            T("short", "Yellow", "Coldplay", "Parachutes", bitrate: 0, duration: TimeSpan.FromSeconds(90)),
            T("full", "Yellow", "Coldplay", "Parachutes", bitrate: 0, duration: TimeSpan.FromMinutes(4)),
        };

        Assert.Equal(["short"], DuplicateTracks.FindLosingIds(tracks));
    }

    // Every signal ties exactly — a byte-identical file scanned under two Drive ids,
    // say. The result must still be deterministic run to run, not coin-flipped, or
    // the "surviving" copy would appear to change on every rescan.
    [Fact]
    public void FindLosingIds_IsDeterministicWhenEverySignalTies()
    {
        var tracks = new[]
        {
            T("b-id", "Yellow", "Coldplay", "Parachutes", bitrate: 320),
            T("a-id", "Yellow", "Coldplay", "Parachutes", bitrate: 320),
        };

        Assert.Equal(["b-id"], DuplicateTracks.FindLosingIds(tracks));
        // Same input, same answer — order of the input list must not matter either.
        Assert.Equal(["b-id"], DuplicateTracks.FindLosingIds([.. tracks.Reverse()]));
    }

    [Fact]
    public void FindLosingIds_ReturnsNothingWhenNoSongIsDuplicated()
    {
        var tracks = new[]
        {
            T("a", "Yellow", "Coldplay", "Parachutes"),
            T("b", "Dare You To Move", "Switchfoot", "The Beautiful Letdown"),
        };

        Assert.Empty(DuplicateTracks.FindLosingIds(tracks));
    }

    [Fact]
    public void FindLosingIds_ReturnsNothingForAnEmptyLibrary()
    {
        Assert.Empty(DuplicateTracks.FindLosingIds([]));
    }

    // The scan sets a losing copy aside against the copy it lost to, so when that copy leaves
    // Drive the one set aside can come back.
    [Fact]
    public void FindLosers_NamesTheCopyEachLoserLostTo()
    {
        var tracks = new[]
        {
            T("mp3", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 128),
            T("flac", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 1000),
            T("ogg", "Dare You To Move", "Switchfoot", "The Beautiful Letdown", bitrate: 256),
        };

        var losers = DuplicateTracks.FindLosers(tracks);

        Assert.Equal([("ogg", "flac"), ("mp3", "flac")], losers);
    }
    // A repeated download lands as "Yellow (1)": the same file under a copy marker.
    [Fact]
    public void FindLosers_TreatsADownloadCopyMarkerAsTheSameSongAndKeepsTheCleanTitle()
    {
        var tracks = new[]
        {
            T("copy", "Yellow (1)", "Coldplay", "Parachutes", bitrate: 320),
            T("plain", "Yellow", "Coldplay", "Parachutes", bitrate: 320),
            T("copy2", "Yellow (2)", "Coldplay", "Parachutes", bitrate: 320),
        };

        var losers = DuplicateTracks.FindLosers(tracks);

        Assert.Equal(2, losers.Count);
        Assert.All(losers, loser => Assert.Equal("plain", loser.WinnerId));
    }

    [Fact]
    public void FindLosingIds_IgnoresApostropheStyleAccentsAndRepeatedSpaces()
    {
        var tracks = new[]
        {
            T("a", "Don’t  Stop Me Now", "Queen", "Jazz", bitrate: 128),
            T("b", "Don't Stop Me Now", "Queen", "Jazz", bitrate: 320),
            T("c", "Cliché", "Beyoncé", "Lemonade", bitrate: 128),
            T("d", "Cliche", "Beyonce", "Lemonade", bitrate: 320),
        };

        Assert.Equal(["a", "c"], DuplicateTracks.FindLosingIds(tracks).Order());
    }

    // The same recording on the album and on its deluxe edition: the edition's aside is
    // dropped from the album, and the lengths agreeing is what says it is one recording.
    [Fact]
    public void FindLosingIds_MatchesAnEditionOfTheSameAlbumWhenTheLengthsAgree()
    {
        var tracks = new[]
        {
            T("plain", "Yellow", "Coldplay", "Parachutes", bitrate: 128, duration: TimeSpan.FromSeconds(266)),
            T("deluxe", "Yellow", "Coldplay", "Parachutes (Deluxe Edition)", bitrate: 320, duration: TimeSpan.FromSeconds(267)),
        };

        Assert.Equal(["plain"], DuplicateTracks.FindLosingIds(tracks));
    }

    [Fact]
    public void FindLosingIds_KeepsALiveTakeOnASimilarlyNamedAlbumWhenTheLengthsDiffer()
    {
        var tracks = new[]
        {
            T("studio", "Yellow", "Coldplay", "Parachutes", bitrate: 320, duration: TimeSpan.FromSeconds(266)),
            T("live", "Yellow", "Coldplay", "Parachutes (Live)", bitrate: 320, duration: TimeSpan.FromSeconds(301)),
        };

        Assert.Empty(DuplicateTracks.FindLosingIds(tracks));
    }

    // A copy that lost its album tag is the same song when the lengths agree, and only then.
    [Fact]
    public void FindLosingIds_MatchesACopyWithNoAlbumOnlyWhenTheLengthsAgree()
    {
        var same = new[]
        {
            T("untagged", "Yellow", "Coldplay", "", bitrate: 320, duration: TimeSpan.FromSeconds(266)),
            T("tagged", "Yellow", "Coldplay", "Parachutes", bitrate: 320, duration: TimeSpan.FromSeconds(267)),
        };
        var different = new[]
        {
            T("untagged", "Yellow", "Coldplay", "", bitrate: 320, duration: TimeSpan.FromSeconds(200)),
            T("tagged", "Yellow", "Coldplay", "Parachutes", bitrate: 320, duration: TimeSpan.FromSeconds(266)),
        };

        Assert.Equal(["untagged"], DuplicateTracks.FindLosingIds(same));
        Assert.Empty(DuplicateTracks.FindLosingIds(different));
    }

    // Matching is not transitive through a loose link: a tagged copy and an untagged one,
    // plus a live take as long as neither, give one pair and leave the live take alone.
    [Fact]
    public void FindLosingIds_LeavesATrackThatMatchesNothingAlone()
    {
        var tracks = new[]
        {
            T("tagged", "Yellow", "Coldplay", "Parachutes", bitrate: 320, duration: TimeSpan.FromSeconds(266)),
            T("untagged", "Yellow", "Coldplay", "", bitrate: 128, duration: TimeSpan.FromSeconds(266)),
            T("live", "Yellow", "Coldplay", "Live 2003", bitrate: 320, duration: TimeSpan.FromSeconds(320)),
        };

        Assert.Equal(["untagged"], DuplicateTracks.FindLosingIds(tracks));
    }
}
