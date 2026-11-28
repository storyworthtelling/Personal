using Watch.Domain.Dash;
using static Watch.Tests.Dash.DashFixtures;

namespace Watch.Tests.Dash;

/// <summary>
/// The call note after a system call (W-5.1.5, A13; mock: After the call). The watch's own Phone app rings and takes the
/// call; Dash hears only the platform's call state (off hook, then idle) and nothing about who it was, keeps the end in
/// memory, and offers the note the next time it opens, once. Which call it was, and whose, is Post's to say.
/// </summary>
public class AfterCallTests
{
    private static AfterCall Heard(params (CallState State, int Second)[] states)
    {
        var watch = new AfterCall();
        foreach (var (state, second) in states)
        {
            watch.Heard(state, T0.AddSeconds(second));
        }
        return watch;
    }

    [Fact]
    public void AnAnsweredCallEndsWhenItGoesIdle()
    {
        var watch = new AfterCall();

        Assert.Null(watch.Heard(CallState.Ringing, T0));
        Assert.Null(watch.Heard(CallState.OffHook, T0.AddSeconds(10)));
        var end = watch.Heard(CallState.Idle, T0.AddSeconds(370));

        Assert.Equal(new CallEnd(T0.AddSeconds(370), T0.AddSeconds(10)), end);
        Assert.Equal(TimeSpan.FromMinutes(6), end!.Length);
    }

    [Fact]
    public void AMissedCallIsNoEnd()
    {
        // It rang and stopped: nobody was on it, so there is nothing to note.
        var watch = new AfterCall();
        watch.Heard(CallState.Ringing, T0);

        Assert.Null(watch.Heard(CallState.Idle, T0.AddSeconds(30)));
        Assert.Null(watch.Due(T0.AddSeconds(40)));
    }

