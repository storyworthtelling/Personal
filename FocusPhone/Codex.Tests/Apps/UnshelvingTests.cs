using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Apps;

public class UnshelvingTests
{
    // The first read after the update: every book the owner had blocked was off the shelf, so it stays off.
    [Fact]
    public void TheFirstReadTakesEveryBlockedBookOffTheShelf()
    {
        var list = Unshelving.Seed(Unshelving.Empty, ["com.example.game", "com.google.android.youtube"]);

        Assert.True(list.Seeded);
        Assert.True(list.Hides("com.example.game"));
        Assert.True(list.Hides("com.google.android.youtube"));
    }

    [Fact]
    public void ASeededListIsNeverSeededAgain()
    {
        var put = Unshelving.Seed(Unshelving.Empty, ["com.example.game"]).PutBack("com.example.game");

        var again = Unshelving.Seed(put, ["com.example.game"]);

        Assert.False(again.Hides("com.example.game"));
    }

    [Fact]
    public void UnshelvingAndPuttingBackAreUndone()
    {
        var list = Unshelving.Seed(Unshelving.Empty, []);

        var off = list.Unshelve("com.example.notes");
        var back = off.PutBack("com.example.notes");

        Assert.True(off.Hides("com.example.notes"));
        Assert.False(back.Hides("com.example.notes"));
    }

    // Until Hardcover holds the suspend, a blocked app is also off the shelf whichever list says so.
    [Fact]
    public void TheShelfHidesWhatEitherListHolds()
    {
        var list = Unshelving.Seed(Unshelving.Empty, []).Unshelve("com.example.notes");

        var hidden = Unshelving.OffTheShelf(list, blocked: ["com.example.game"]);

        Assert.Equal(["com.example.game", "com.example.notes"], hidden.Order(StringComparer.Ordinal));
    }
}
