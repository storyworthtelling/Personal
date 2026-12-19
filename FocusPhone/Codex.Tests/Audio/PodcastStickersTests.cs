using Codex.Domain.Audio;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Audio;

/// <summary>The Podcasts tab as the approved board draws it: show logos as stickers, then the newest episodes.</summary>
public class PodcastStickersTests
{
    private const float Width = 310;
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);

    private static Episode Ep(string id, string feedId, int hoursAfterT0, int? minutes = null) =>
        new(id, feedId, $"Episode {id}", T0.AddHours(hoursAfterT0),
            minutes is { } m ? TimeSpan.FromMinutes(m) : null);

    private static readonly Dictionary<string, string> Titles = new()
    {
        ["f1"] = "Morning Pour",
        ["f2"] = "Night Sky Hour",
    };

    [Fact]
    public void TheFirstFourStickersLieWhereTheBoardLaidThem()
    {
        var places = Enumerable.Range(0, 4).Select(i => PodcastStickers.Place(i, Width)).ToList();

        Assert.Equal(new ClippingPlace(26, 8, 104, 104, -6), places[0]);
        Assert.Equal(new ClippingPlace(176, 0, 104, 104, 5), places[1]);
        Assert.Equal(new ClippingPlace(34, 170, 104, 104, 4), places[2]);
        Assert.Equal(new ClippingPlace(184, 166, 104, 104, -4), places[3]);
    }

    [Fact]
    public void StickersScaleWithThePage()
    {
        var half = PodcastStickers.Place(1, Width / 2);

        Assert.Equal(88, half.LeftDp);
        Assert.Equal(52, half.WidthDp);
        Assert.Equal(5, half.Tilt);
    }

    [Fact]
    public void EveryStickerAndItsWordsFitTheSheetAndNoneOverlap()
    {
        const int shows = 9;
        var places = Enumerable.Range(0, shows).Select(i => PodcastStickers.Place(i, Width)).ToList();

        foreach (var place in places)
        {
            Assert.InRange(place.LeftDp, 0, Width - place.WidthDp);
            Assert.InRange(place.TopDp + place.HeightDp + PodcastStickers.WordsDp, 0, PodcastStickers.HeightDp(shows, Width));
            Assert.InRange(Math.Abs(place.Tilt), 3, 6);
        }

        for (var i = 0; i < shows; i++)
        {
            for (var j = i + 1; j < shows; j++)
            {
                var a = places[i];
                var b = places[j];
                var apart = a.LeftDp + a.WidthDp <= b.LeftDp || b.LeftDp + b.WidthDp <= a.LeftDp
                    || a.TopDp + a.HeightDp + PodcastStickers.WordsDp <= b.TopDp
                    || b.TopDp + b.HeightDp + PodcastStickers.WordsDp <= a.TopDp;
                Assert.True(apart, $"stickers {i} and {j} overlap");
            }
        }
    }

    [Fact]
    public void NoShowsMeansNoSheet() => Assert.Equal(0, PodcastStickers.HeightDp(0, Width));

    [Fact]
    public void TheHeaderLineCountsShowsAndNewEpisodes()
    {
        var shelf = new[]
        {
            new ShowSummary("f1", "Morning Pour", 2, T0),
            new ShowSummary("f2", "Night Sky Hour", 5, T0),
        };

        Assert.Equal("2 shows · 7 new episodes", PodcastWords.Line(shelf));
        Assert.Equal("1 show · 1 new episode", PodcastWords.Line([new ShowSummary("f1", "Morning Pour", 1, T0)]));
        Assert.Null(PodcastWords.Line([]));
    }

    [Fact]
    public void AStickerSaysHowManyAreNew() =>
        Assert.Equal("2 new", PodcastWords.New(new ShowSummary("f1", "Morning Pour", 2, T0)));

    [Fact]
    public void NewestFirstListsTheNewestUnplayedAcrossShows()
    {
        var episodes = new[]
        {
            Ep("a", "f1", 0, 34),
            Ep("b", "f2", 5, 51),
            Ep("c", "f1", 9),
            Ep("d", "f2", 1, 42),
        };

        var newest = PodcastWords.Newest(episodes, Titles, new HashSet<string> { "c" }, take: 3);

        Assert.Equal(["b", "d", "a"], newest.Select(item => item.Episode.Id));
        Assert.Equal("Night Sky Hour", newest[0].Show);
        Assert.Equal("51 min", newest[0].Length);
    }

    [Fact]
    public void AnEpisodeWithNoLengthSaysNone()
    {
        var newest = PodcastWords.Newest([Ep("a", "f1", 0)], Titles, new HashSet<string>(), take: 3);

        Assert.Null(Assert.Single(newest).Length);
    }

    [Fact]
    public void ThePlayTheNewestPickIsTheFirstOfNewestFirst()
    {
        var episodes = new[] { Ep("a", "f1", 0), Ep("b", "f2", 5) };

        Assert.Equal("b", PodcastWords.Newest(episodes, Titles, new HashSet<string>(), take: 1).Single().Episode.Id);
        Assert.Empty(PodcastWords.Newest(episodes, Titles, new HashSet<string> { "a", "b" }, take: 1));
    }
}
