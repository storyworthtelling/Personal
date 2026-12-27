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
        run.Opened(count);
        Assert.Equal(AppWord.Started, See(titles[0]));
    }

    [Fact]
    public void WhatWasPlayingBeforeIsNotTheStart()
    {
        run.Queue([Song(0, "Harbour Light")]);
        run.Want(0);
        run.Opened(1);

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

        Assert.Equal(AppWord.Strayed, See("Harbour Light", at: 1));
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
        run.Queue([Song(0, "One"), Song(1, "Two"), new("a-drive-file-id", "Three"), Song(3, "Four")]);
        run.Want(0);

        Assert.Equal(["One", "Two"], run.ToHand().Select(song => song.Title));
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
