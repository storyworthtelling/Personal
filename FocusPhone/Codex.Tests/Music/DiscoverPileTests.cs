using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class DiscoverPileTests
{
    private static CratePick P(string id, DiscoveryKind kind = DiscoveryKind.Album) =>
        new(id, $"Record {id}", "An Artist", Kind: kind);

    private static DiscoveryPile Pile(params string[] ids) => new([.. ids.Select(id => P(id))]);

    [Fact]
    public void ThePileOpensOnItsFirstPickWithTheRestUnderIt()
    {
        var pile = Pile("a", "b", "c");

        Assert.Equal("a", pile.Current!.Id);
        Assert.Equal(2, pile.Remaining);
        Assert.Equal(["b", "c"], pile.Under().Select(pick => pick.Id));
    }

    [Fact]
    public void PassingOnAPickTakesItOffThePileAndStrikesIt()
    {
        var pile = Pile("a", "b", "c");

        var passed = pile.PassOn();

        Assert.Equal("a", passed!.Id);
        Assert.Equal("b", pile.Current!.Id);
        Assert.Equal(["a"], pile.Vetoed);
        Assert.Equal(1, pile.Remaining);
    }

    [Fact]
    public void LaterTakesItOffThePileAndKeepsItForNextWeek()
    {
        var pile = Pile("a", "b");

        var kept = pile.Later();

        Assert.Equal("a", kept!.Id);
        Assert.Equal("b", pile.Current!.Id);
        Assert.Equal(["a"], pile.Held);
        Assert.Empty(pile.Vetoed);
    }

    // The dog-ear's Undo: the pick comes back on top, unmarked.
    [Fact]
    public void UndoPutsThePickBackOnTop()
    {
        var pile = Pile("a", "b", "c");
        pile.PassOn();
        pile.Later();

        pile.Undo("a");

        Assert.Equal("a", pile.Current!.Id);
        Assert.Empty(pile.Vetoed);
        Assert.Equal(["b"], pile.Held);
    }

    // A tap on the top cover lays it at the bottom, as a hand does with a pile.
    [Fact]
    public void ToTheBottomLaysTheTopPickUnderTheRest()
    {
        var pile = Pile("a", "b", "c");

        pile.ToTheBottom();

        Assert.Equal("b", pile.Current!.Id);
        Assert.Equal(["c", "a"], pile.Under().Select(pick => pick.Id));
    }

    [Fact]
    public void APileOfOneStaysPutWhenLaidAtTheBottom()
    {
        var pile = Pile("a");

        pile.ToTheBottom();

        Assert.Equal("a", pile.Current!.Id);
    }

    // A pick decided before the app was closed stays off the pile; one from a pile that is gone is forgotten.
    [Fact]
    public void DecisionsAreRestoredOnlyForPicksInThisPile()
    {
        var pile = new DiscoveryPile([P("a"), P("b"), P("c")], vetoed: ["a", "gone"], held: ["b", "gone"]);

        Assert.Equal("c", pile.Current!.Id);
        Assert.Equal(["a"], pile.Vetoed);
        Assert.Equal(["b"], pile.Held);
    }

    [Fact]
    public void AGoneThroughPileHasNothingOnTopAndSaysSo()
    {
        var pile = Pile("a");

        pile.Later();

        Assert.Null(pile.Current);
        Assert.True(pile.IsGoneThrough);
        Assert.Equal(0, pile.Remaining);
    }

    [Fact]
    public void AnEmptyPileIsNotGoneThrough()
    {
        Assert.False(Pile().IsGoneThrough);
    }

    [Fact]
    public void UnderShowsAtMostThreeCovers()
    {
        var pile = Pile("a", "b", "c", "d", "e", "f");

        Assert.Equal(["b", "c", "d"], pile.Under().Select(pick => pick.Id));
    }
}

public class PileCarryTests
{
    private static Recommendation R(string title, string artist = "An Artist", DiscoveryKind kind = DiscoveryKind.Album) =>
        new(title, artist, $"why {title}", kind);

    // Later keeps a pick past Friday (owner's ruling): it lies on top of next week's pile.
    [Fact]
    public void HeldPicksLieOnTopOfTheNewPile()
    {
        var outgoing = new[] { R("Old one"), R("Kept") };
        var held = new[] { Discoveries.Key(R("Kept")) };
        var fresh = new[] { R("New one"), R("Another") };

        var next = PileCarry.Next(outgoing, held, fresh);

        Assert.Equal(["Kept", "New one", "Another"], next.Select(pick => pick.Title));
    }

