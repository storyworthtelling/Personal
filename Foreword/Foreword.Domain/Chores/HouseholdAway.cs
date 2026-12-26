using Foreword.Domain.Tasks;

namespace Foreword.Domain.Chores;

/// <summary>
/// When each of the household's people is away, as each phone last said of its own person. Dates only: what the trip is
/// stays on that phone.
/// </summary>
public sealed record HouseholdAway(IReadOnlyDictionary<string, IReadOnlyList<AwayDays>> ByPerson)
{
    public static HouseholdAway None { get; } = new(new Dictionary<string, IReadOnlyList<AwayDays>>());

    public static HouseholdAway Of(IEnumerable<KeyValuePair<string, IReadOnlyList<AwayDays>>> people) =>
        new(new Dictionary<string, IReadOnlyList<AwayDays>>(people, StringComparer.OrdinalIgnoreCase));

    public IReadOnlyList<AwayDays> DaysOf(string personId) => ByPerson.TryGetValue(personId, out var days) ? days : [];

    public bool IsAway(string personId, DateOnly date) => DaysOf(personId).Any(range => range.Covers(date));

    /// <summary>The last day of the stretch away they are in on <paramref name="date"/>, or null when they are home.</summary>
    public DateOnly? UntilOn(string personId, DateOnly date) => AwayDays.StretchEnd(DaysOf(personId), date);
}
