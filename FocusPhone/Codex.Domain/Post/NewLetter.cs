using System.Text.RegularExpressions;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>
/// A new letter to anyone (Release 2, the owner's approved board 11): To takes several people, each a chip, typed or
/// pasted as addresses (a pasted list is split), never the same person twice; Cc reads "Nobody" until someone is
/// copied; an attachment is a Parcel line; and a letter goes only once it is to someone.
/// </summary>
public static class NewLetter
{
    public const string Heading = "A new letter";

    public const string AddSomeone = "Add someone";

    /// <summary>The heading of a letter written in answer to one.</summary>
    public const string ReplyHeading = "A reply";

    /// <summary>Asked when a name typed matches more than one address in the address book.</summary>
    public const string Whom = "Which address?";

    private static readonly Regex Shape = new(
        @"^[^\s@<>,;]+@[^\s@<>,;]+\.[^\s@<>,;.]{2,}$", RegexOptions.CultureInvariant);

    /// <summary>The address typed, trimmed of spaces and angle brackets, or null when it is not one.</summary>
    public static string? Address(string? typed)
    {
        var trimmed = (typed ?? string.Empty).Trim().Trim('<', '>').Trim();
        return Shape.IsMatch(trimmed) ? trimmed : null;
    }

    /// <summary>The people with what was typed added (a list split on commas and semicolons), and the first part that wasn't an address.</summary>
    public static (IReadOnlyList<string> People, string? Refused) Add(IReadOnlyList<string> people, string? typed)
    {
        var added = people.ToList();
        string? refused = null;
        foreach (var part in (typed ?? string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Address(part) is not { } address)
            {
                refused ??= part;
                continue;
            }
            if (!added.Contains(address, StringComparer.OrdinalIgnoreCase))
            {
                added.Add(address);
            }
        }
        return (added, refused);
    }

    /// <summary>The people without one, matched as an address is (case aside).</summary>
    public static IReadOnlyList<string> Remove(IReadOnlyList<string> people, string address) =>
        people.Where(person => !string.Equals(person, address, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>The Cc line: who is copied, or Nobody.</summary>
    public static string CcLine(IReadOnlyList<string> names) => names.Count == 0 ? "Nobody" : string.Join(", ", names);

    /// <summary>An attachment's line: "Parcel: stall-plan.pdf · 180 KB".</summary>
    public static string Parcel(string name, long bytes) => $"Parcel: {name} · {Quantities.Size(bytes)}";

    public static bool CanSend(IReadOnlyList<string> to) => to.Count > 0;

    /// <summary>Said under the field when what was typed isn't an address.</summary>
    public static string Refusal(string typed) => $"“{typed}” isn’t an email address.";
}
