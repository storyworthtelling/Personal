using System.Text.RegularExpressions;

namespace Foreword.Domain.ComingUp;

/// <summary>What a calendar title says by its words alone: a birthday party and whose, or a school event. Pure, and asked before Claude is.</summary>
public static partial class OccasionWords
{
    // not copy: words looked for in calendar titles
    private const string Name = @"(?<name>\p{Lu}[\p{L}\-]+(?:\s\p{Lu}[\p{L}\-]+){0,2})";

    [GeneratedRegex(@"\b(birthday|b-?day)\b|\bturn(s|ing)\s+\d+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Birthday();

    [GeneratedRegex(@"\b(party|celebration|bash)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Party();

    // Something to do about a birthday, not the birthday.
    [GeneratedRegex(@"\b(order|buy|get|pick up|plan|call|send|mail|bake|book|wrap|shop|cake|card|invitations?|rsvp)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Errand();

    [GeneratedRegex(Name + @"['’]s?\s+(?:[\w\-]+\s+){0,2}?(?i:birthday|b-?day)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Possessive();

    [GeneratedRegex(@"(?i:birthday|b-?day)(?:\s+(?i:party|celebration|bash))?\s+(?i:for)\s+" + Name, RegexOptions.CultureInvariant)]
    private static partial Regex ForSomebody();

    [GeneratedRegex(Name + @"\s+(?i:turns?|turning)\s+\d+\b", RegexOptions.CultureInvariant)]
    private static partial Regex Turns();

    [GeneratedRegex(@"^" + Name + @"\s+(?i:birthday|b-?day)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Plain();

    [GeneratedRegex(
        @"\b(recital|science fair|book fair|field trip|field day|picture day|spelling bee|open house|parent[- ]teacher|back[- ]to[- ]school|" +
        @"school (play|concert|fair|carnival|picnic|musical|night|assembly|closed|holiday)|class (party|play|trip|picnic)|(winter|spring|fall|holiday|band|choir|orchestra) concert|" +
        @"spirit (day|week)|graduation|no school|early (dismissal|release)|half day|pta|pto)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex School();

    // Capitalized words that open a title without being anyone's name.
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "at", "to", "for", "the", "attend", "go", "happy", "kids", "party", "family", "birthday", "bday", "and", "surprise", "joint",
    };

    /// <summary>A birthday party. An all-day "birthday" is a date to know, which the contacts and the household already say.</summary>
    public static bool IsParty(string title, bool allDay) =>
        Birthday().IsMatch(title) && !Errand().IsMatch(title) && (!allDay || Party().IsMatch(title));

    /// <summary>Whose party a title says it is, or null when it names nobody.</summary>
    public static string? PartyPerson(string title)
    {
        foreach (var pattern in new[] { Possessive(), ForSomebody(), Turns(), Plain() })
        {
            foreach (Match match in pattern.Matches(title))
            {
                var words = match.Groups["name"].Value.Split(' ').SkipWhile(NotNames.Contains).ToList();
                if (words.Count > 0 && !words.Any(NotNames.Contains))
                {
                    return string.Join(' ', words);
                }
            }
        }

        return null;
    }

    public static bool IsSchool(string title) => School().IsMatch(title);

    /// <summary>
    /// Whether two names are one person: the same first name, and the same last when both give one. A party says "Jordan"
    /// where the contacts say "Jordan Sample".
    /// </summary>
    public static bool SamePerson(string one, string other)
    {
        var a = one.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var b = other.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return a.Length > 0 && b.Length > 0
            && string.Equals(a[0], b[0], StringComparison.OrdinalIgnoreCase)
            && (a.Length == 1 || b.Length == 1 || string.Equals(a[^1], b[^1], StringComparison.OrdinalIgnoreCase));
    }
}