    [Fact]
    public void AHeldPickTheRecommenderNamedAgainIsNotOnThePileTwice()
    {
        var outgoing = new[] { R("Kept") };
        var held = new[] { Discoveries.Key(R("Kept")) };

        var next = PileCarry.Next(outgoing, held, [R("Kept"), R("New one")]);

        Assert.Equal(["Kept", "New one"], next.Select(pick => pick.Title));
    }

    [Fact]
    public void WithNothingHeldTheNewPileIsTheRecommendersAlone()
    {
        var next = PileCarry.Next([R("Old one")], [], [R("New one")]);

        Assert.Equal(["New one"], next.Select(pick => pick.Title));
    }

    [Fact]
    public void WhatWasHeldWasHeldFromTheOutgoingPileOnly()
    {
        var next = PileCarry.Next([R("Old one")], [Discoveries.Key(R("Never in the pile"))], [R("New one")]);

        Assert.Equal(["New one"], next.Select(pick => pick.Title));
    }
}

public class PileLayoutTests
{
    // The board's pile, on its 284dp column: three covers under, the top one taped over them.
    [Fact]
    public void OnTheBoardsWidthThePileLiesWhereTheBoardLaidIt()
    {
        var top = PileLayout.Top(PileLayout.BoardWidthDp);
        var under = PileLayout.Under(3, PileLayout.BoardWidthDp);

        Assert.Equal(new ClippingPlace(40, 12, 240, 240, -1), top);
        Assert.Equal(new ClippingPlace(44, 4, 230, 230, 3), under[0]);
        Assert.Equal(new ClippingPlace(36, 10, 230, 230, -6), under[1]);
        Assert.Equal(new ClippingPlace(52, 18, 230, 230, 7), under[2]);
        Assert.Equal(282, PileLayout.HeightDp(PileLayout.BoardWidthDp));
    }

    [Fact]
    public void ANarrowerColumnScalesThePileDown()
    {
        var half = PileLayout.BoardWidthDp / 2;

        Assert.Equal(new ClippingPlace(20, 6, 120, 120, -1), PileLayout.Top(half));
        Assert.Equal(141, PileLayout.HeightDp(half));
    }

    // A wider phone keeps the board's size, centred, rather than a cover taller than the screen.
    [Fact]
    public void AWiderColumnCentresThePileAtTheBoardsSize()
    {
        var top = PileLayout.Top(PileLayout.BoardWidthDp + 100);

        Assert.Equal(new ClippingPlace(90, 12, 240, 240, -1), top);
        Assert.Equal(282, PileLayout.HeightDp(PileLayout.BoardWidthDp + 100));
    }

    [Fact]
    public void OnlyAsManyCoversLieUnderAsThePileHas()
    {
        Assert.Single(PileLayout.Under(1, PileLayout.BoardWidthDp));
        Assert.Empty(PileLayout.Under(0, PileLayout.BoardWidthDp));
        Assert.Equal(3, PileLayout.Under(9, PileLayout.BoardWidthDp).Count);
    }
}

