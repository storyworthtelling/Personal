using Foreword.Domain.Interfaces;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Prayer;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The owner's handwriting on the reading pages, in a file of its own sealed with the vault passphrase, like the prayer
/// archive beside it and under the same rule: the page is taken off the tablet once this has it, so a file that didn't
/// open is never written over.
/// </summary>
public sealed class DrivePenNotes(IDriveTextFile file, Func<string> passphrase) : IPenNotes
{
    /// <summary>The address, not a description: a rename leaves the notes behind.</summary>
    public const string FileName = "storyworthtelling-foreword-pen-notes.json";

    private const int Tries = 3;

    private readonly SealedDriveFile sealedFile = new(file, PenNotesCodec.IsNewer);
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<PenNotesRead> LoadAsync(CancellationToken cancellationToken)
    {
        var (read, notes) = await OpenAsync(cancellationToken);
        return new PenNotesRead(read is null ? PrayerArchiveStatus.Empty : Told(read.Status), notes);
    }

    public Task AddAsync(IReadOnlyList<PenNote> notes, CancellationToken cancellationToken) =>
        ChangeAsync(kept => [.. kept, .. notes.ExceptBy(kept.Select(note => note.Id), note => note.Id)], cancellationToken);

    public Task RemoveAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken) =>
        ChangeAsync(kept => [.. kept.Where(note => !ids.Contains(note.Id))], cancellationToken);

    private async Task ChangeAsync(Func<IReadOnlyList<PenNote>, IReadOnlyList<PenNote>> change, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            for (var left = Tries; ; left--)
            {
                var (read, kept) = await OpenAsync(cancellationToken);
                if (read is null || !read.Writable)
                {
                    throw new PrayerArchiveLockedException(read is null ? "The pen notes weren’t written: there is no vault passphrase."
                        : $"The pen notes weren’t written: the file in Drive couldn’t be read ({Told(read.Status)}), and it is the only copy.");
                }

                var after = change(kept);
                if (after.Count == kept.Count)
                {
                    return;
                }

                var written = await sealedFile.WriteAsync(PenNotesCodec.Write(after), passphrase(), read, SealedWriteOptions.Default, cancellationToken);
                if (written.Outcome == SealedWriteOutcome.Conflict && left > 1)
                {
                    continue; // the morning's run and the phone's screen at once
                }

                written.ThrowIfFailed();
                if (!written.Succeeded)
                {
                    throw new IOException("The pen notes weren’t confirmed in Drive: " + written.Detail);
                }

                return;
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<(SealedRead? Read, IReadOnlyList<PenNote> Notes)> OpenAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(passphrase()))
        {
            return (null, []);
        }

        var read = await sealedFile.ReadAsync(passphrase(), cancellationToken);
        read.ThrowIfUnreachable();
        if (read.Status != SealedReadStatus.Loaded)
        {
            return (read, []);
        }

        try
        {
            return (read, PenNotesCodec.Read(read.Plaintext!));
        }
        catch (FormatException)
        {
            return (read with { Status = SealedReadStatus.Corrupt }, []);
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
