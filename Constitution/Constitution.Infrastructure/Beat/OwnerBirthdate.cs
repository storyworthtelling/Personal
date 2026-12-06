using Constitution.Domain.Household;
using Constitution.Domain.Household.Records;
using Storyworthtelling.Household;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// The owner's birthdate for the zone limits (P14 D2, W-8.1.3), read from the household roster by the owner's name. Pure. A name the
/// roster holds twice with two birthdates gives none rather than a guess, and so does a person with none. The date goes only into
/// <see cref="ZoneLimitsFromHistory"/>: it is never logged and never sent.
/// </summary>
public static class OwnerBirthdate
{
    public static DateOnly? Of(HouseholdDocument document, string person)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(person);
        var dates = HouseholdRecords.Read(document, RosterMaps.Person).Items
            .Where(item => string.Equals(item.Name.Trim(), person.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Birthdate?.Date)
            .Distinct()
            .ToList();
        return dates.Count == 1 ? dates[0] : null;
    }
}