    [Fact]
    public void IdleAfterIdleIsNoEnd()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));

        Assert.Null(watch.Heard(CallState.Idle, T0.AddSeconds(90)));
    }

    [Fact]
    public void AFreshProcessThatHearsIdleHasHeardAnEnd()
    {
        // The process can die during a long call; the idle that follows comes to a new one, which heard nothing before.
        var end = new AfterCall().Heard(CallState.Idle, T0);

        Assert.Equal(new CallEnd(T0, null), end);
        Assert.Null(end!.Length);
    }

    [Fact]
    public void ACallIsTimedFromItsFirstOffHook()
    {
        // Call waiting or a held call can say off hook again; the call began at the first.
        var watch = Heard((CallState.OffHook, 0), (CallState.OffHook, 30));

        Assert.Equal(TimeSpan.FromSeconds(90), watch.Heard(CallState.Idle, T0.AddSeconds(90))!.Length);
    }

    [Fact]
    public void AnEndIsOfferedForHalfAnHour()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        var ended = T0.AddSeconds(60);

        Assert.Equal(TimeSpan.FromMinutes(30), AfterCall.OfferFor);
        Assert.NotNull(watch.Due(ended));
        Assert.NotNull(watch.Due(ended + AfterCall.OfferFor));
        Assert.Null(watch.Due(ended + AfterCall.OfferFor + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void ANewerCallTakesTheOffersPlace()
    {
        // One offer, like the phone's one slot: the call that ended last is the one asked about.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60), (CallState.OffHook, 120), (CallState.Idle, 300));

        Assert.Equal(T0.AddSeconds(300), watch.Due(T0.AddSeconds(310))!.Ended);
    }

    [Fact]
    public void ASettledOfferIsNotDueAgain()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        var end = watch.Due(T0.AddSeconds(70))!;

        watch.Settle(end);

        Assert.Null(watch.Due(T0.AddSeconds(80)));
    }

    [Fact]
    public void SettlingAnOlderEndKeepsANewerOne()
    {
        // The answer about one call came back after another had ended: the newer one is still to be asked about.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        var older = watch.Due(T0.AddSeconds(61))!;
        watch.Heard(CallState.OffHook, T0.AddSeconds(120));
        watch.Heard(CallState.Idle, T0.AddSeconds(300));

        watch.Settle(older);

        Assert.Equal(T0.AddSeconds(300), watch.Due(T0.AddSeconds(310))!.Ended);
    }

    [Fact]
    public void TheLengthIsThePhonesTalkWhenItHasOne()
    {
        // The wrist's own timing runs from off hook, which for a call it placed includes the ring; Post's log is the talk.
        var end = new CallEnd(T0, T0.AddMinutes(-7));

        Assert.Equal(TimeSpan.FromMinutes(6), AfterCall.LengthOf((DashCall)Messages["call"], end));
        Assert.Equal(TimeSpan.FromMinutes(7), AfterCall.LengthOf((DashCall)Messages["call with no name"], end));
        Assert.Null(AfterCall.LengthOf((DashCall)Messages["call with no name"], new CallEnd(T0, null)));
    }

    // ---- the fix round: the offer crosses a restart, and an answer waits for the screen (finding 4) ----

    private static AfterCall Again(AfterCall watch, DateTimeOffset at) => AfterCall.From(watch.Record(at), at);

    [Fact]
    public void TheOfferCrossesARestart()
    {
        // The receiver's process goes between the call and the next time Dash opens: the end is still waiting.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 360));

        Assert.Equal(new CallEnd(T0.AddSeconds(360), T0), Again(watch, T0.AddSeconds(400)).Due(T0.AddSeconds(400)));
    }

    [Fact]
    public void ACallUnderWayCrossesARestart()
    {
        // The process went during a long call: the one that hears it end still knows when it began.
        var watch = Heard((CallState.Ringing, 0), (CallState.OffHook, 5));

        var end = Again(watch, T0.AddMinutes(20)).Heard(CallState.Idle, T0.AddMinutes(30));

        Assert.Equal(new CallEnd(T0.AddMinutes(30), T0.AddSeconds(5)), end);
    }

    [Fact]
    public void AnIdleWatchStaysIdleAcrossARestart()
    {
        // A process that heard nothing takes a lone idle for an end; one that remembers the last idle does not.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        watch.Settle(watch.Due(T0.AddSeconds(60))!);

        var again = Again(watch, T0.AddSeconds(90));

        Assert.Null(again.Heard(CallState.Idle, T0.AddMinutes(5)));
        Assert.Null(again.Due(T0.AddMinutes(5)));
    }

    [Fact]
    public void AnOfferPastItsHalfHourIsNotKept()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        var record = watch.Record(T0.AddMinutes(32));

        Assert.Null(AfterCall.From(record, T0.AddMinutes(32)).Due(T0.AddMinutes(32)));
        Assert.DoesNotContain(T0.AddSeconds(60).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture), record);
    }

    [Fact]
    public void ACallUnderWayForADayIsForgotten()
    {
        var watch = Heard((CallState.OffHook, 0));

        var end = Again(watch, T0.AddHours(25)).Heard(CallState.Idle, T0.AddHours(25));

        Assert.Equal(new CallEnd(T0.AddHours(25), null), end);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbled")]
    [InlineData("v2\toff-hook\t1795000000000\t-\t-")]
    [InlineData("v1\tsideways\t-\t-\t-")]
    [InlineData("v1\tidle\tsoon\t-\t-")]
    [InlineData("v1\tidle\t-\t-")]
    public void ADamagedRecordRemembersNothing(string? record)
    {
        var watch = AfterCall.From(record, T0);

        Assert.Null(watch.Due(T0));
        Assert.Equal(new CallEnd(T0.AddSeconds(5), null), watch.Heard(CallState.Idle, T0.AddSeconds(5)));
    }

    [Fact]
    public void TheRecordIsWordsAndMomentsOnly()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 360));
        var end = watch.Due(T0.AddSeconds(360))!;
        watch.Answered(end, (DashCall)Messages["call"]);

        var record = watch.Record(T0.AddSeconds(400));

        Assert.Matches(@"^v1\t(idle|ringing|off-hook|-)(\t(\d+|-)){3}$", record);
        Assert.DoesNotContain("Robin", record, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAnswerWaitsForTheScreen()
    {
        // Post's answer can land while People waiting is away; it is held for the next time the screen is in front.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 360));
        var end = watch.Due(T0.AddSeconds(360))!;
        var call = (DashCall)Messages["call"];

        watch.Answered(end, call);
        Assert.Equal(call, watch.AnswerFor(end));

        watch.Settle(end);
        Assert.Null(watch.AnswerFor(end));
    }

    [Fact]
    public void AnAnswerForAnOlderCallIsNotHeld()
    {
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 60));
        var first = watch.Due(T0.AddSeconds(60))!;
        watch.Heard(CallState.OffHook, T0.AddSeconds(100));
        var second = watch.Heard(CallState.Idle, T0.AddSeconds(200))!;

        watch.Answered(first, (DashCall)Messages["call"]);

        Assert.Null(watch.AnswerFor(first));
        Assert.Null(watch.AnswerFor(second));
    }

    [Fact]
    public void AnAnswerIsNeverWrittenDown()
    {
        // It names the caller, so it lives in memory only; after a restart the wrist asks Post again.
        var watch = Heard((CallState.OffHook, 0), (CallState.Idle, 360));
        var end = watch.Due(T0.AddSeconds(360))!;
        watch.Answered(end, (DashCall)Messages["call"]);

        var again = Again(watch, T0.AddSeconds(400));

        Assert.Equal(end, again.Due(T0.AddSeconds(400)));
        Assert.Null(again.AnswerFor(end));
    }
}
