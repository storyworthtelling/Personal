using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Following YouTube Music's app from nothing but the title and position it shows.</summary>
public class YouTubeMusicRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 9, 0, 0, TimeSpan.Zero);

    private readonly YouTubeMusicRun run = new();

    private static StreamSong Song(int n, string title) => new($"video-{n:00000}", title);

    private AppWord See(string? title, double at = 1, bool sounding = true, bool wanted = true, double later = 0) =>
        run.Observe(title is null ? null : new(title, sounding, at, 200), wanted, Now.AddSeconds(later));

    private void Open(int count, params string[] titles)
    {
        run.Queue([.. titles.Select((title, n) => Song(n, title))]);
        run.Want(0);
        Assert.Equal(AppStep.Open, run.Next(Now));
        run.Opened(count, Now, showing: null);
        Assert.Equal(AppWord.Started, See(titles[0]));
    }

    [Fact]
    public void WhatWasPlayingBeforeIsNotTheStart()
    {
        run.Queue([Song(0, "Harbour Light")]);
        run.Want(0);
        run.Opened(1, Now, "Something Else");

        Assert.Equal(AppWord.Nothing, See("Something Else"));
        Assert.Equal(AppWord.Nothing, See(null));
        Assert.Equal(AppWord.Nudge, See("Harbour Light", at: 0, sounding: false));
        Assert.Equal(AppWord.Started, See("Mara Lind - Harbour Light (Official Video)"));
    }

    [Fact]
    public void TheAppGoesThroughTheListByItself()
    {
        Open(3, "Harbour Light", "Harbour", "Low Tide");

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 199));
        Assert.Equal(AppWord.Moved, See("Harbour"));
        Assert.Equal(1, run.Wanted);
        Assert.Equal(AppWord.Moved, See("Low Tide"));
        Assert.Equal(AppWord.Finished, See("Low Tide", at: 199, sounding: false));
    }

    [Fact]
    public void AQuietMomentBetweenSongsIsntThePersonPausing()
    {
        Open(2, "Harbour Light", "Low Tide");

        Assert.Equal(AppWord.Between, See("Harbour Light", at: 199, sounding: false));
        Assert.Equal(AppWord.Between, See(null, later: 2));
        Assert.Equal(AppWord.Moved, See("Low Tide", later: 3));

        Open(2, "Harbour Light", "Low Tide");
        See("Harbour Light", at: 199, sounding: false);
        Assert.Equal(AppWord.Finished, See("Harbour Light", at: 199, sounding: false, later: 5));
    }

    [Fact]
    public void TheAppsOwnBackButtonIsFollowed()
    {
        Open(2, "Harbour Light", "Low Tide");
        See("Low Tide");

        Assert.Equal(AppWord.Moved, See("Harbour Light"));
        Assert.Equal(0, run.Wanted);
    }

    [Fact]
    public void SomethingUnaskedAfterTheLastSongIsStopped()
    {
        Open(1, "Harbour Light", "Low Tide");
        See("Harbour Light", at: 198);

        Assert.Equal(AppWord.Strayed, See("A Radio Song"));
    }

    [Fact]
    public void RepeatInTheAppIsAnEnd()
    {
        Open(1, "Harbour Light");
        See("Harbour Light", at: 198);

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 1, later: 1));
        Assert.Equal(AppWord.Strayed, See("Harbour Light", at: 4, later: 4));
    }

    // The app says its place and its title apart, in either order, so for a moment one is the old song's and one the new's.
    [Fact]
    public void ThePlaceTurningBeforeTheTitleIsNotARepeat()
    {
        Open(2, "Harbour Light", "Low Tide");
        See("Harbour Light", at: 199);

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 0, later: 1));
        Assert.Equal(AppWord.Moved, See("Low Tide", at: 1, later: 2));
        Assert.Equal(AppWord.Nothing, See("Low Tide", at: 5, later: 6));
    }

    [Fact]
    public void TheTitleTurningBeforeThePlaceIsNotAnEnd()
    {
        Open(2, "Harbour Light", "Low Tide");
        See("Harbour Light", at: 198);

        Assert.Equal(AppWord.Moved, See("Low Tide", at: 199, later: 1));
        Assert.Equal(AppWord.Nothing, See("Low Tide", at: 199, sounding: false, later: 2));
        Assert.Equal(AppWord.Nothing, See("Low Tide", at: 1, later: 3));
        Assert.Equal(AppWord.Nothing, See("Low Tide", at: 5, later: 7));
        See("Low Tide", at: 199, later: 200);
        Assert.Equal(AppWord.Finished, See("Low Tide", at: 199, sounding: false, later: 201));
    }

    [Fact]
    public void GoingBackToTheStartNearTheEndIsNotARepeat()
    {
        Open(1, "Harbour Light");
        See("Harbour Light", at: 198);
        run.Sought();

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 1, later: 1));
        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 6, later: 6));
    }

    [Fact]
    public void ASongTheAppCantPlayIsSteppedOver()
    {
        Open(4, "Harbour Light", "Low Tide", "Sol", "Ember");
        See("Harbour Light", at: 199);

        Assert.Equal(AppWord.Moved, See("Sol", later: 1));
        Assert.Equal(2, run.Wanted);
    }

    [Fact]
    public void TheNextSongUnderAnotherNameIsStillTheNextSong()
    {
        Open(3, "Harbour Light", "Low Tide", "Sol");
        See("Harbour Light", at: 199);

        Assert.Equal(AppWord.Moved, See("Marée basse", later: 1));
        Assert.Equal(1, run.Wanted);
        Assert.Equal(AppWord.Nothing, See("Marée basse", at: 9, later: 9));
        Assert.Equal(AppWord.Moved, See("Sol", later: 200));
    }

    // Looks come late with the screen off, so the last one is carried forward.
    [Fact]
    public void AnEndMissedBetweenLooksIsStillAnEnd()
    {
        Open(2, "Harbour Light", "Low Tide");
        See("Harbour Light", at: 150);

        Assert.Equal(AppWord.Moved, See("Marée basse", at: 10, later: 60));
    }

    [Fact]
    public void ALinkAnOpenAppIgnoredIsSentOnceMoreForTheSongAlone()
    {
        run.Queue([Song(0, "Harbour Light"), Song(1, "Low Tide")]);
        run.Want(0);
        run.Opened(2, Now, "Something Else");

        Assert.Equal(AppWord.Nothing, See("Something Else", at: 60, later: 9));
        Assert.Equal(AppWord.Reopen, See("Something Else", at: 61, later: 10));
        Assert.Equal(["Harbour Light"], run.ToHand().Select(song => song.Title));

        run.Opened(1, Now.AddSeconds(10), "Something Else");
        Assert.Equal(AppWord.Nothing, See("Something Else", at: 90, later: 25));
        Assert.Equal(AppWord.Started, See("Harbour Light", later: 26));
    }

    [Fact]
    public void ASongTheAppNamesItsOwnWayIsHeard()
    {
        run.Queue([Song(0, "Harbour Light")]);
        run.Want(0);
        run.Opened(1, Now, "Something Else");

        Assert.Equal(AppWord.Nothing, See("Lumière du port", at: 1, later: 2));
        Assert.Equal(AppWord.Started, See("Lumière du port", at: 5, later: 6));
        Assert.Equal(AppWord.Nothing, See("Lumière du port", at: 7, later: 8));
    }

    [Fact]
    public void TheSameSongAlreadyPlayingWaitsForTheLinkToLand()
    {
        run.Queue([Song(0, "Harbour Light")]);
        run.Want(0);
        run.Opened(1, Now, "Harbour Light");

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 60, later: 1));
        Assert.Equal(AppWord.Started, See("Harbour Light", at: 0, later: 2));

        run.Want(0);
        run.Opened(1, Now, "Harbour Light");
        Assert.Equal(AppWord.Started, See("Harbour Light", at: 64, later: 4)); // the app just went on with it
    }

    [Fact]
    public void ASongStillLoadingIsntToldToPlay()
    {
        run.Queue([Song(0, "Harbour Light")]);
        run.Want(0);
        run.Opened(1, Now, null);

        Assert.Equal(AppWord.Nothing, run.Observe(new("Harbour Light", false, 0, 200, Loading: true), true, Now));
    }

    [Fact]
    public void ThePersonsOwnMusicIsLeftAlone()
    {
        Open(1, "Harbour Light");
        See("Harbour Light", at: 40);

        Assert.Equal(AppWord.TakenOver, See("Their Own Choice"));

        Open(1, "Harbour Light");
        See("Harbour Light", at: 198, sounding: false, wanted: false);
        Assert.Equal(AppWord.TakenOver, See("Their Own Choice", wanted: false));
    }

    [Fact]
    public void ANextTapUsesTheAppsButtonAndFallsBackToTheLink()
    {
        Open(3, "Harbour Light", "Low Tide", "Sol");

        run.Want(1);
        Assert.Equal(AppStep.SkipNext, run.Next(Now));
        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 41, later: 1));
        Assert.Equal(AppWord.Reopen, See("Harbour Light", at: 46, later: 6));
        Assert.Equal(AppStep.Open, run.Next(Now));
    }

    [Fact]
    public void ASongTheAppWasntHandedIsOpened()
    {
        Open(1, "Harbour Light", "Low Tide");
        run.Want(1);
        Assert.Equal(AppStep.Open, run.Next(Now));

        Open(3, "Harbour Light", "Low Tide", "Sol");
        run.Want(2);
        Assert.Equal(AppStep.Open, run.Next(Now));
    }

    [Fact]
    public void OnlySongsOfItsOwnAreHanded()
    {
        run.Queue([Song(0, "One"), Song(1, "Two"), File("Three"), Song(3, "Four")]);
        run.Want(0);

        Assert.Equal(["One", "Two", "Four"], run.ToHand().Select(song => song.Title));
        run.Want(2);
        Assert.Empty(run.ToHand());
    }

    private static StreamSong File(string title) => new(string.Empty, title);

    // YouTube, file, YouTube, YouTube, file: the owner's playlist.
    private void OpenMixed()
    {
        run.Queue([Song(0, "Harbour Light"), File("Ember"), Song(2, "Low Tide"), Song(3, "Sol"), File("Rook")]);
        run.Want(0);
        run.Opened(3, Now, null);
        Assert.Equal(AppWord.Started, See("Harbour Light"));
    }

    [Fact]
    public void TheAppStopsForAFileAndGoesOnAfterItWithNoLink()
    {
        OpenMixed();

        Assert.Equal(TimeSpan.FromSeconds(9.7), run.UntilItStops(new("Harbour Light", true, 190, 200)));
        run.Stopped();

        run.Want(2); // the file has played
        Assert.Equal(AppStep.Resume, run.StepTo(2));
        Assert.Equal(AppStep.Resume, run.Next(Now.AddSeconds(400)));
        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 199.8, later: 400.2));
        Assert.Equal(AppWord.Started, See("Low Tide", at: 0.2, later: 401));

        Assert.Null(run.UntilItStops(new("Low Tide", true, 190, 200))); // the next is the app's own too
        Assert.Equal(AppWord.Moved, See("Sol", later: 600));
        Assert.Equal(3, run.Wanted);
        Assert.NotNull(run.UntilItStops(new("Sol", true, 190, 200)));
    }

    [Fact]
    public void AnAppThatWontGoOnIsSentItsLink()
    {
        OpenMixed();
        run.Stopped();
        run.Want(2);
        run.Next(Now);

        Assert.Equal(AppWord.Nothing, See("Harbour Light", at: 199.8, sounding: false, later: 1));
        Assert.Equal(AppWord.Reopen, See("Harbour Light", at: 199.8, sounding: false, later: 5));
    }

    [Fact]
    public void AnAppThatRanPastAFileWaitsAtTheSongItReached()
    {
        OpenMixed();
        See("Harbour Light", at: 199, later: 198);

        Assert.Equal(AppWord.Overran, See("Low Tide", at: 0.1, later: 200));
        Assert.Equal(0, run.Wanted);
        Assert.False(run.Started);

        run.Want(2);
        Assert.Equal(AppStep.Restart, run.Next(Now));
    }

    [Fact]
    public void ASongBroughtAheadOfTimeOnlyHasToPlay()
    {
        run.Queue([File("Ember"), Song(1, "Harbour Light")]);
        run.Want(1);
        run.Opened(1, Now, null);
        See("Harbour Light");
        run.Waits();

        Assert.Equal(AppStep.Restart, run.StepTo(1));
        run.Want(1);
        Assert.Equal(AppWord.Started, See("Harbour Light", later: 200));
    }

    [Fact]
    public void TheLastSongStopsBeforeTheAppPicksAnother()
    {
        Open(1, "Harbour Light");
        Assert.NotNull(run.UntilItStops(new("Harbour Light", true, 190, 200)));
        Assert.Null(run.UntilItStops(new("Harbour Light", true, 190, null)));
    }

    [Fact]
    public void AnEditKeepsWhatTheAppHolds()
    {
        Open(3, "Harbour Light", "Low Tide", "Sol");

        // A file is put in next: the app stops for it, and goes on to the song it holds after.
        run.Edit([Song(0, "Harbour Light"), File("Ember"), Song(1, "Low Tide"), Song(2, "Sol")], PlaceShift.Adding(1, 1));
        Assert.NotNull(run.UntilItStops(new("Harbour Light", true, 190, 200)));
        run.Stopped();
        Assert.Equal(AppStep.Resume, run.StepTo(2));

        // Its next song is taken out of the queue, so it can't just go on.
        run.Edit([Song(0, "Harbour Light"), File("Ember"), Song(2, "Sol")], PlaceShift.Removing(2, 3));
        Assert.Equal(AppStep.Open, run.StepTo(2));
    }

    [Fact]
    public void TheAddressesAreYouTubesOwn()
    {
        Assert.Equal("https://music.youtube.com/watch?v=video-00001&list=TLab_1", YouTubeMusicLinks.Watch("video-00001", "TLab_1"));
        Assert.Equal("https://www.youtube.com/watch_videos?video_ids=a,b", YouTubeMusicLinks.MakeAList(["a", "b"]));
        Assert.Equal("TLab_1", YouTubeMusicLinks.ListIn("https://www.youtube.com/watch?v=x&list=TLab_1&index=1"));
        Assert.Null(YouTubeMusicLinks.ListIn("https://consent.youtube.com/"));
    }
}
