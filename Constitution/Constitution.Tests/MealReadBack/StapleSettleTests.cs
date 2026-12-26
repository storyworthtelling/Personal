using Constitution.Domain.Documents;
using Constitution.Domain.Groceries;
using Constitution.Domain.Ink;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Domain.ReadBack;
using Constitution.Infrastructure.Household;
using Constitution.Infrastructure.Meals;
using Constitution.Tests.HouseholdFile;
using Constitution.Tests.MealSheet;
using static Constitution.Tests.MealReadBack.MealRig;

namespace Constitution.Tests.MealReadBack;

/// <summary>The meal sheet's staple boxes and blank lines, which were read and then dropped: a tick ticks the staple, a word adds one, and a blank changes nothing.</summary>
public sealed class StapleSettleTests : IDisposable
{
    private readonly MealRig rig = new();
    private readonly HouseholdStaples book;
    private readonly List<string> said = [];
    private readonly MealReadBackSettled hook;

    public StapleSettleTests()
    {
        book = new HouseholdStaples(rig.Head.Service);
        hook = new MealReadBackSettled(rig.Head.Service, said.Add);
        rig.Head.Now = Before;
        book.Add(["butter", "salt"]);
    }

    public void Dispose() => rig.Dispose();

    private Pantry Held() => ((MealPantryRead.Ready)book.Read()).Pantry;

    private ExpectedDocument SheetWithStaples(string person = "Sam")
    {
        var model = MealSheetGrocerySamples.Model(MealSheetGrocerySamples.Groceries() with { Pantry = Held() });
        return ExpectedDocument.ForMealSheet(model, person);
    }

    private static string Box(ExpectedDocument sheet, string name) =>
        sheet.Pages.SelectMany(page => page.Rules).OfType<StapleRule>().Single(rule => rule.Subject == name).LineId;

    private static InkResolution Word(int line, string? text) => new InkResolution.Needed(MealSheetIds.NewStaple(line), text);

    [Fact]
    public void ATickedBoxTicksTheStapleAndABlankOneChangesNothing()
    {
        book.Need(["salt"], true);
        var sheet = SheetWithStaples();

        hook.Observed(sheet, SheetResult(sheet, Before, null, new InkResolution.Needed(Box(sheet, "Butter"), null), new InkResolution.NoNeed(Box(sheet, "Salt"))));

        Assert.True(Held().Find("butter")!.NeedMore);
        Assert.True(Held().Find("salt")!.NeedMore);
        Assert.Equal(["STAPLES from the meal sheet: 1 marked, 0 added"], said);
    }

    [Fact]
    public void AWordOnABlankLineIsAddedUnticked()
    {
        var sheet = SheetWithStaples();

        hook.Observed(sheet, SheetResult(sheet, Before, null, Word(1, "capers, Rice"), Word(2, null)));

        Assert.Equal(new Staple("Rice", Aisle.DryGoods, needMore: false), Held().Find("rice")! with { InkWeek = null });
        Assert.NotNull(Held().Find("capers"));
        Assert.Equal(4, Held().Standing.Count);
    }

    [Fact]
    public void TheSameInkReadAgainAfterTheListWentDoesNotTickItAgain()
    {
        var sheet = SheetWithStaples();
        var result = SheetResult(sheet, Before, null, new InkResolution.Needed(Box(sheet, "Butter"), null));
        hook.Observed(sheet, result);
        book.Need(["butter"], false);

        hook.Settled(sheet, result);
        var lees = SheetWithStaples("Lee");
        hook.Settled(lees, SheetResult(lees, Before, null, new InkResolution.Needed(Box(lees, "Butter"), null)));

        Assert.False(Held().Find("butter")!.NeedMore);
        Assert.Single(said);
    }

    [Fact]
    public void AWordTakenOffThePhoneIsNotAddedAgainByTheSameInk()
    {
        var sheet = SheetWithStaples();
        var result = SheetResult(sheet, Before, null, Word(1, "capers"));
        hook.Observed(sheet, result);
        book.Remove("capers");

        hook.Settled(sheet, result);

        Assert.Null(Held().Find("capers"));
    }

    [Fact]
    public void ALineNobodyCouldReadTicksNothing()
    {
        var sheet = SheetWithStaples();

        hook.Observed(sheet, SheetResult(sheet, Before, null, new InkResolution.NotRead(Box(sheet, "Butter"), "The page did not come back.")));

        Assert.False(Held().Find("butter")!.NeedMore);
        Assert.Empty(said);
    }
}
