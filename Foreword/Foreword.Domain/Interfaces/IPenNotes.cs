using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;

namespace Foreword.Domain.Interfaces;

/// <param name="Status">As the prayer archive's: only Loaded and Empty may be added to.</param>
public sealed record PenNotesRead(PrayerArchiveStatus Status, IReadOnlyList<PenNote> Notes);

/// <summary>What the owner has written on the reading pages: one sealed file in their Drive, and the only copy.</summary>
public interface IPenNotes
{
    /// <summary>Everything kept. Throws when Drive can't be reached.</summary>
    Task<PenNotesRead> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Keeps these with the rest, one already there once. Throws unless they are known to be in Drive.</summary>
    Task AddAsync(IReadOnlyList<PenNote> notes, CancellationToken cancellationToken);

    Task RemoveAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken);
}

/// <summary>Where the last morning's readings were printed, until its pages are read back.</summary>
public interface IPrintedReadings
{
    void Shown(PrintedReading reading);

    PrintedReading? ShownOn(DateOnly date);
}
