using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Apps;

/// <summary>Which visits count as opened and closed within ten seconds, whatever opened the app.</summary>
public class QuickCloseTests
{
    private const string Bargain = "com.example.bargain";
    private const string Reader = "com.example.reader";
    private const string Shelf = "shelf";
    private const string Recents = "recents";
    private const string Call = "call";
    private const string Passing = "passing";
    private const string Dark = "dark";

    private static readonly DateTimeOffset Start = new(2026, 12, 26, 15, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<string> Closed(params (double Second, string What)[] moments) =>
        QuickClose.Find(
            moments.Select(m => m.What == Dark
                ? new ScreenMoment(ScreenMomentKind.Dark, Start.AddSeconds(m.Second))
                : new ScreenMoment(ScreenMomentKind.Shown, Start.AddSeconds(m.Second), m.What)),
            moment => moment.Package switch
            {
                Shelf => ScreenPart.Shelf,
                Recents => ScreenPart.Recents,
                Call => ScreenPart.Call,
                Passing => ScreenPart.Passing,
                _ => ScreenPart.Book,
            }).Select(closed => closed.Package).ToList();

    [Fact]
    public void OpenedAndClosedWithinTenSecondsCounts() =>
        Assert.Equal([Bargain], Closed((0, Shelf), (1, Bargain), (5, Shelf)));

    [Fact]
    public void TenSecondsCountsAndElevenDoesNot()
    {
        Assert.Equal([Bargain], Closed((0, Bargain), (10, Shelf)));
        Assert.Empty(Closed((0, Bargain), (11, Shelf)));
    }

    [Fact]
    public void AnAppsOwnScreensAreOneVisit() =>
        Assert.Empty(Closed((0, Bargain), (6, Bargain), (12, Shelf)));

    [Fact]
    public void ALinkFollowedAndClosedCountsForTheAppItOpened() =>
        Assert.Equal([Bargain], Closed((0, Reader), (30, Bargain), (34, Reader), (60, Shelf)));

    [Fact]
    public void AnAppThatHandsOnToAnotherWasNotClosed() =>
        Assert.Empty(Closed((0, Reader), (4, Bargain), (60, Shelf)));

    [Fact]
    public void TheAppUnderneathKeepsItsOwnStart() =>
        Assert.Equal([Bargain], Closed((0, Reader), (8, Bargain), (12, Reader), (14, Shelf)));

    [Fact]
    public void LeavingThroughRecentsClosesAtRecents()
    {
        Assert.Equal([Bargain], Closed((0, Bargain), (4, Recents), (30, Shelf)));
        Assert.Equal([Bargain], Closed((0, Bargain), (4, Recents), (6, Reader), (60, Shelf)));
    }

    [Fact]
    public void ComingBackFromRecentsIsTheSameVisit() =>
        Assert.Empty(Closed((0, Bargain), (4, Recents), (6, Bargain), (40, Shelf)));

    [Fact]
    public void ACallOrADarkScreenIsNotAClose()
    {
        Assert.Empty(Closed((0, Bargain), (3, Call), (7, Shelf)));
        Assert.Empty(Closed((0, Bargain), (3, Call), (5, Bargain), (8, Shelf)));
        Assert.Empty(Closed((0, Bargain), (3, Dark), (6, Shelf)));
    }

    [Fact]
    public void APermissionQuestionOrSignInIsPartOfTheApp() =>
        Assert.Empty(Closed((0, Bargain), (3, Passing), (20, Bargain), (24, Shelf)));

    [Fact]
    public void EachVisitIsJudgedByItself() =>
        Assert.Equal([Bargain, Bargain], Closed((0, Bargain), (3, Shelf), (5, Bargain), (8, Shelf), (9, Reader), (60, Shelf)));

    [Fact]
    public void AnAppStillOpenIsNotClosed() => Assert.Empty(Closed((0, Shelf), (1, Bargain)));

    // Score opens YouTube Music for a moment and comes back; twice in a day would otherwise suspend the music.
    [Fact]
    public void AnAppBorrowedForAMomentWasNeverClosed()
    {
        const string score = "com.storyworthtelling.focusphone.audio";
        const string music = "com.google.android.apps.youtube.music";

        Assert.Empty(QuickClose.Find([Shown(0, score), Shown(30, music), Shown(34, score)], _ => ScreenPart.Book, QuickClose.Borrowed));
        Assert.Equal(music, Assert.Single(QuickClose.Find(
            [Shown(0, Reader), Shown(30, music), Shown(34, Reader)], _ => ScreenPart.Book, QuickClose.Borrowed)).Package);
    }

    private static ScreenMoment Shown(double second, string package) => new(ScreenMomentKind.Shown, Start.AddSeconds(second), package);
}
