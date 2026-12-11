namespace Foreword.Domain.Tasks;

/// <summary>
/// How long a task takes. Every task has an estimate so a chore can be fitted into a gap: the
/// owner's own when they gave one, Claude's suggestion when it came with the sentence, and
/// otherwise a plain guess from the words, so a phone with no key still sizes everything.
/// </summary>
public static class TaskMinutes
{
    public const int Default = 10;

    /// <summary>A task is never longer than a working day.</summary>
    public const int Longest = 240;

    private static readonly (string[] Words, int Minutes)[] Guesses =
    [
        (["mow", "garden", "weed", "rake", "leaves"], 45),
        (["bathroom", "toilet", "mop", "scrub", "oven", "fridge", "laundry", "windows"], 30),
        (["vacuum", "sweep", "dust", "bins", "trash", "dishes", "tidy", "kitchen"], 20),
    ];

    public static int For(ForewordTask task)
    {
        if (task.Minutes is > 0 and var given)
        {
            return Clamp(given);
        }

        var title = task.Title.ToLowerInvariant();
        foreach (var (words, minutes) in Guesses)
        {
            if (words.Any(title.Contains))
            {
                return minutes;
            }
        }

        return Default;
    }

    public static int Clamp(int minutes) => Math.Clamp(minutes, 1, Longest);
}
