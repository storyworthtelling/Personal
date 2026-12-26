using Constitution.Domain.Groceries;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Infrastructure.Household;
using Constitution.Tests.HouseholdHead;

namespace Constitution.Tests.Groceries;

/// <summary>The staples kept in the household file from the phone: added, ticked, renamed, moved, removed and put back. Invented data.</summary>
public sealed class StapleBookTests : IDisposable
{
    private readonly HeadRig rig = new();
    private readonly HouseholdStaples book;

    public StapleBookTests() => book = new HouseholdStaples(rig.Service);

    public void Dispose() => rig.Dispose();

    private Pantry Held() => book.Read() is MealPantryRead.Ready ready ? ready.Pantry : Pantry.Empty;

    private Staple? Find(string name) => Held().Find(name);

    [Fact]
    public void AddedOnesAreStandingInTheirAisleAndNotTicked()
    {
        Assert.Null(book.Add(["Olive oil", "milk"]));

        Assert.Equal(new Staple("milk", Aisle.DairyAndEggs, needMore: false), Find("milk"));
        Assert.Equal(2, Held().Standing.Count);
    }

    [Fact]
    public void AddingOneAlreadyKeptChangesNothing()
    {
        book.Add(["milk"]);
        book.Need(["milk"], true);

        book.Add(["Milk", "rice"]);

        Assert.True(Find("milk")!.NeedMore);
        Assert.Equal(2, Held().Items.Count);
    }

    [Fact]
    public void ATickIsKeptAndTakenOff()
    {
        book.Add(["milk", "rice"]);

        book.Need(["Milk"], true);
        Assert.True(Find("milk")!.NeedMore);
        Assert.False(Find("rice")!.NeedMore);

        book.Need(["milk"], false);
        Assert.False(Find("milk")!.NeedMore);
    }

    [Fact]
    public void ARenameKeepsItsAisleAndItsTick()
    {
        book.Add(["pasta"]);
        book.Move("pasta", Aisle.Other);
        book.Need(["pasta"], true);

        Assert.Null(book.Rename("pasta", "Penne"));

        Assert.Null(Find("pasta"));
        Assert.Equal((Aisle.Other, true), (Find("penne")!.Aisle, Find("penne")!.NeedMore));
    }

    [Fact]
    public void ARenameOntoAnotherStapleIsRefused()
    {
        book.Add(["pasta", "penne"]);

        Assert.Equal(StapleWords.AlreadyKept, book.Rename("pasta", "Penne"));
        Assert.Equal(2, Held().Items.Count);
        Assert.Equal(StapleWords.NeedsAName, book.Rename("pasta", "  "));
    }

    [Fact]
    public void ARenameThatOnlyChangesTheSpellingStays()
    {
        book.Add(["olive oil"]);

        Assert.Null(book.Rename("olive oil", "Olive Oils"));

        Assert.Equal("Olive Oils", Assert.Single(Held().Items).Name);
    }

    [Fact]
    public void ARemovedOneComesBackAsItWas()
    {
        book.Add(["milk"]);
        book.Need(["milk"], true);
        var was = Find("milk")!;

        book.Remove("milk");
        Assert.Null(Find("milk"));

        book.PutBack(was);
        Assert.Equal(was, Find("milk"));
    }

    [Fact]
    public void AFileThatWontOpenIsSaidAndNothingIsWritten()
    {
        rig.Drive.Content = rig.SealedFile(Storyworthtelling.Household.HouseholdDocument.Empty, "invented-someone-else");
        rig.Service.SyncAsync(CancellationToken.None).GetAwaiter().GetResult();

        Assert.IsType<MealPantryRead.Unreadable>(book.Read());
        Assert.Equal(rig.Service.BlockedSentence, book.Add(["milk"]));
    }
}
