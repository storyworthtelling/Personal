namespace Constitution.Domain.Diagnostics;

/// <summary>
/// Which trail phrases are problems (audit 08 §10). Every Constitution trail line was INFO, so a refused vault, an
/// unreadable household file or Health Connect revoked read at the level of "ok, 2 readings". The trails already say
/// what happened in a small, fixed vocabulary, so the level is read off that vocabulary here, in one place, rather
/// than decided again at a hundred call sites.
/// </summary>
public static class TrailLevel
{
    private static readonly string[] ProblemWords =
    [
        "failed", "unreachable", "unreadable", "denied", "refused", "corrupt", "offline", "unsupported",
        "unexpected shape", "not kept", "not stored", "not restored", "not opened", "not granted", "not written",
        "not deleted", "not found", "threw",
        // The outcomes that left nothing on the tablet and read as INFO until the week's pages never came (a page not delivered or not built,
        // a run with no setup or nobody to plan for, a recipe box too small to plan from). "not planned" alone is not here: the partner's phone
        // is not the planner every week, and that is no problem.
        "not delivered", "not built", "not configured", "no one to plan", "too small",
        // The watch's day not reaching Body through Health Connect (W-9.1.1): the weekly log loop's sign that the Fitbit pipe stopped.
        "nothing arrived", "only empty records",
    ];

    /// <summary>
    /// A phrase is a problem when one of its comma-separated clauses holds a problem word, except a clause that is a
    /// count of nothing: "0 events failed" or "0 not granted" reports a clean run, so it does not make the line WARN.
    /// </summary>
    public static bool IsProblem(string phrase) =>
        phrase.Split(',').Where(clause => !CountsNothing(clause))
            .Any(clause => ProblemWords.Any(word => clause.Contains(word, StringComparison.OrdinalIgnoreCase)));

    private static bool CountsNothing(string clause)
    {
        var text = clause.Trim();
        var colon = text.LastIndexOf(':');
        if (colon >= 0) text = text[(colon + 1)..].TrimStart();
        return text.StartsWith("0 ", StringComparison.Ordinal);
    }
}
