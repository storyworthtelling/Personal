using Foreword.Domain.Prayer;
using Foreword.Infrastructure.Prayer;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// What came off the tablet, in a Drive file sealed with the vault passphrase. The page is taken off the tablet once this has
/// it, so a file that didn't open is never written over.
/// </summary>
/// <param name="what">What a failure calls it: "The pen notes".</param>
/// <param name="read">Throws FormatException for anything that isn't the list.</param>
internal sealed class SealedList<T>(IDriveTextFile file, Func<string> passphrase, string what, Func<IEnumerable<T>, string> write, Func<string, IReadOnlyList<T>> read, Func<string, bool> isNewer)
{
    private const int Tries = 3;

    private readonly SealedDriveFile sealedFile = new(file, isNewer);
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <summary>Throws when Drive can't be reached.</summary>
    public async Task<(PrayerArchiveStatus Status, IReadOnlyList<T> Items)> LoadAsync(CancellationToken cancellationToken)
    {
        var (opened, items) = await OpenAsync(cancellationToken);
        return (opened is null ? PrayerArchiveStatus.Empty : Told(opened.Status), items);
    }

    /// <param name="change">Gives back the same list when there is nothing to change. Throws unless the change is known to be in Drive.</param>
    public async Task ChangeAsync(Func<IReadOnlyList<T>, IReadOnlyList<T>> change, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            for (var left = Tries; ; left--)
            {
                var (opened, held) = await OpenAsync(cancellationToken);
                if (opened is null || !opened.Writable)
                {
                    throw new PrayerArchiveLockedException(opened is null ? $"{what} weren’t written: there is no vault passphrase."
                        : $"{what} weren’t written: the file in Drive couldn’t be read ({Told(opened.Status)}), and it is the only copy.");
                }

                var after = change(held);
                if (ReferenceEquals(after, held))
                {
                    return;
                }

                var written = await sealedFile.WriteAsync(write(after), passphrase(), opened, SealedWriteOptions.Default, cancellationToken);
                if (written.Outcome == SealedWriteOutcome.Conflict && left > 1)
                {
                    continue; // the morning's run and the phone's screen at once
                }

                written.ThrowIfFailed();
                if (!written.Succeeded)
                {
                    throw new IOException($"{what} weren’t confirmed in Drive: {written.Detail}");
                }

                return;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(SealedRead? Read, IReadOnlyList<T> Items)> OpenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(passphrase()))
        {
            return (null, []);
        }

        var opened = await sealedFile.ReadAsync(passphrase(), cancellationToken);
        opened.ThrowIfUnreachable();
        if (opened.Status != SealedReadStatus.Loaded)
        {
            return (opened, []);
        }

        try
        {
            return (opened, read(opened.Plaintext!));
        }
        catch (FormatException)
        {
            return (opened with { Status = SealedReadStatus.Corrupt }, []);
        }
    }

    private static PrayerArchiveStatus Told(SealedReadStatus status) => status switch
    {
        SealedReadStatus.Loaded => PrayerArchiveStatus.Loaded,
        SealedReadStatus.WrongPassphrase => PrayerArchiveStatus.WrongPassphrase,
        SealedReadStatus.Absent => PrayerArchiveStatus.Empty,
        _ => PrayerArchiveStatus.Corrupt,
    };
}
