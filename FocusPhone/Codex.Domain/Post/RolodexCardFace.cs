using System.Globalization;
using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>What a line on a Rolodex card holds.</summary>
public enum CardLineKind
{
    Phone,
    Email,
    Groups,
    Birthday,
}

/// <summary>A way to reach someone from their card, in the order the card's buttons stand.</summary>
public enum CardReach
{
    Call,
    Text,
    Email,
}

/// <summary>A group a person is in, named as the Rolodex names it, opened by its thread.</summary>
public sealed record CardGroup(string ThreadKey, string Title);

/// <summary>One ruled line of a card: its words, and for the groups line the groups it names.</summary>
public sealed record CardLine(CardLineKind Kind, string Words, IReadOnlyList<CardGroup> Groups);

/// <summary>
/// A person's Rolodex card: the filed name under its letter's tab, when they last wrote and which correspondence that
/// opens (none with nothing this year), the ruled lines and the ways to reach them.
/// </summary>
public sealed record RolodexCardFace(
    string Filed, string Tab, string Wrote, string? OpenThread, IReadOnlyList<CardLine> Lines, IReadOnlyList<CardReach> Reach);

/// <summary>
/// The Rolodex card as the owner's approved mock-up draws it (Phase 2 design): the photo or initials and the filed name,
/// "Last wrote yesterday · Open the correspondence", then every number with its kind (the one the Rolodex reaches first at
/// the top, <see cref="RolodexNumbers"/>), every address, the groups they are in and their birthday, and Call, Text and
/// Email. The head reads the address book and hands it in; everything said here is decided here.
/// </summary>
public static class RolodexCardFaces
{
    public static RolodexCardFace For(
        string name,
        IReadOnlyList<ContactNumber> numbers,
        IReadOnlyList<string> emails,
        string? birthday,
        IReadOnlyList<RolodexGroup> groups,
        IReadOnlyList<Correspondence> threads,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        var filed = RolodexBook.FiledName(name, isGroup: false);
        var listed = RolodexNumbers.Listed(numbers);
        var keys = listed.Select(number => number.Number).Concat(emails)
            .Select(ContactKeyNormalizer.NormalizeAny).ToHashSet(StringComparer.Ordinal);

        var lines = new List<CardLine>();
        lines.AddRange(listed.Select(number => new CardLine(
            CardLineKind.Phone, Kind(number.Type) is { } kind ? $"{number.Number} · {kind}" : number.Number, [])));
        lines.AddRange(emails.Select(email => new CardLine(CardLineKind.Email, email, [])));

        var theirs = groups
            .Where(group => group.MemberKeys?.Any(keys.Contains) == true)
            .Select(group => new CardGroup(group.ThreadKey, group.Title))
            .ToList();
        if (theirs.Count > 0)
        {
            lines.Add(new CardLine(CardLineKind.Groups, "Groups: " + string.Join(", ", theirs.Select(group => group.Title)), theirs));
        }
        if (Birthday(birthday) is { } born)
        {
            lines.Add(new CardLine(CardLineKind.Birthday, born, []));
        }

        var newest = threads.Where(thread => keys.Contains(thread.ThreadKey)).OrderByDescending(thread => thread.Last).FirstOrDefault();
        var wrote = newest.ThreadKey is null ? "Nothing this year" : "Last wrote " + RelativeTime.Format(newest.Last, now, zone);

        var reach = new List<CardReach>();
        if (listed.Count > 0)
        {
            reach.Add(CardReach.Call);
            reach.Add(CardReach.Text);
        }
        if (emails.Count > 0)
        {
            reach.Add(CardReach.Email);
        }

        return new RolodexCardFace(filed, RolodexBook.TabLetter(filed), wrote, newest.ThreadKey, lines, reach);
    }

    /// <summary>Android's <c>Phone.TYPE</c> in words; a custom or unknown type says nothing.</summary>
    public static string? Kind(int type) => type switch
    {
        1 => "home",
        2 => "mobile",
        3 => "work",
        4 => "work fax",
        5 => "home fax",
        6 => "pager",
        7 => "other",
        12 => "main",
        17 => "work mobile",
        _ => null,
    };

    /// <summary>
    /// A birthday as the contacts app stores it (<c>1990-03-03</c>, or <c>--03-03</c> with no year), said without its
    /// year; anything else is no birthday.
    /// </summary>
    public static string? Birthday(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return null;
        }
        var text = stored.Trim();
        var day = text.Length >= 10 ? text[..10] : text;
        if (day.StartsWith("--", StringComparison.Ordinal))
        {
            day = "2000" + day[1..]; // a leap year, so February 29 stands
        }
        return DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) // not copy: a format
            ? "Birthday " + date.ToString("MMMM d", CultureInfo.InvariantCulture) // not copy: a format
            : null;
    }
}
