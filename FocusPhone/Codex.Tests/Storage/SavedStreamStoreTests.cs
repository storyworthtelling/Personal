using Codex.Domain.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Storage;

public sealed class SavedStreamStoreTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly SavedStreamStore store;

    public SavedStreamStoreTests()
    {
        connection.Open();
        store = new SavedStreamStore(connection);
    }

    public void Dispose() => connection.Dispose();

    private static Track Song(string id) => new(id, "Harbour Light", "Mara Lind", "Low Tide", "Mara Lind", 3, 1, "Folk",
        TimeSpan.FromSeconds(214), "/art/1.art", 96, TrackAvailability.Streaming);

    [Fact]
    public void SongsComeBackWholeInTheOrderSavedAndApartByService()
    {
        Assert.Equal(["b", "a"], store.AddAll("one", [Song("b"), Song("a"), Song("b")]));
        Assert.Empty(store.AddAll("one", [Song("a")]));
        store.AddAll("two", [Song("a")]);

        Assert.Equal([Song("b"), Song("a")], store.Load("one"));
        store.Remove("one", ["a", "nobody"]);
        Assert.False(store.Contains("one", "a"));
        Assert.True(store.Contains("two", "a"));
    }

    [Fact]
    public void ACoverAndBeingCarriedChangeNothingElse()
    {
        store.AddAll("one", [Song("a"), Song("b")]);
        store.SetArt("one", ["a"], "/art/2.art");
        store.SetAvailability("one", [("a", TrackAvailability.Unavailable)]);

        Assert.Equal([Song("a") with { ArtRef = "/art/2.art", Availability = TrackAvailability.Unavailable }, Song("b")], store.Load("one"));
    }

    [Fact]
    public void TheOldListIsMovedInOnceSoARemovedSongStaysRemoved()
    {
        store.MoveIn("one", () => [Song("a"), Song("b")]);
        store.Remove("one", ["a"]);
        store.MoveIn("one", () => throw new InvalidOperationException("asked twice"));

        Assert.Equal("b", Assert.Single(store.Load("one")).Id);
    }

    [Fact]
    public void AMoveThatFailsIsDoneAgain()
    {
        Assert.Throws<InvalidOperationException>(() => store.MoveIn("one", () => throw new InvalidOperationException("x")));
        store.MoveIn("one", () => [Song("a")]);

        Assert.Single(store.Load("one"));
    }
}
