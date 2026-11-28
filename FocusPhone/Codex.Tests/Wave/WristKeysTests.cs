using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Keys;
using Watch.Domain.Updates;
using Xunit;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's half of the handed-over token (plan §2.4, A61, B3; P14 C1): an ask from Wave answered once with a read-only Drive
/// token or with why not; a fresh token for every ask that isn't crossing another, so one Google refused on the wrist is
/// never handed back; and a life no longer than the phone itself reuses a token, less what has passed since it was fetched.
/// </summary>
public class WristKeysTests
{
    // Invented: each says so, so the repository's key guards read it as the stand-in it is.
    private const string Raw = "invented.phone-handover-token_for-the-tests";

    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);

    private static ContractRead<KeyMessage> Read(KeyMessage message) => KeyCodec.Decode(WatchIdentity.GoogleKeysPath, KeyCodec.Encode(message));

    [Fact]
    public void AnAskIsAnswered()
    {
        Assert.Equal(new KeysAnswer(TokenScope.DriveReadOnly), WristKeys.Turn(Read(new TokenAsk(TokenScope.DriveReadOnly))));
    }

    [Fact]
    public void TheWatchsHalfArrivingAtThePhoneIsLeftAlone()
    {
        var handoff = new TokenHandoff(TokenScope.DriveReadOnly, AccessToken.From(Raw)!, TimeSpan.FromMinutes(30));

        Assert.IsType<KeysIgnored>(WristKeys.Turn(Read(handoff)));
        Assert.IsType<KeysIgnored>(WristKeys.Turn(Read(new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.Failed))));
    }

    [Theory]
    [InlineData(ContractRefusal.Newer)]
    [InlineData(ContractRefusal.Unreadable)]
    public void ARefusedMessageIsLeftAlone(ContractRefusal why)
    {
        Assert.IsType<KeysIgnored>(WristKeys.Turn(ContractRead<KeyMessage>.Refused(why, 2)));
    }

    [Fact]
    public void TheFirstAskFetches()
    {
        Assert.Equal(FetchPlan.Fetch, WristKeys.Plan(null, T0));
    }

    [Fact]
    public void AnAskCrossingTheLastIsHandedTheSame()
    {
        var last = new Handed(Raw, T0.AddMinutes(-3), T0.AddSeconds(-30));

        Assert.Equal(FetchPlan.Reuse, WristKeys.Plan(last, T0));
        Assert.Equal(FetchPlan.Reuse, WristKeys.Plan(last, T0.AddSeconds(29)));
    }

    [Fact]
    public void ALaterAskGetsAFreshToken()
    {
        // The wrist asks again only when it has none, its own is nearly done, or Google refused it: never hand that one back.
        var last = new Handed(Raw, T0.AddMinutes(-3), T0.AddSeconds(-60));

        Assert.Equal(FetchPlan.ForgetThenFetch, WristKeys.Plan(last, T0));
    }

    [Fact]
    public void AFreshTokenGoesForThePhonesWholeWindow()
    {
        var answer = Assert.IsType<TokenHandoff>(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0), T0));

        Assert.Equal(KeyLimits.LongestHold, answer.Life);
        Assert.Equal("Bearer " + Raw, answer.Token.BearerHeader());
        Assert.Equal(TokenScope.DriveReadOnly, answer.Scope);
    }

    [Fact]
    public void ATokenHandedAgainGoesForWhatIsLeft()
    {
        var answer = Assert.IsType<TokenHandoff>(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0.AddMinutes(-10).AddMilliseconds(-700)), T0));

        Assert.Equal(TimeSpan.FromMinutes(35) - TimeSpan.FromSeconds(1), answer.Life);
    }

    [Fact]
    public void ATokenWithNoLifeLeftIsNotHanded()
    {
        var answer = Assert.IsType<TokenNone>(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0 - KeyLimits.LongestHold), T0));

        Assert.Equal(TokenRefusal.Failed, answer.Why);
    }

    [Fact]
    public void AClockThatStepsBackHandsNoMoreThanTheWindow()
    {
        var answer = Assert.IsType<TokenHandoff>(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0.AddMinutes(5)), T0));

        Assert.Equal(KeyLimits.LongestHold, answer.Life);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("not a token, it has spaces in it")]
    public void WhatIsNoTokensShapeIsNotHanded(string raw)
    {
        var answer = Assert.IsType<TokenNone>(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(raw, T0), T0));

        Assert.Equal(TokenRefusal.Failed, answer.Why);
    }

    [Fact]
    public void ASignInOnThePhoneIsSaid()
    {
        Assert.Equal(new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.SignIn), WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneSignIn(), T0));
        Assert.Equal(new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.Failed), WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneUnfetched(), T0));
    }

    [Fact]
    public void EveryAnswerIsOneTheCodecWrites()
    {
        foreach (var fetched in new PhoneFetch[] { new PhoneFetched(Raw, T0), new PhoneFetched(Raw, T0.AddMinutes(-44).AddSeconds(-59)), new PhoneSignIn(), new PhoneUnfetched() })
        {
            var answer = WristKeys.Answer(TokenScope.DriveReadOnly, fetched, T0);
            Assert.True(KeyCodec.Decode(WatchIdentity.GoogleKeysPath, KeyCodec.Encode(answer)).Accepted, fetched.GetType().Name);
        }
    }

    [Fact]
    public void TheOutcomeIsAWord()
    {
        Assert.Equal(KeyOutcome.Answered, WristKeys.Outcome(WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0), T0)));
        Assert.Equal(KeyOutcome.SignIn, WristKeys.Outcome(new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.SignIn)));
        Assert.Equal(KeyOutcome.Failed, WristKeys.Outcome(new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.Failed)));
    }

    [Fact]
    public void TheRawTokenNeverPrints()
    {
        Assert.DoesNotContain(Raw, new PhoneFetched(Raw, T0).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Raw, new Handed(Raw, T0, T0).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Raw, WristKeys.Answer(TokenScope.DriveReadOnly, new PhoneFetched(Raw, T0), T0).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWaitIsBoundedByTheTurn()
    {
        Assert.Equal(TimeSpan.FromSeconds(45), KeyReplies.TurnWait);
        Assert.Equal(TimeSpan.FromSeconds(15), KeyReplies.GateWait);
        Assert.Equal(TimeSpan.FromSeconds(20), KeyReplies.FetchWait);
        Assert.Equal(TimeSpan.FromSeconds(10), KeyReplies.ReplyWait);
        Assert.True(KeyReplies.GateWait + KeyReplies.FetchWait + KeyReplies.ReplyWait <= KeyReplies.TurnWait);
    }

    [Fact]
    public void AMissedAnswerIsCounted()
    {
        var replies = new KeyReplies();

        Assert.Equal(1, replies.Missed());
        Assert.Equal(2, replies.Missed());
        replies.Landed();
        Assert.Equal(1, replies.Missed());
    }
}
