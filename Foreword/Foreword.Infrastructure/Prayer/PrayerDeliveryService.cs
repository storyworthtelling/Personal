using Microsoft.Extensions.Logging;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;

namespace Foreword.Infrastructure.Prayer;

/// <summary>
/// The prayer morning: read yesterday's sheet back, fold it into the encrypted archive, compose
/// today's two pages, upload, and only then throw yesterday's away.
///
/// <para><b>The ordering is the design.</b> Until the journal page has been transcribed and saved it
/// is the <i>only</i> copy of what the owner wrote — there is no cache, no second file, nothing on
/// the phone. So every step that can fail has to fail before the trash, not after it: a
/// transcription that did not come back, an archive that would not open, an upload that did not
/// land. In each case the sheet stays on the tablet and the morning says so in the log rather than
/// quietly taking the loss.</para>
///
/// <para>Nothing here goes to Google. That is the point of the whole release, and a guard asserts it
/// by reading the repository rather than by trusting this comment.</para>
/// </summary>
public sealed class PrayerDeliveryService(
    IPrayerArchive archive,
    IJournalTranscriber transcriber,
    IPastoralComposer pastoral,
    IPrayerPdfComposer pages,
    IRemarkableClient remarkable,
    IPaperDelivery delivery,
    Func<string> passphrase,
    ILogger<PrayerDeliveryService> logger,
    IMorningReadings? readings = null,
    IOwnReadings? ownReadings = null,
    ReadingPen? pen = null)
{
    public Task Deliver(DateOnly date) => DeliverAsync(date, date.AddDays(-1));

    /// <summary>
    /// Sends today's document a second time, for readings that came too late for the first. What was already written on the
    /// first is read and kept as yesterday's is each morning, and only then does the new one replace it. Yesterday's is left
    /// alone: it was this morning's to read, and a second reading would file its words twice.
    /// </summary>
    public Task DeliverAgain(DateOnly date) => DeliverAsync(date, date);

    // earlier is the day of the sheet to read back, keep and take off the tablet.
    private async Task DeliverAsync(DateOnly date, DateOnly earlier)
    {
        var key = passphrase();

        var opened = await archive.LoadAsync(key, CancellationToken.None);
        if (opened.Status is PrayerArchiveStatus.WrongPassphrase or PrayerArchiveStatus.Corrupt)
        {
            // Not fatal to the morning — a blank sheet to write on is better than no sheet — but
            // nothing may be read back or saved, because the file that is there cannot be read and
            // must not be written over.
            logger.LogWarning(
                "The prayer archive couldn’t be opened ({Status}); delivering a page with nothing "
                + "on it and leaving yesterday’s sheet alone", opened.Status);

            var reading = await Today(date);
            var locked = Compose(date, new PrayerArchive(), PrayerText.Empty, opened.Status, key, reading, []).Sheets;
            await Upload(date, locked.Pdf);
            Landed(reading, locked, date);
            return;
        }

        var stored = opened.Archive;

        var (read, sheet) = await ReadBack(earlier);
        if (read.Succeeded)
        {
            stored = Fold(stored, read, earlier, date);
        }

        var written = pen is null ? PenMorning.None : await pen.LookAsync(sheet, earlier, CancellationToken.None);
        // Worked out after the earlier pages are read: a chapter whose last verse was translated gives way to the next.
        var today = await Today(date);
        var composed = Compose(date, stored, await PastoralLine(stored, read, date), opened.Status, key, today, written.Kept);

        // Throws when it doesn't land: the earlier sheet is then the only one on the tablet, so it stays and nothing is saved.
        await Upload(date, composed.Sheets.Pdf);
        Landed(today, composed.Sheets, date);

        // The strike-through is earned by being printed, so it is marked after the page exists.
        var settled = MarkStrikes(stored, composed.StrikesShown);

        // Each is kept whatever became of the other, and the earlier document goes only once both are.
        var saved = await Save(settled, key, date);
        var kept = pen is null || await pen.KeepAsync(written, CancellationToken.None);
        if (saved && kept && sheet is not null && read.Succeeded)
        {
            await Trash(sheet.Id);
        }
    }

    private async Task<(JournalRead Read, RemarkableDoc? Doc)> ReadBack(DateOnly day)
    {
        foreach (var title in PrayerTitles.ToReadBack(day))
        {
            RemarkableDoc? doc = null;
            try
            {
                doc = await remarkable.DownloadByTitle(title);
                if (doc is null)
                {
                    continue;
                }

                return (await transcriber.Read(doc.PdfBytes, day), doc);
            }
            catch (Exception ex)
            {
                // Best-effort, like The Day's read-back: a failure here must not cost today's sheet.
                logger.LogWarning(ex, "Prayer read-back failed for {Title}", title);
                if (doc is not null)
                {
                    // The journal wasn't read, so the document stays; the pen's notes on the readings need no one to read them.
                    return (JournalRead.Nothing, doc);
                }
            }
        }

        return (JournalRead.Nothing, null);
    }

    /// <summary>
    /// What the sheet said, folded in: the free space becomes an entry dated to <b>the page's</b>
    /// day, and each line under the strip becomes something held from this morning.
    /// </summary>
    private static PrayerArchive Fold(PrayerArchive stored, JournalRead read, DateOnly written, DateOnly date)
    {
        var journal = stored.Journal.ToList();
        if (!read.Journalled.IsEmpty)
        {
            // Dated to the day it was written on, not to today: it is what From before selects on,
            // so dating it wrong files a memory under the wrong morning.
            journal.Add(new JournalEntry { Date = written, Text = read.Journalled });
        }

        var requests = stored.Requests.ToList();
        foreach (var added in read.Added)
        {
            requests.Add(new PrayerRequest
            {
                Id = Guid.NewGuid().ToString("n"),
                Text = added,
                Held = date,
            });
        }

        return stored with { Journal = journal, Requests = requests };
    }

    private (PrayerSheets Sheets, IReadOnlyList<string> StrikesShown) Compose(
        DateOnly date, PrayerArchive stored, PrayerText lead, PrayerArchiveStatus status, string passphrase, Readings reading,
        IReadOnlyList<PenNote> notes)
    {
        var printed = PrayerPrinting.ForToday(stored.Requests, date);

        var document = new PrayerDocument
        {
            Date = date,
            Lead = lead,
            Holding = printed.Rows,
            Rotations = RotationPick.ForAll(stored.Rotations, date),
            FromBefore = Resurfacing.From(stored.Journal, date),
        };
        document = document with { Notice = PrayerPageNotice.For(status, !string.IsNullOrEmpty(passphrase), document), Reading = reading.Plan, Own = reading.Own, Notes = notes };

        return (pages.Compose(document), printed.StrikesShown);
    }

    private sealed record Readings(MorningReading? Plan, OwnReading? Own);

    private async Task<Readings> Today(DateOnly date) => new(
        readings is null ? null : await Left(() => readings.ForAsync(date, CancellationToken.None), "the plan’s"),
        ownReadings is null ? null : await Left(() => ownReadings.ForAsync(date, CancellationToken.None), "the owner’s own"));

    /// <summary>The day's Bible readings, or none: they never cost the morning its prayer pages.</summary>
    private async Task<T?> Left<T>(Func<Task<T?>> read, string whose)
        where T : class
    {
        try
        {
            return await read();
        }
        catch (Exception ex)
        {
            logger.LogWarning("The Bible readings were left off: {Whose} ({Kind})", whose, ex.GetType().Name);
            return null;
        }
    }

    // Only a page that is on the tablet has a Read Bible box to check.
    private void Landed(Readings reading, PrayerSheets sheets, DateOnly date)
    {
        if (sheets.Readings is { } printed)
        {
            pen?.Landed(printed);
        }

        if (reading.Own is { } own)
        {
            ownReadings?.Landed(own, date);
        }
    }

    private Task<PrayerText> PastoralLine(PrayerArchive stored, JournalRead read, DateOnly date)
    {
        var held = stored.Requests.Where(request => request.Answered is null).ToArray();

        var brief = new PastoralBrief
        {
            Held = held.Length,
            AnsweredThisMorning = stored.Requests.Count(
                request => request.Answered is not null && !request.StrikePrinted),
            LongestHeld = held.Length == 0
                ? string.Empty
                : HoldDuration.Describe(held.Min(request => request.Held), date),
            MostRecentEntry = read.Journalled.IsEmpty
                ? MostRecent(stored.Journal)
                : read.Journalled,
        };

        return pastoral.Compose(brief, CancellationToken.None);
    }

    private static PrayerText MostRecent(IReadOnlyList<JournalEntry> journal) =>
        journal.Count == 0
            ? PrayerText.Empty
            : journal.OrderByDescending(entry => entry.Date).First().Text;

    private static PrayerArchive MarkStrikes(PrayerArchive stored, IReadOnlyList<string> shown)
    {
        if (shown.Count == 0)
        {
            return stored;
        }

        return stored with
        {
            Requests = [.. stored.Requests.Select(request =>
                shown.Contains(request.Id) ? request with { StrikePrinted = true } : request)],
        };
    }

    private async Task Upload(DateOnly date, byte[] document)
    {
        var title = PrayerTitles.Document(date);

        try
        {
            await delivery.DeliverToRemarkableRoot(title, document);
            logger.LogInformation("Uploaded {Title}", title);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Prayer upload failed for {Title}; the earlier sheet stays and nothing is saved", title);
            throw;
        }
    }

    private async Task<bool> Save(PrayerArchive settled, string key, DateOnly date)
    {
        try
        {
            await archive.SaveAsync(settled, key, CancellationToken.None);
            return true;
        }
        catch (PrayerArchiveLockedException ex)
        {
            // The archive refusing to be overwritten. Yesterday's sheet stays where it is, because
            // what was on it has nowhere to go.
            logger.LogWarning(ex, "The prayer archive was not written for {Date}", date);
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The prayer archive could not be saved for {Date}", date);
            return false;
        }
    }

    private async Task Trash(string docId)
    {
        try
        {
            await remarkable.MoveToTrash(docId);
            logger.LogInformation("Moved the earlier prayer sheet {Id} to trash", docId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not trash the earlier prayer sheet {Id}", docId);
        }
    }
}
