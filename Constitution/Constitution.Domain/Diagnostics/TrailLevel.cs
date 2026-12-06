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

    public static bool IsProblem(string phrase) =>
        ProblemWords.Any(word => phrase.Contains(word, StringComparison.OrdinalIgnoreCase));
}
