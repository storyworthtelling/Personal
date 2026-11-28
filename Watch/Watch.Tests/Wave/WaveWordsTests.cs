using Watch.Domain.Keys;
using Watch.Domain.Kit;
using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Wave's fixed words (WD §6, A37): the quiet line's three are the mockups' own, and every sentence the wrist says about a
/// token or the sign-in check is one short sentence, no exclamation, no app named, with the typographer's apostrophe.
/// </summary>
public class WaveWordsTests
{
    [Fact]
    public void TheLineIsTheMockupsWords()
    {
        Assert.Equal("Play on phone", WaveWords.PlayOnPhone);
        Assert.Equal("Playing on phone", WaveWords.PlayingOnPhone);
        Assert.Equal("Needs your phone nearby", WaveWords.NeedsPhone);
        Assert.Equal(WaveWords.PlayOnPhone, WaveWords.For(WaveLine.PlayOnPhone));
        Assert.Equal(WaveWords.PlayingOnPhone, WaveWords.For(WaveLine.PlayingOnPhone));
        Assert.Equal(WaveWords.NeedsPhone, WaveWords.For(WaveLine.NeedsPhone));
        Assert.Null(WaveWords.For(WaveLine.None));
    }

    [Fact]
    public void EveryTroubleIsSaidPlainly()
    {
        Assert.Null(WaveWords.For(TokenTrouble.None));
        foreach (var trouble in Enum.GetValues<TokenTrouble>().Where(trouble => trouble != TokenTrouble.None))
        {
            var sentence = WaveWords.For(trouble);
            Assert.False(string.IsNullOrWhiteSpace(sentence), trouble.ToString());
            Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(sentence!));
            Assert.EndsWith(".", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("'", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Score", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Wave", sentence, StringComparison.Ordinal);
        }
        Assert.Equal(Enum.GetValues<TokenTrouble>().Length - 1,
            Enum.GetValues<TokenTrouble>().Where(trouble => trouble != TokenTrouble.None).Select(WaveWords.For).Distinct().Count());
    }

    [Fact]
    public void TheWatchsOwnConsentIsAskedOnTheWatch()
    {
        Assert.Contains("watch", WaveWords.For(TokenTrouble.ConsentOnWatch), StringComparison.Ordinal);
        Assert.Contains("phone", WaveWords.For(TokenTrouble.SignInOnPhone), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryProbeSentenceIsOneSentence()
    {
        foreach (var step in Enum.GetValues<ProbeStep>())
        {
            foreach (var outcome in Enum.GetValues<ProbeOutcome>())
            {
                var sentence = WaveWords.Probe(step, outcome, 2);
                Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(sentence));
                Assert.DoesNotContain("'", sentence, StringComparison.Ordinal);
                if (step != ProbeStep.Verdict)
                {
                    Assert.DoesNotContain("Wave", sentence, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public void TheProbeCountsThroughTheSuitesWords()
    {
        Assert.Equal("This watch shows 1 Google account.", WaveWords.Probe(ProbeStep.Accounts, ProbeOutcome.Found, 1));
        Assert.Equal("This watch shows 3 Google accounts.", WaveWords.Probe(ProbeStep.Accounts, ProbeOutcome.Found, 3));
    }

    [Fact]
    public void ThePhonesStepAndTheVerdictAreSaid()
    {
        Assert.Equal("Your phone handed over a token.", WaveWords.Probe(ProbeStep.Phone, ProbeOutcome.Issued));
        Assert.Equal("Your phone needs you to sign in again.", WaveWords.Probe(ProbeStep.Phone, ProbeOutcome.SignIn));
        Assert.Equal("No phone with your music is in reach.", WaveWords.Probe(ProbeStep.Phone, ProbeOutcome.NoPhone));
        Assert.Equal("Your phone didn’t answer.", WaveWords.Probe(ProbeStep.Phone, ProbeOutcome.NoAnswer));
        Assert.Equal("Wave would use this watch’s own token.", WaveWords.Probe(ProbeStep.Verdict, ProbeOutcome.FromWatch));
        Assert.Equal("Wave would use the token from your phone.", WaveWords.Probe(ProbeStep.Verdict, ProbeOutcome.FromPhone));
        Assert.Equal("Wave would have no token.", WaveWords.Probe(ProbeStep.Verdict, ProbeOutcome.Neither));
    }

    [Fact]
    public void TheCheckSaysItsOwnWords()
    {
        Assert.Equal("Sign-in check", WaveWords.CheckHeading);
        Assert.Equal("The check stopped before it finished.", WaveWords.CheckStopped);
        Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(WaveWords.CheckStopped));
    }
}
