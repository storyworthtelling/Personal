using Constitution.Domain.Household;
using Constitution.Domain.Household.Records;
using Constitution.Infrastructure.Beat;
using Constitution.Tests.HouseholdFile;
using Storyworthtelling.Household;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2, W-8.1.3: the birthdate the zone limits start from is the owner's, read from the household roster (Constitution's
/// personal vault holds none). The invented roster's birthdates are all in 1900, so a leak is recognisable.
/// </summary>
public class OwnerBirthdateTests
{
    [Fact]
    public void TheOwnersBirthdateIsReadByName()
    {
        Assert.Equal(new DateOnly(1900, 2, 2), OwnerBirthdate.Of(RosterData.Household(), " lee "));
    }

    [Fact]
    public void SomeoneWithNoBirthdateOrNotThereHasNone()
    {
        Assert.Null(OwnerBirthdate.Of(RosterData.Household(), "Juniper"));
        Assert.Null(OwnerBirthdate.Of(RosterData.Household(), "Nobody"));
        Assert.Null(OwnerBirthdate.Of(HouseholdDocument.Empty, "Sam"));
    }

    [Fact]
    public void ANameHeldTwiceWithTwoBirthdatesIsNoneRatherThanAGuess()
    {
        var twin = new RosterPerson(new PersonId("sam-2"), "Sam", MemberRole.Adult, new Birthdate(new DateOnly(1900, 9, 9)), false, null);
        var document = HouseholdRecords.Put(RosterData.Household(), RosterMaps.Person, twin, RosterData.At(5000), RosterData.OwnerWriter);

        Assert.Null(OwnerBirthdate.Of(document, "Sam"));
    }
}
