using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Who plays (A18, A20, P14 W-6.1.4): whoever starts playback owns it; the device with the headphones plays; a track only
/// the phone plays stays there (A62); either device controls the other; one tap on the quiet line moves it mid-song, from
/// where it is now by the hearer's own clock.
/// </summary>
public class PlaybackOwnerTests
{
    private static NowPlaying OnPhone(bool playing = true, int rate = 1000) =>
        new(WaveSide.Phone, WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(60), playing, rate, 50);

    private static NowPlaying OnWatch(bool playing = true) =>
        new(WaveSide.Watch, WaveMedium.Podcast, Episode42, TimeSpan.FromMinutes(20), playing, 1500, 40);

    // ---- who plays ----

    [Theory]
    [InlineData(WaveSide.Phone)]
    [InlineData(WaveSide.Watch)]
    public void WhoeverStartsItOwnsIt(WaveSide here)
    {
        var plan = PlaybackOwner.Start(here, phoneOnly: false, phoneNear: true, watchHeadphones: true);

        Assert.Equal(StartPlan.Here, plan);
        Assert.Equal(here, PlaybackOwner.PlayerAfter(plan, here));
    }

    [Fact]
    public void TheOneWithTheHeadphonesPlays()
    {
        // Started on the watch with the earbuds on the phone: the phone plays it.
        var plan = PlaybackOwner.Start(WaveSide.Watch, phoneOnly: false, phoneNear: true, watchHeadphones: false);

        Assert.Equal(StartPlan.OnPhone, plan);
        Assert.Equal(WaveSide.Phone, PlaybackOwner.PlayerAfter(plan, WaveSide.Watch));
    }

    [Fact]
    public void WithoutHeadphonesOrThePhoneNothingPlays()
    {
        var plan = PlaybackOwner.Start(WaveSide.Watch, phoneOnly: false, phoneNear: false, watchHeadphones: false);

        Assert.Equal(StartPlan.NoHeadphones, plan);
        Assert.Null(PlaybackOwner.PlayerAfter(plan, WaveSide.Watch));
    }

    [Fact]
    public void WithThePhoneAwayTheWatchPlaysWhatItCan()
    {
        // A15, A83: the watch streams the owner's own music with the phone off.
        Assert.Equal(StartPlan.Here, PlaybackOwner.Start(WaveSide.Watch, phoneOnly: false, phoneNear: false, watchHeadphones: true));
        Assert.Null(PlaybackOwner.PlayerAfter(StartPlan.NeedsPhone, WaveSide.Watch));
    }

    [Fact]
    public void ThePhonePlaysAnythingItStarts()
    {
        Assert.Equal(StartPlan.Here, PlaybackOwner.Start(WaveSide.Phone, phoneOnly: true, phoneNear: true, watchHeadphones: false));
        Assert.Equal(StartPlan.Here, PlaybackOwner.Start(WaveSide.Phone, phoneOnly: false, phoneNear: true, watchHeadphones: true));
    }

    // ---- a move with one tap ----

    [Fact]
    public void AMoveIsOneTap()
    {
        var plan = PlaybackOwner.Move(OnPhone(), TimeSpan.FromSeconds(10), WaveSide.Watch, phoneOnly: false, phoneNear: true, watchHeadphones: true, Owned.Length);

        Assert.Equal(new MovePlan(MoveVerdict.Move, WaveSide.Phone, WaveSide.Watch, TimeSpan.FromSeconds(70), true), plan);
    }

    [Fact]
    public void AMoveCarriesTheSpeed()
    {
        var plan = PlaybackOwner.Move(OnWatch(), TimeSpan.FromSeconds(10), WaveSide.Phone, phoneOnly: false, phoneNear: true, watchHeadphones: true, Episode.Length);

        Assert.Equal(new MovePlan(MoveVerdict.Move, WaveSide.Watch, WaveSide.Phone, TimeSpan.FromMinutes(20) + TimeSpan.FromSeconds(15), true), plan);
    }

    [Fact]
    public void APausedMoveStaysPaused()
    {
        var plan = PlaybackOwner.Move(OnPhone(playing: false), TimeSpan.FromMinutes(5), WaveSide.Watch, phoneOnly: false, phoneNear: true, watchHeadphones: true, Owned.Length);

        Assert.Equal(TimeSpan.FromSeconds(60), plan.From);
        Assert.False(plan.Playing);
    }

    [Fact]
    public void AMoveToWhereItPlaysIsNoMove()
    {
        var plan = PlaybackOwner.Move(OnPhone(), TimeSpan.Zero, WaveSide.Phone, phoneOnly: false, phoneNear: true, watchHeadphones: true, null);

        Assert.Equal(MoveVerdict.AlreadyThere, plan.Verdict);
        Assert.Null(plan.Pauses);
        Assert.Null(plan.Plays);
    }

    [Fact]
    public void NothingPlayingIsNothingToMove()
    {
        Assert.Equal(MoveVerdict.Nothing, PlaybackOwner.Move(null, TimeSpan.Zero, WaveSide.Watch, false, true, true, null).Verdict);
    }

    [Theory]
    [InlineData(WaveSide.Watch)]
    [InlineData(WaveSide.Phone)]
    public void AMoveNeedsThePhoneNear(WaveSide to)
    {
        // Moving to the watch must pause the phone; moving to the phone must reach it.
        var now = to == WaveSide.Watch ? OnPhone() : OnWatch();

        Assert.Equal(MoveVerdict.NeedsPhone, PlaybackOwner.Move(now, TimeSpan.Zero, to, phoneOnly: false, phoneNear: false, watchHeadphones: true, null).Verdict);
    }