public class PileWordsTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    [Fact]
    public void AnAlbumNamesItsMakerHowNewItIsAndItsSongs()
    {
        var cover = new PickCover("c.jpg", 10, new DateOnly(2026, 12, 1), null, DateTimeOffset.UnixEpoch);

        Assert.Equal("Mara Lind · new this month · 10 songs", PileWords.Line("Mara Lind", DiscoveryKind.Album, cover, Today));
    }

    [Fact]
    public void ThisWeeksReleaseIsNewThisWeek()
    {
        var cover = new PickCover(null, 1, new DateOnly(2026, 12, 14), null, DateTimeOffset.UnixEpoch);

        Assert.Equal("Mara Lind · new this week · 1 song", PileWords.Line("Mara Lind", DiscoveryKind.Album, cover, Today));
    }

    [Fact]
    public void AnOlderReleaseSaysNothingAboutItsAge()
    {
        var cover = new PickCover(null, 9, new DateOnly(2025, 3, 1), null, DateTimeOffset.UnixEpoch);

        Assert.Equal("Mara Lind · 9 songs", PileWords.Line("Mara Lind", DiscoveryKind.Album, cover, Today));
    }

    [Fact]
    public void AReleaseDateStillToComeSaysNothingAboutItsAge()
    {
        var cover = new PickCover(null, null, new DateOnly(2027, 1, 9), null, DateTimeOffset.UnixEpoch);

        Assert.Equal("Mara Lind", PileWords.Line("Mara Lind", DiscoveryKind.Album, cover, Today));
    }

    [Fact]
    public void ASongNamesTheAlbumItIsFrom()
    {
        var cover = new PickCover(null, 12, new DateOnly(2026, 12, 1), "Hedgerow", DateTimeOffset.UnixEpoch);

        Assert.Equal("Mara Lind · new this month · from Hedgerow", PileWords.Line("Mara Lind", DiscoveryKind.Song, cover, Today));
    }

    [Fact]
    public void AShowWithNoPublisherAndNothingFoundHasNoLine()
    {
        Assert.Equal(string.Empty, PileWords.Line(" ", DiscoveryKind.Podcast, null, Today));
    }

    // The board's line is "New albums, one at a time"; a pile that holds songs or shows too says finds.
    [Fact]
    public void TheHeaderNamesWhatThePileHolds()
    {
        Assert.Equal("New albums, one at a time", PileWords.Header([DiscoveryKind.Album, DiscoveryKind.Album]));
        Assert.Equal("New finds, one at a time", PileWords.Header([DiscoveryKind.Album, DiscoveryKind.Podcast]));
        Assert.Equal("New finds, one at a time", PileWords.Header([]));
    }

    [Fact]
    public void WhatIsLeftInThePile()
    {
        Assert.Equal("5 more in the pile", PileWords.Remaining(5));
        Assert.Equal("1 more in the pile", PileWords.Remaining(1));
        Assert.Equal("The last one in the pile", PileWords.Remaining(0));
    }

    [Fact]
    public void AShowIsFollowedRatherThanListenedTo()
    {
        Assert.Equal("Listen", PileWords.Primary(DiscoveryKind.Album));
        Assert.Equal("Listen", PileWords.Primary(DiscoveryKind.Song));
        Assert.Equal("Follow", PileWords.Primary(DiscoveryKind.Podcast));
    }

    [Fact]
    public void AGoneThroughPileSaysWhatComesBackOnFriday()
    {
        Assert.Equal("You’ve been through this week’s pile. The next one comes on Friday.", PileWords.GoneThrough(0));
        Assert.Equal("You’ve been through this week’s pile. 2 picks come back on Friday.", PileWords.GoneThrough(2));
        Assert.Equal("You’ve been through this week’s pile. 1 pick comes back on Friday.", PileWords.GoneThrough(1));
    }
}

public class PickCoverBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void APickNeverLookedForIsLookedFor()
    {
        Assert.True(PickCoverBook.Empty.NeedsLook("k", Now));
    }

    [Fact]
    public void AFoundCoverIsNotLookedForAgain()
    {
        var book = PickCoverBook.Empty.With("k", new PickCover("c.jpg", 10, null, null, Now.AddDays(-90)));

        Assert.False(book.NeedsLook("k", Now));
    }

    [Fact]
    public void ALookThatFoundNothingIsTriedAgainAfterAWeek()
    {
        var book = PickCoverBook.Empty.With("k", new PickCover(null, null, null, null, Now.AddDays(-6)));
        var older = PickCoverBook.Empty.With("k", new PickCover(null, null, null, null, Now.AddDays(-8)));

        Assert.False(book.NeedsLook("k", Now));
        Assert.True(older.NeedsLook("k", Now));
    }

    [Fact]
    public void KeepingOnlyThePilesPicksDropsTheRest()
    {
        var book = PickCoverBook.Empty
            .With("a", new PickCover("a.jpg", 1, null, null, Now))
            .With("b", new PickCover("b.jpg", 1, null, null, Now));

        var kept = book.KeepOnly(["a"]);

        Assert.NotNull(kept.Find("a"));
        Assert.Null(kept.Find("b"));
        Assert.Equal(["b.jpg"], book.Dropped(kept));
    }

    [Fact]
    public void TheBookRoundTrips()
    {
        var book = PickCoverBook.Empty.With("a", new PickCover("a.jpg", 7, new DateOnly(2026, 12, 4), "Hedgerow", Now));

        var read = PickCoverBookCodec.Read(PickCoverBookCodec.Write(book));

        Assert.Equal(book.Find("a"), read.Find("a"));
    }

    [Fact]
    public void AnUnreadableBookReadsAsEmpty()
    {
        Assert.Null(PickCoverBookCodec.Read("{not json").Find("a"));
        Assert.Null(PickCoverBookCodec.Read(null).Find("a"));
    }
}
