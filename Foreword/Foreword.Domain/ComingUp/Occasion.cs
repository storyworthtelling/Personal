using System.Globalization;

namespace Foreword.Domain.ComingUp;

public enum OccasionKind
{
    Birthday,
    Party,
    School,
}

/// <summary>Whose list the gift goes on (the owner's rulings).</summary>
public enum GiftFor
{
    Nobody,

    /// <summary>This phone's own list: a gift for the other adult, which never shows where they would see it, or a household of one adult.</summary>
    Own,

    /// <summary>A shared chore for whichever adult has the minutes.</summary>
    Household,

    /// <summary>A shared chore that starts out as this phone's person's: a friend of theirs, or a party on their own calendar.</summary>
    HouseholdMine,
}

/// <summary>
/// One thing coming up. <see cref="Source"/> names it whatever its day, so one that moves is known to be the same.
/// Kept in the phone's own file, so the property names are frozen.
/// </summary>
public sealed record Occasion(string Source, OccasionKind Kind, string Title, DateOnly On, bool Household, string? Person, GiftFor Gift)
{
    /// <summary>False for a party on a calendar the owner said not to print: it still needs a gift.</summary>
    public bool Printed { get; init; } = true;

    public string Key => Source + "|" + On.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); // not copy: a key
}

/// <summary>Someone in the household, as birthdays need them.</summary>
public sealed record HouseholdBirthday(string Id, string Name, DateOnly? Birthdate, bool IsChild);

/// <summary>The household, and which of them this phone belongs to (null when it doesn't know).</summary>
public sealed record OccasionHousehold(IReadOnlyList<HouseholdBirthday> People, string? Me)
{
    /// <summary>Whether there is another adult to share a gift with, and this phone knows which adult it is.</summary>
    public bool Shares => Me is not null && People.Count(person => !person.IsChild) > 1;
}

/// <summary>A birthday from the phone's contacts. Only the day is kept: a year in a contact is as often a placeholder as a fact.</summary>
public sealed record ContactBirthday(string Name, int Month, int Day, bool Starred)
{
    // not copy: how phones and Google store a contact's birthday
    private static readonly string[] Formats = ["yyyy-MM-dd", "yyyyMMdd"];

    /// <summary>Reads the date as the phone kept it, with a year or without; null for one that won't read.</summary>
    public static ContactBirthday? Read(string? name, string? stored, bool starred)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(stored))
        {
            return null;
        }

        var text = stored.Trim().Split('T')[0];
        if (text.StartsWith("--", StringComparison.Ordinal))
        {
            // A leap year, so the 29th of February reads.
            text = "2000-" + text[2..];
        }

        return DateOnly.TryParseExact(text, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? new ContactBirthday(name.Trim(), date.Month, date.Day, starred)
            : null;
    }
}
