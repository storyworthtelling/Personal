namespace Watch.Domain.Dash;

/// <summary>
/// The one cut both ends of Dash make (the fix round, finding 7): Post cuts a name, a line or a message's words to the
/// wire's limit (<see cref="DashLimits"/>), and the wrist knows its own long reply in Post's copy by cutting its words the
/// same way, so a reply longer than the limit shows once.
/// </summary>
public static class DashText
{
    /// <summary>At most <paramref name="longest"/> characters, cut at a whole character with an ellipsis to say so.</summary>
    public static string Cut(string text, int longest)
    {
        if (text.Length <= longest)
        {
            return text;
        }
        // Never half a surrogate pair: an emoji is cut whole or kept whole.
        var end = longest - 1;
        if (end > 0 && char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }
        return text[..end].TrimEnd() + "…";
    }
}
