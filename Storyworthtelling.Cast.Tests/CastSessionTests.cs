namespace Storyworthtelling.Cast.Tests;

/// <summary>Playing on a speaker, against a made-up one on this machine.</summary>
public sealed class CastSessionTests : IDisposable
{
    private readonly FakeSpeaker speaker = new();

    public void Dispose() => speaker.Dispose();

    private static CastSong Song(int n, double from = 0, double? length = null) => new(
        $"http://192.0.2.1:5000/{n}", $"Song {n}", "Wren Abbott", "Lighthouse Hours", null, TimeSpan.FromSeconds(from),
        length is { } seconds ? TimeSpan.FromSeconds(seconds) : null);

    private static async Task UntilAsync(Func<bool> so)
    {
        for (var left = 200; !so(); left--)
        {
            Assert.True(left > 0, "It never happened.");
            await Task.Delay(25);
        }
    }

    [Fact]
    public async Task SongsGoUpInOrderFromTheSecondAskedFor()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1), Song(2)], TimeSpan.FromSeconds(42));

        var asked = await speaker.AskedAsync("QUEUE_LOAD");
        Assert.Equal(CastSession.PlayerApp, speaker.App);
        Assert.Equal(42, (double)asked["items"]![0]!["startTime"]!);
        Assert.Equal(0, (double)asked["items"]![1]!["startTime"]!);
        Assert.Equal("Song 2", (string?)asked["items"]![1]!["media"]!["metadata"]!["title"]);
        Assert.Equal(CastState.Playing, session.Status.State);
        Assert.EndsWith("/1", session.Status.Address);
        Assert.Contains("app-1", speaker.Greeted); // or it would have been passed over in silence
    }

    [Fact]
    public async Task AskingHowItIsTouchesNothing()
    {
        Assert.InRange(await CastSession.AnswersInAsync(speaker.OpenAsync, CancellationToken.None), TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Null(speaker.App);
        Assert.Equal(1, speaker.Lines);
    }

    [Fact]
    public async Task PartOfAFileStartsAndEndsWhereItShould()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1, from: 100, length: 60)], TimeSpan.FromSeconds(10));

        var item = (await speaker.AskedAsync("QUEUE_LOAD"))["items"]![0]!;
        Assert.Equal(110, (double)item["startTime"]!);
        Assert.Equal(50, (double)item["playbackDuration"]!);
    }

    [Fact]
    public async Task ASecondLoadDoesntOpenThePlayerAgain()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        await session.PlayAsync([Song(2)], TimeSpan.Zero);

        Assert.DoesNotContain("app-2", speaker.Greeted);
        Assert.Equal("http://192.0.2.1:5000/2", speaker.Queue.Single().Address);
    }

    [Fact]
    public async Task ARefusedSongIsSaidToBe()
    {
        speaker.Refuses = true;
        await using var session = await speaker.ConnectAsync();

        var no = await Assert.ThrowsAsync<CastRefusedException>(() => session.PlayAsync([Song(1)], TimeSpan.Zero));
        Assert.Equal("LOAD_FAILED", no.Word);
    }

    [Fact]
    public async Task WhatComesNextChangesUnderTheSongPlaying()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1), Song(2), Song(3)], TimeSpan.Zero);
        speaker.Current = 1;
        await session.FollowWithAsync([Song(7), Song(8)]);

        Assert.Equal(["2", "7", "8"], speaker.Queue.Select(item => item.Address[^1..]));
        Assert.Equal(0, speaker.Current);
    }

    [Fact]
    public async Task ThePlaceIsWorkedOnBetweenWhatTheSpeakerSays()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1)], TimeSpan.FromSeconds(30));

        var said = session.Status;
        Assert.Equal(TimeSpan.FromSeconds(34), said.PositionAt(said.At.AddSeconds(4)));
        Assert.Equal(said.Duration, said.PositionAt(said.At.AddHours(1)));
        Assert.Equal(said.Position, (said with { State = CastState.Paused }).PositionAt(said.At.AddSeconds(4)));
    }

    [Fact]
    public async Task APodcastsSpeedIsAskedForWithEachEpisode()
    {
        await using var session = await speaker.ConnectAsync();
        session.SetRate(1.4);
        await session.PlayAsync([Song(1), Song(2)], TimeSpan.Zero);
        Assert.Equal(1.4, (double)(await speaker.AskedAsync("SET_PLAYBACK_RATE"))["playbackRate"]!);

        await speaker.SayStatusAsync("PLAYING", 10, rate: 1.4);
        speaker.Current = 1;
        await speaker.SayStatusAsync("PLAYING", 0);
        Assert.Equal(1.4, (double)(await speaker.AskedAsync("SET_PLAYBACK_RATE"))["playbackRate"]!);
    }

    [Fact]
    public async Task VolumeGoesBothWays()
    {
        await using var session = await speaker.ConnectAsync();
        Assert.Equal(0.4, session.Volume);
        session.SetVolume(0.7);
        await UntilAsync(() => speaker.Level == 0.7);

        speaker.Level = 0.2; // somebody asked the speaker itself
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        Assert.Equal(0.2, session.Volume);
    }

    [Fact]
    public async Task AGroupSaysWhoIsInIt()
    {
        await using var session = await speaker.ConnectAsync();

        Assert.Equal(
            [new GroupMember("ab12", "Kitchen", 0.5), new GroupMember("cd34", "Office", 0.25)],
            await session.MembersAsync(CancellationToken.None));
    }

    [Fact]
    public async Task SomebodyElsePuttingSomethingOnEndsIt()
    {
        await using var session = await speaker.ConnectAsync();
        var ends = new List<SessionEnd>();
        session.Ended += ends.Add;
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        await speaker.TakeAsync();

        await UntilAsync(() => ends.Count > 0);
        Assert.Equal([SessionEnd.Taken], ends);
    }

    [Fact]
    public async Task WhatWasOnBeforeIsNoneOfOurs()
    {
        await speaker.ConnectAsync(); // a line of its own, for the speaker to say it on
        await speaker.TakeAsync();
        await using var session = await speaker.ConnectAsync();
        var ended = false;
        session.Ended += _ => ended = true;
        await session.PlayAsync([Song(1)], TimeSpan.Zero);

        Assert.Equal(CastSession.PlayerApp, speaker.App);
        Assert.False(ended);
    }

    [Fact]
    public async Task ABlinkOfTheWiFiIsPickedUpAgain()
    {
        await using var session = await speaker.ConnectAsync();
        var ended = false;
        session.Ended += _ => ended = true;
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        var lines = speaker.Lines;
        speaker.HangUp();

        await UntilAsync(() => speaker.Lines > lines);
        await UntilAsync(() => session.Status.Position == TimeSpan.FromSeconds(5));
        Assert.False(ended);
        session.Pause();
        await speaker.AskedAsync("PAUSE");
    }

    [Fact]
    public async Task LeavingClosesThePlayerAndSaysNothing()
    {
        var session = await speaker.ConnectAsync();
        var ended = false;
        session.Ended += _ => ended = true;
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        await session.LeaveAsync(CancellationToken.None);

        Assert.Null(speaker.App);
        Assert.False(ended);
    }

    [Fact]
    public async Task YouTubesPlayerIsOpenedAndSaysWhichScreenItIs()
    {
        await using var session = await speaker.ConnectAsync();
        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        Assert.False(session.ShowsYouTube);

        Assert.Equal(new("screen-2", Music: true), await session.OpenYouTubeAsync(CancellationToken.None));
        Assert.Equal(CastSession.YouTubeMusicApp, speaker.App);
        Assert.True(session.ShowsYouTube);
        Assert.Equal(new("screen-2", Music: true), await session.OpenYouTubeAsync(CancellationToken.None)); // the same one, open already

        await session.PlayAsync([Song(1)], TimeSpan.Zero);
        Assert.Equal(CastSession.PlayerApp, speaker.App);
        Assert.Equal(new("screen-4", Music: true), await session.OpenYouTubeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WithoutYouTubeMusicYouTubeItselfIsOpened()
    {
        speaker.Lacks = CastSession.YouTubeMusicApp;
        await using var session = await speaker.ConnectAsync();

        Assert.Equal(new("screen-1", Music: false), await session.OpenYouTubeAsync(CancellationToken.None));
        Assert.Equal(CastSession.YouTubeApp, speaker.App);
    }
}
