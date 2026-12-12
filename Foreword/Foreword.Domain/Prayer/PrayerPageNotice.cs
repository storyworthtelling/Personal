namespace Foreword.Domain.Prayer;

/// <summary>
/// The sentence the list page carries when it would otherwise have nothing to pray through: why, and where something goes
/// on. A blank sheet reads the same whether the list is empty, locked or lost, and those want three different answers.
/// Plain words about the app, never anything from the list, so it is not prayer text.
/// </summary>
public static class PrayerPageNotice
{
    /// <returns>The sentence, or empty when the page has a list to show.</returns>
    public static string For(PrayerArchiveStatus status, bool passphraseSet, PrayerDocument document) => status switch
    {
        PrayerArchiveStatus.WrongPassphrase =>
            "Your prayer list wouldn’t open with the vault passphrase in Foreword, so it isn’t here this morning. Nothing on it was changed.",
        PrayerArchiveStatus.Corrupt =>
            "Your prayer list in Drive couldn’t be read, so it isn’t here this morning. Nothing on it was changed.",
        PrayerArchiveStatus.Empty when !passphraseSet =>
            "Enter your vault passphrase in Foreword’s Settings, and what you write here will be kept and printed each morning.",
        _ when document.Holding.Count > 0 || document.Rotations.Count > 0 || document.FromBefore.Count > 0 => string.Empty,
        _ => "Nothing on your list this morning. Write a request under “Add to the list” on the next page, "
             + "or add a list you pray through in Foreword under Settings, Prayer.",
    };
}
