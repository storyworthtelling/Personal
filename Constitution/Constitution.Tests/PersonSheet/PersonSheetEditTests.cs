using Constitution.Domain.Household;
using Constitution.Domain.Settings;
using Constitution.Tests.HouseholdFile;
using Storyworthtelling.Household;

namespace Constitution.Tests.PersonSheet;

public class PersonSheetEditTests
{
    private static readonly RosterEditor Owner = new(RosterRole.Owner);

    private static PersonSheetSave Apply(PersonId id, string name, string? address, RosterEditor? editor = null, HouseholdDocument? document = null)
    {
        var held = document ?? SheetData.Full();
        return PersonSheetEdit.Apply(editor ?? Owner, held, id, name, address, SheetData.After(held), RosterData.OwnerWriter);
    }

    [Fact]
    public void ARenameKeepsTheBirthdateInTheRecord()
    {
        var saved = Apply(SheetData.Robin, "Robin R", null);

        Assert.True(saved.Saved);
        var robin = SheetData.People(saved.Document).Single(person => person.Id == SheetData.Robin);
        Assert.Equal("Robin R", robin.Name);
        Assert.Equal(new Birthdate(new DateOnly(1900, 3, 3)), robin.Birthdate);
    }

    [Fact]
    public void AddressChangesForAnAdult()
    {
        var saved = Apply(SheetData.Lee, "Lee", "lee@example.com");

        var lee = SheetData.People(saved.Document).Single(person => person.Id == SheetData.Lee);
        Assert.Equal("lee@example.com", lee.GoogleAddress);
        Assert.Equal(new Birthdate(new DateOnly(1900, 2, 2)), lee.Birthdate);
    }

    [Fact]
    public void AnEmptyAddressClearsIt()
    {
        var saved = Apply(SheetData.Sam, "Sam", "  ");

        Assert.Null(SheetData.People(saved.Document).Single(person => person.Id == SheetData.Sam).GoogleAddress);
    }

    [Fact]
    public void ThePartnerIsRefusedAndNothingChanges()
    {
        var before = SheetData.Full();

        var saved = Apply(SheetData.Robin, "Robin R", null, new RosterEditor(RosterRole.Partner), before);

        Assert.False(saved.Saved);
        Assert.Equal(RosterRefusalReason.PartnerInstallIsReadOnly, saved.Refusal!.Reason);
        Assert.Same(before, saved.Document);
    }

    [Fact]
    public void WhatIsWrongComesBackAsProblems()
    {
        Assert.Equal([PersonProblem.NameMissing], Apply(SheetData.Robin, "  ", null).Problems);
        Assert.Equal([PersonProblem.AddressShape], Apply(SheetData.Sam, "Sam", "not an address").Problems);
        Assert.Equal([PersonProblem.NameTooLong], Apply(SheetData.Sam, new string('x', 81), null).Problems);
    }

    [Fact]
    public void ASaveThatFailsLeavesTheDocumentAsItWas()
    {
        var before = SheetData.Full();

        var saved = Apply(SheetData.Robin, "", null, document: before);

        Assert.False(saved.Saved);
        Assert.Same(before, saved.Document);
    }

    [Fact]
    public void SomeoneNotThereIsAProblem()
    {
        var saved = Apply(new PersonId("nobody"), "Nobody", null);

        Assert.Equal([PersonProblem.NotOnTheRoster], saved.Problems);
    }
}
