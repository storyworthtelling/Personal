using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>What YouTube Music's app lists for another app, all of it invented.</summary>
public class AppShelfTests
{
    private static AppShelfItem List(string id, string title) => new(id, title, true, false);

    private static AppShelfItem Song(string id) => new(id, "Harbour Light", false, true);

    private static Task<AppShelf> Walk(Dictionary<string, AppShelfItem[]> app, CancellationToken stop = default) =>
        AppShelf.WalkAsync("root", id => Task.FromResult<IReadOnlyList<AppShelfItem>?>(app.GetValueOrDefault(id)), stop);

    [Fact]
    public async Task EveryListIsOpenedOnceAndEverySongCountedOnce()
    {
        var shelf = await Walk(new()
        {
            ["root"] = [List("library", "Library"), List("home", "Home"), List("gone", "Gone")],
            ["library"] = [List("rain", "Rain"), List("library", "Library"), Song("song/aaaaaaaaaaa")],
            ["home"] = [Song("song/aaaaaaaaaaa"), Song("7")],
            ["rain"] = [Song("bbbbbbbbbbb")],
        });

        Assert.Equal((4, 3, 2, 2, 1, false), (shelf.Lists, shelf.Songs, shelf.WithVideoId, shelf.Largest, shelf.Silent, shelf.Cut));
        Assert.Equal("YouTube Music let Score in. It listed 3 songs in 4 lists, under Library, Home, Gone.", shelf.Words());
        Assert.Equal("YOUTUBE LIBRARY TEST let in: 3 at the top, 4 lists, 3 songs, 2 with a video id, largest list 2, 1 unanswered", shelf.Log());
    }

    [Fact]
    public async Task AnAppWithNoEndOfListsIsStoppedAndThePageSaysSo()
    {
        var made = 0;
        var shelf = await AppShelf.WalkAsync("root", _ => Task.FromResult<IReadOnlyList<AppShelfItem>?>(
            [.. Enumerable.Range(0, 20).Select(_ => List($"list-{made++}", "More")), Song($"song-{made}")]), CancellationToken.None);

        Assert.True(shelf.Cut);
        Assert.Equal(150, shelf.Lists);
        Assert.EndsWith("There was more than Score looked at.", shelf.Words());
    }

    [Fact]
    public async Task AnEmptyAnswerIsSaidPlainly()
    {
        Assert.Equal("YouTube Music let Score in, but listed nothing.", (await Walk(new() { ["root"] = [] })).Words());
        Assert.Equal("YouTube Music let Score in and listed Home, but no songs.",
            (await Walk(new() { ["root"] = [List("home", "Home")], ["home"] = [] })).Words());
    }

    [Fact]
    public async Task RunningOutOfTimeKeepsWhatWasFound()
    {
        using var stop = new CancellationTokenSource();
        var shelf = await AppShelf.WalkAsync("root", _ =>
        {
            stop.Cancel();
            return Task.FromResult<IReadOnlyList<AppShelfItem>?>([Song("aaaaaaaaaaa"), List("more", "More")]);
        }, stop.Token);

        Assert.Equal((1, true), (shelf.Songs, shelf.Cut));
    }
}
