namespace Foreword.Domain.Chores;

/// <summary>
/// The most chore time each person gives each day of the week, in minutes. Set separately for each
/// person, since two people's weeks are not the same; zero means no chores that day. Nothing set is a
/// modest weekday and a longer weekend, which is where the bigger jobs go.
/// </summary>
public sealed class ChoreCaps
{
    public const int DefaultWeekday = 30;
    public const int DefaultWeekend = 90;
    public const int Longest = 480;

    private readonly IReadOnlyDictionary<(string Person, DayOfWeek Day), int> set;

    private ChoreCaps(IReadOnlyDictionary<(string, DayOfWeek), int> set) => this.set = set;

    public static ChoreCaps None { get; } = new(new Dictionary<(string, DayOfWeek), int>());

    public int MinutesFor(string personId, DayOfWeek day) =>
        set.TryGetValue((Key(personId), day), out var minutes)
            ? minutes
            : day is DayOfWeek.Saturday or DayOfWeek.Sunday ? DefaultWeekend : DefaultWeekday;

    public ChoreCaps With(string personId, DayOfWeek day, int minutes)
    {
        var next = new Dictionary<(string, DayOfWeek), int>(set) { [(Key(personId), day)] = Math.Clamp(minutes, 0, Longest) };
        return new ChoreCaps(next);
    }

    /// <summary>Only the caps somebody has set, for storing; the defaults are not stored.</summary>
    public IEnumerable<(string Person, DayOfWeek Day, int Minutes)> Set =>
        set.Select(pair => (pair.Key.Person, pair.Key.Day, pair.Value));

    private static string Key(string personId) => personId.ToLowerInvariant();
}
