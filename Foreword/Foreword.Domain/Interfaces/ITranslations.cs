using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;

namespace Foreword.Domain.Interfaces;

/// <param name="Status">As the prayer archive's: with anything but Loaded and Empty, nothing is known of what is translated.</param>
public sealed record TranslationsRead(PrayerArchiveStatus Status, IReadOnlyList<VerseTranslation> Verses)
{
    public bool IsKnown => Status is PrayerArchiveStatus.Loaded or PrayerArchiveStatus.Empty;
}

/// <summary>The owner's own translation of the Bible, kept in their Drive in their own hand, and the only copy.</summary>
public interface ITranslations
{
    /// <summary>A book's. Throws when Drive can't be reached.</summary>
    Task<TranslationsRead> LoadAsync(int book, CancellationToken cancellationToken);

    /// <summary>Adds a page's ink to the rest, once however often it is read. Throws unless it is known to be in Drive.</summary>
    Task KeepAsync(IReadOnlyList<VerseInk> ink, CancellationToken cancellationToken);

    /// <summary>Changes what is said of a book's verses, never their ink. Throws unless it is known to be in Drive.</summary>
    /// <param name="change">Given each verse; gives back the same one where nothing changes. Can be asked more than once.</param>
    Task ChangeAsync(int book, Func<VerseTranslation, VerseTranslation> change, CancellationToken cancellationToken);
}
