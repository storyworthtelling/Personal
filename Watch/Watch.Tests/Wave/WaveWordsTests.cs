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

    // ---- Now playing (P14 C3) ----

    [Fact]
    public void TheLoadingSentenceIsTheDesignBooks()
    {
        // WD §6: "Loading is a sentence that says what is happening ("Finding the song."), not a spinner."
        Assert.Equal("Finding the song.", WaveWords.Finding);
    }

    [Fact]
    public void NowPlayingsSentencesAreOneEach()
    {
        foreach (var sentence in new[] { WaveWords.Finding, WaveWords.NothingQueued, WaveWords.PhoneAway, WaveWords.NoHeadphones, WaveWords.CantPlay, WaveWords.PlaysOnPhone })
        {
            Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(sentence));
            Assert.EndsWith(".", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("'", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Score", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("Wave", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("please", sentence, StringComparison.OrdinalIgnoreCase);
        }
        string[] all = [WaveWords.Finding, WaveWords.NothingQueued, WaveWords.PhoneAway, WaveWords.NoHeadphones, WaveWords.CantPlay, WaveWords.PlaysOnPhone];
        Assert.Equal(all.Length, all.Distinct().Count());
    }

    [Fact]
    public void AnUntitledItemIsALabel()
    {
        Assert.Equal("Untitled", WaveWords.Untitled);
    }

    [Fact]
    public void AStartSaysWhyItCant()
    {
        Assert.Null(WaveWords.For(StartPlan.Here));
        Assert.Null(WaveWords.For(StartPlan.OnPhone));
        Assert.Equal(WaveWords.NeedsPhone, WaveWords.For(StartPlan.NeedsPhone));
        Assert.Equal(WaveWords.NoHeadphones, WaveWords.For(StartPlan.NoHeadphones));
    }

    [Fact]
    public void AMoveSaysWhyItCant()
    {
        Assert.Null(WaveWords.For(MoveVerdict.Move));
        Assert.Null(WaveWords.For(MoveVerdict.AlreadyThere));
        Assert.Null(WaveWords.For(MoveVerdict.Nothing));
        Assert.Equal(WaveWords.NeedsPhone, WaveWords.For(MoveVerdict.NeedsPhone));
        Assert.Equal(WaveWords.NoHeadphones, WaveWords.For(MoveVerdict.NoHeadphones));
        Assert.Equal(WaveWords.PlaysOnPhone, WaveWords.For(MoveVerdict.StaysOnPhone));
    }

    [Fact]
    public void NoServiceIsNamed()
    {
        // A73: a streamed track that stays on the phone says where it plays, never what carries it.
        Assert.Contains("phone", WaveWords.PlaysOnPhone, StringComparison.Ordinal);
        Assert.DoesNotContain("stream", WaveWords.PlaysOnPhone, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public void BrowsingsWordsAreLabels()
    {
        // P14 C4 (mock: Browse, Podcasts): labels, sentence case, no full stop, each fitting one line.
        foreach (var label in new[]
        {
            WaveWords.SearchByVoice, WaveWords.Playlists, WaveWords.Artists, WaveWords.Albums, WaveWords.Genres, WaveWords.Songs,
            WaveWords.UpNext, WaveWords.Podcasts, WaveWords.AllShows, WaveWords.UnknownArtist, WaveWords.UnknownAlbum,
            WaveWords.UnknownGenre, WaveWords.Heard, WaveWords.TapToUndo,
        })
        {
            Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(label));
            Assert.False(label.EndsWith('.'), label);
            Assert.True(char.IsUpper(label[0]), label);
            Assert.Equal(label[0] + label[1..].ToLowerInvariant(), label);
        }
    }

    [Fact]
    public void BrowsingsSentencesAreOneSentence()
    {
        foreach (var sentence in new[]
        {
            WaveWords.LibraryEmpty, WaveWords.OpeningLibrary, WaveWords.NothingFound, WaveWords.NothingUpNext, WaveWords.QueueFull,
            WaveWords.NoDictation, WaveWords.Removed("Low Tide"),
        })
        {
            Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(sentence));
            Assert.EndsWith(".", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("'", sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("!", sentence, StringComparison.Ordinal);
        }
        Assert.Equal("What to play?", WaveWords.WhatToPlay);
    }

    [Fact]
    public void ARefusedEditSaysWhy()
    {
        Assert.Null(WaveWords.For(QueueRefusal.None));
        Assert.Equal(WaveWords.QueueFull, WaveWords.For(QueueRefusal.Full));
        Assert.Equal(WaveWords.CantPlay, WaveWords.For(QueueRefusal.WrongKind));
    }

    [Fact]
    public void TimeLeftIsSaidInMinutes()
    {
        Assert.Equal("38 min left", WaveWords.Left(TimeSpan.FromMinutes(38)));
        Assert.Equal("1 hr 4 min left", WaveWords.Left(TimeSpan.FromMinutes(64)));
    }

    [Fact]
    public void TheLandingPageLeadsToTheLibrary() => Assert.Equal("Library", WaveWords.Library);
}
