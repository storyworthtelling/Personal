using Index.Domain.Model;
using Index.Domain.Spending;
using Xunit;

namespace Index.Tests.Spending;

public class SpendingArchiveTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private static readonly ArchivedAccount Card = new("Redwood Bank|Visa|1", "Redwood Bank", "Visa", Today, true);

    private static ArchivedCharge Charge(string id, DateOnly date, bool pending = false, string? key = null) =>
        new(id, key ?? Card.Key, date, "Invented Grocer", 10m, pending);

    [Fact]
    public void ABankLinkedAgain_ReplacesWhatItSharesAndKeepsWhatItNoLongerDoes()
    {
        var held = SpendingArchive.Empty.With(new([Card], new(2025, 1, 1),
            [Charge("old-a", new(2025, 3, 1)), Charge("old-b", new(2026, 11, 2))]));

        // Linked again: every id is new, and the bank now shares only the last ninety days.
        var after = held.With(new([Card], Today.AddDays(-SpendingArchive.MostDays), [Charge("new-b", new(2026, 11, 2))]));

        Assert.Equal(["old-a", "new-b"], after.Charges.Select(c => c.Id));
    }

    [Fact]
    public void APendingChargeTheBankNoLongerHasGoes_AndAnotherAccountIsLeftAlone()
    {
        var other = Card with { Key = "Meridian|Checking|2", Bank = "Meridian" };
        var held = SpendingArchive.Empty
            .With(new([Card], new(2026, 11, 1), [Charge("p", new(2026, 12, 20), pending: true), Charge("kept", new(2026, 11, 20))]))
            .With(new([other], new(2026, 11, 1), [Charge("theirs", new(2026, 12, 20), key: other.Key)]));

        var after = held.With(new([Card], new(2026, 11, 10), [Charge("posted", new(2026, 12, 21))]));

        Assert.Equal(["kept", "theirs", "posted"], after.Charges.Select(c => c.Id));
    }

    [Fact]
    public void EverythingIsAskedForUntilEveryAccountHasBeenFullyRead()
    {
        var archive = SpendingArchive.Empty with { Accounts = [Card] };

        Assert.Equal(Today.AddDays(-45), archive.ReadFrom([Card.Key], Today));
        Assert.Equal(Today.AddDays(-730), archive.ReadFrom([Card.Key, "a new account"], Today));
        Assert.Equal(Today.AddDays(-730), (archive with { Accounts = [Card with { FullyRead = false }] }).ReadFrom([Card.Key], Today));
    }

    [Fact]
    public void ABanksFirstWholeMonthIsTheNextOne_UnlessItStartsInTheFirstWeek()
    {
        string First(DateOnly day) => SpendingArchive.Empty.With(new([Card], day, [Charge("a", day)])).FirstMonthByBank()["Redwood Bank"];

        Assert.Equal("2026-10", First(new(2026, 10, 7)));
        Assert.Equal("2026-11", First(new(2026, 10, 8)));
    }

    [Fact]
    public void ItRoundTrips_RefusesDamage_AndKnowsANewerFile()
    {
        var archive = SpendingArchive.Empty.With(new([Card], Today, [Charge("a", Today)]));

        Assert.Equal(archive.Charges, SpendingArchive.FromJson(archive.ToJson())!.Charges);
        Assert.Null(SpendingArchive.FromJson("{\"Schema\":1}"));
        Assert.Null(SpendingArchive.FromJson("not json"));
        Assert.True(SpendingArchive.IsNewer((archive with { Schema = 2 }).ToJson()));
        Assert.False(SpendingArchive.IsNewer(archive.ToJson()));
        Assert.DoesNotContain("Invented", $"{archive.Charges[0]}", StringComparison.Ordinal);
    }

    [Fact]
    public void ARuleBeatsTheMap_ARenamedCategoryIsStillFound_AndTheFingerprintFollowsBoth()
    {
        var fuel = new BudgetCategory { Name = "Gas", MapsFrom = "Fuel" };
        var kids = new BudgetCategory { Name = "Kids" };
        var before = new SpendingPlacement([], [fuel, kids]);
        var after = new SpendingPlacement([new MerchantCategoryRule { MerchantName = "Corner Station", CategoryId = kids.Id }], [fuel, kids]);

        Assert.Equal(new SpendingPlace(true, fuel.Id), before.Place("Corner Station", "TRANSPORTATION", "TRANSPORTATION_GAS"));
        Assert.Equal(new SpendingPlace(true, kids.Id), after.Place("CORNER STATION", "TRANSPORTATION", "TRANSPORTATION_GAS"));
        Assert.Equal(new SpendingPlace(false, null), after.Place("Payroll", "INCOME", null));
        Assert.Equal(new SpendingPlace(true, null), after.Place("Pharmacy", "MEDICAL", null));
        Assert.NotEqual(before.Fingerprint, after.Fingerprint);
    }
}
