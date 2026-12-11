namespace Constitution.Domain.Calendar;

/// <summary>
/// One of the household's adults, as far as the calendar is concerned.
///
/// <para>This carries only what the busy-time model needs. Every adult is a pickup adult: a children's event that names
/// nobody blocks all of them, since the household no longer says who is on pickup.</para>
/// </summary>
public sealed record Adult
{
    /// <param name="name">The name as the household uses it; also how it is matched in a title.</param>
    /// <param name="addresses">Their email addresses; a guest list naming one is a fact about who is going.</param>
    /// <param name="otherNames">What else the family calls them ("Dad"), matched in titles like the name.</param>
    public Adult(string name, IReadOnlyList<string>? addresses = null, IReadOnlyList<string>? otherNames = null)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("An adult needs a name.", nameof(name));
        }

        Name = name.Trim();
        Addresses = Clean(addresses);
        OtherNames = Clean(otherNames);
    }

    public string Name { get; }

    public IReadOnlyList<string> Addresses { get; }

    public IReadOnlyList<string> OtherNames { get; }

    private static IReadOnlyList<string> Clean(IReadOnlyList<string>? values) =>
        (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToList();
}