    [Fact]
    public void AMoveNeedsHeadphonesOnTheWatch()
    {
        Assert.Equal(MoveVerdict.NoHeadphones, PlaybackOwner.Move(OnPhone(), TimeSpan.Zero, WaveSide.Watch, false, true, watchHeadphones: false, null).Verdict);
    }

    [Fact]
    public void AMoveNeverRunsPastTheEnd()
    {
        var plan = PlaybackOwner.Move(OnPhone(), TimeSpan.FromHours(2), WaveSide.Watch, false, true, true, Owned.Length);

        Assert.Equal(Owned.Length, plan.From);
    }

    // ---- either controls the other ----

    [Theory]
    [InlineData(WaveSide.Watch, WaveSide.Phone, true, ControlRoute.ToPhone)]
    [InlineData(WaveSide.Phone, WaveSide.Watch, true, ControlRoute.ToWatch)]
    [InlineData(WaveSide.Watch, WaveSide.Watch, false, ControlRoute.Here)]
    [InlineData(WaveSide.Phone, WaveSide.Phone, false, ControlRoute.Here)]
    [InlineData(WaveSide.Watch, WaveSide.Phone, false, ControlRoute.Unreachable)]
    [InlineData(WaveSide.Phone, WaveSide.Watch, false, ControlRoute.Unreachable)]
    public void EitherDeviceControlsTheOther(WaveSide here, WaveSide player, bool otherNear, ControlRoute route)
    {
        Assert.Equal(route, PlaybackOwner.Route(here, player, otherNear));
    }

    [Fact]
    public void WithNothingPlayingAControlActsHere()
    {
        Assert.Equal(ControlRoute.Here, PlaybackOwner.Route(WaveSide.Watch, null, otherNear: false));
    }

    // ---- where playback is now ----

    [Fact]
    public void PlayingCarriesForward()
    {
        Assert.Equal(TimeSpan.FromSeconds(75), PlaybackOwner.Where(OnPhone(), TimeSpan.FromSeconds(15), Owned.Length));
    }

    [Fact]
    public void PausedStaysPut()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), PlaybackOwner.Where(OnPhone(playing: false), TimeSpan.FromMinutes(9), Owned.Length));
    }

    [Fact]
    public void WhereIsNeverPastTheEnd()
    {
        Assert.Equal(Owned.Length, PlaybackOwner.Where(OnPhone(), TimeSpan.FromHours(1), Owned.Length));
        Assert.Equal(WaveLimits.Length, PlaybackOwner.Where(OnPhone(), TimeSpan.FromDays(3), null));
    }

    [Fact]
    public void AClockThatStepsBackMovesNothing()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), PlaybackOwner.Where(OnPhone(), TimeSpan.FromSeconds(-30), Owned.Length));
    }

    // ---- the run of reports ----

    [Fact]
    public void TheLaterReportWins()
    {
        var held = new WavePosition(OnPhone(), 7, T0);

        Assert.True(PlaybackOwner.IsNewer(held, new WavePosition(OnWatch(), 8, T0.AddMinutes(-10))));
        Assert.False(PlaybackOwner.IsNewer(held, new WavePosition(OnWatch(), 6, T0.AddMinutes(10))));
    }

    [Fact]
    public void OnATieThePhonesReportWins()
    {
        var watch = new WavePosition(OnWatch(), 7, T0);
        var phone = new WavePosition(OnPhone(), 7, T0);

        Assert.True(PlaybackOwner.IsNewer(watch, phone));
        Assert.False(PlaybackOwner.IsNewer(phone, watch));
        Assert.False(PlaybackOwner.IsNewer(phone, phone));
    }

    [Fact]
    public void NothingPlayingOnATieIsNoNewer()
    {
        var phone = new WavePosition(OnPhone(), 7, T0);

        Assert.False(PlaybackOwner.IsNewer(phone, new WavePosition(null, 7, T0)));
        Assert.True(PlaybackOwner.IsNewer(phone, new WavePosition(null, 8, T0)));
    }

    [Fact]
    public void TheRunGoesOnFromWhatWasHeard()
    {
        Assert.Equal(1, PlaybackOwner.NextSeq(null));
        Assert.Equal(8, PlaybackOwner.NextSeq(new WavePosition(OnPhone(), 7, T0)));
    }

    // ---- the quiet line ----

    [Theory]
    [InlineData(WaveSide.Watch, false, true, WaveLine.PlayOnPhone)]
    [InlineData(WaveSide.Watch, false, false, WaveLine.None)]
    [InlineData(WaveSide.Phone, false, true, WaveLine.PlayingOnPhone)]
    [InlineData(WaveSide.Phone, true, true, WaveLine.PlayingOnPhone)]
    [InlineData(WaveSide.Phone, false, false, WaveLine.NeedsPhone)]
    [InlineData(null, true, false, WaveLine.NeedsPhone)]
    [InlineData(null, true, true, WaveLine.None)]
    [InlineData(null, false, false, WaveLine.None)]
    public void TheLineSaysWhereItPlays(WaveSide? player, bool phoneOnly, bool phoneNear, WaveLine line)
    {
        Assert.Equal(line, PlaybackOwner.Line(player, phoneOnly, phoneNear));
    }

    [Theory]
    [InlineData(WaveLine.PlayOnPhone, WaveSide.Phone)]
    [InlineData(WaveLine.PlayingOnPhone, WaveSide.Watch)]
    [InlineData(WaveLine.NeedsPhone, null)]
    [InlineData(WaveLine.None, null)]
    public void ATapOnTheLineMovesIt(WaveLine line, WaveSide? to)
    {
        Assert.Equal(to, PlaybackOwner.Tap(line));
    }
}
