using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>P14 D2: the kept sessions, as one small file in the app's no-backup folder, and the book's rules over them.</summary>
public sealed class KeptSessionsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "beat-kept-" + Guid.NewGuid().ToString("N"));

    private static readonly string StrengthId = BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Strength);

    private static KeptSession Kept(string id, DateOnly day, bool written = false) =>
        new(day, Morning, written, Session(id, StrengthId, Morning, 30, Heart(100, 120)));

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheFileRoundTrips()
    {
        Directory.CreateDirectory(folder);
        var store = new FileBeatSessions(Path.Combine(folder, "beat-sessions.json"));
        IReadOnlyList<KeptSession> sessions = [Kept("beat-1", Day, written: true), Kept("beat-2", Day.AddDays(1))];

        Assert.IsType<KeptSessionsRead.NothingYet>(store.Load());
        store.Save(sessions);

        var held = Assert.IsType<KeptSessionsRead.Held>(store.Load());
        Assert.Equal(sessions, held.Sessions);
    }

    [Fact]
    public void ADamagedFileIsUnreadableAndSetAsideBeforeAWrite()
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "beat-sessions.json");
        File.WriteAllText(path, "{ not json");
        var store = new FileBeatSessions(path);

        Assert.IsType<KeptSessionsRead.Unreadable>(store.Load());
        store.Save([Kept("beat-1", Day)]);

        Assert.IsType<KeptSessionsRead.Held>(store.Load());
        Assert.Contains(Directory.GetFiles(folder), file => file != path);
    }

    [Theory]
    [InlineData("{\"version\":2,\"sessions\":[]}")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"sessions\":[{\"day\":\"2026-03-11\",\"keptAt\":0,\"healthConnect\":false,\"message\":\"{}\"}]}")]
    [InlineData("[]")]
    public void WhatIsNotTheRecordIsUnreadable(string text)
    {
        Assert.IsType<KeptSessionsRead.Unreadable>(KeptSessionsCodec.Decode(text));
    }

    [Fact]
    public void KeepingAddsOnceAndSaysSo()
    {
        var first = BeatSessionBook.Keep([], Kept("beat-1", Day).Session, Day, Morning);
        var second = BeatSessionBook.Keep(first.Held, Kept("beat-1", Day).Session, Day, Morning);

        Assert.False(first.AlreadyKept);
        Assert.True(second.AlreadyKept);
        Assert.Single(second.Held);
    }

    [Fact]
    public void OldSessionsGoAfterTheRetention()
    {
        var old = Kept("beat-old", Day.AddDays(-BeatSessionBook.RetainDays - 1), written: true);
        var recent = Kept("beat-new", Day.AddDays(-BeatSessionBook.RetainDays), written: true);

        var kept = BeatSessionBook.Keep([old, recent], Kept("beat-1", Day).Session, Day, Morning);

        Assert.Equal(["beat-new", "beat-1"], kept.Held.Select(item => item.Session.Id));
        Assert.Equal(120, BeatSessionBook.RetainDays);
    }

    [Fact]
    public void WaitingIsTheNewestUnwrittenFirstAndCapped()
    {
        IReadOnlyList<KeptSession> held = [.. Enumerable.Range(1, 8).Select(index => Kept($"beat-{index}", Day.AddDays(index - 8), written: index == 8))];

        var waiting = BeatSessionBook.Waiting(held);

        Assert.Equal(["beat-7", "beat-6", "beat-5", "beat-4", "beat-3"], waiting.Select(item => item.Session.Id));
        Assert.Equal(5, BeatSessionBook.HealthBatch);
    }

    [Fact]
    public void WrittenMarksOnlyThoseNamed()
    {
        IReadOnlyList<KeptSession> held = [Kept("beat-1", Day), Kept("beat-2", Day)];

        var marked = BeatSessionBook.Written(held, ["beat-2"]);

        Assert.Equal([false, true], marked.Select(item => item.InHealthConnect));
    }
}
