using System.Text.RegularExpressions;

namespace Codex.Domain.Post;

/// <summary>A child and the words that place a message on her calendar: her name, her teacher, her team, her room.</summary>
public sealed record ChildProfile(string Name, IReadOnlyList<string> Keywords);

/// <summary>
/// Whose calendar a message's events belong on. A keyword counts as a whole word, case aside. A child named in the sender or
/// the subject outranks one named only in the body (a forwarded thread's old names must not spread an event), then the model's
/// own reading of whom it concerns, then the body. Nobody named is the shared family calendar, never a guess.
/// </summary>
public sealed record ChildMatch(IReadOnlyList<string> Names)
{
    public bool Shared => Names.Count == 0;

    public static ChildMatch Find(IReadOnlyList<ChildProfile> children, string from, string? subject, string? body, string? who = null)
    {
        var head = $"{from}\n{subject}";
        var strongest = children.Where(child => Mentions(child, head)).Select(child => child.Name).ToList();
        if (strongest.Count > 0)
        {
            return new ChildMatch(strongest);
        }

        if (!string.IsNullOrWhiteSpace(who))
        {
            var said = children.Where(child => Mentions(child, who)).Select(child => child.Name).ToList();
            if (said.Count > 0)
            {
                return new ChildMatch(said);
            }
        }

        return new ChildMatch(children.Where(child => Mentions(child, body ?? string.Empty)).Select(child => child.Name).ToList());
    }

    private static bool Mentions(ChildProfile child, string text) =>
        child.Keywords.Append(child.Name).Where(word => !string.IsNullOrWhiteSpace(word)).Any(word =>
            Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word.Trim())}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
}
