using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Remarkable.Ink;

namespace Foreword.Infrastructure.Reading;

/// <summary>What the pen left on yesterday's readings, and everything it left before.</summary>
/// <param name="Fresh">Yesterday's, not in Drive yet.</param>
/// <param name="Kept">Everything to print again, yesterday's with it.</param>
/// <param name="Placed">False when something was written that can't be told by its words, so yesterday's document has to stay on the tablet.</param>
public sealed record PenMorning(IReadOnlyList<PenNote> Fresh, IReadOnlyList<PenNote> Kept, bool Placed)
{
    public static readonly PenMorning None = new([], [], true);
}

/// <summary>
/// Yesterday's handwriting off the reading pages and into the owner's own file (owner's ruling: kept as pen strokes, and
/// nothing reads it). Its log lines are counts only.
/// </summary>
public sealed class ReadingPen(IPenNotes notes, IPrintedReadings printed, ILogger<ReadingPen> logger, ITranslations? translations = null)
{
    // The list and the journal alone are two pages.
    private const int WithoutReadings = 2;

    public async Task<PenMorning> LookAsync(RemarkableDoc? yesterdays, DateOnly yesterday, CancellationToken cancellationToken)
    {
        var (fresh, translated, placed) = Read(yesterdays, yesterday);
        // Kept before today's pages are made, since a chapter whose last verse is done gives way to the next this morning.
        placed = await KeptAsync(translated, cancellationToken) && placed;
        IReadOnlyList<PenNote> kept = [];
        try
        {
            kept = (await notes.LoadAsync(cancellationToken)).Notes;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The readings still print, without what was written on them before.
            logger.LogWarning("PEN NOTES couldn’t be opened ({Kind})", ex.GetType().Name);
        }

        return new PenMorning(fresh, [.. kept, .. fresh.ExceptBy(kept.Select(note => note.Id), note => note.Id)], placed);
    }

    /// <summary>Puts yesterday's in Drive. False when they aren't known to be there.</summary>
    public async Task<bool> KeepAsync(PenMorning morning, CancellationToken cancellationToken)
    {
        if (morning.Fresh.Count == 0)
        {
            return morning.Placed;
        }

        try
        {
            await notes.AddAsync(morning.Fresh, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("PEN NOTES {Count} not kept ({Kind}); yesterday’s document stays on the tablet", morning.Fresh.Count, ex.GetType().Name);
            return false;
        }

        logger.LogInformation("PEN NOTES {Notes} notes and {Marks} marks kept", morning.Fresh.Count(note => !note.OnText), morning.Fresh.Count(note => note.OnText));
        return morning.Placed;
    }

    /// <summary>Today's readings are on the tablet, so tomorrow's look can tell what was written where. Never stops the morning.</summary>
    public void Landed(PrintedReading reading)
    {
        try
        {
            printed.Shown(reading);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("PEN NOTES today’s pages couldn’t be noted ({Kind})", ex.GetType().Name);
        }
    }

    private async Task<bool> KeptAsync(IReadOnlyList<VerseInk> ink, CancellationToken cancellationToken)
    {
        if (ink.Count == 0 || translations is null)
        {
            return ink.Count == 0;
        }

        try
        {
            await translations.KeepAsync(ink, cancellationToken);
            logger.LogInformation("TRANSLATION {Verses} verses written on, and kept", ink.Count);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("TRANSLATION {Verses} verses not kept ({Kind}); yesterday’s document stays on the tablet", ink.Count, ex.GetType().Name);
            return false;
        }
    }

    private (IReadOnlyList<PenNote> Notes, IReadOnlyList<VerseInk> Translated, bool Placed) Read(RemarkableDoc? doc, DateOnly date)
    {
        if (doc is null || doc.Written.Count == 0)
        {
            return ([], [], true);
        }

        if (printed.ShownOn(date) is { } reading)
        {
            var pages = doc.Written.Where(page => page.Page is not null).Select(page => new PenPage(page.Page!.Value, OnThePage(page.Ink))).ToList();
            return (PenReader.Read(reading, pages), TranslationReader.Read(reading, pages), true);
        }

        // This phone didn't print it, or was reset since.
        var placed = !doc.Written.Any(page => page.Page >= WithoutReadings);
        if (!placed)
        {
            logger.LogWarning("PEN NOTES yesterday’s pages can’t be placed; the document stays on the tablet");
        }

        return ([], [], placed);
    }

    // The tablet counts from the middle of the page, in units of its own.
    private static IReadOnlyList<PenStroke> OnThePage(InkPage ink)
    {
        const float Point = (float)InkOnPdf.PointsPerUnit;
        const float Middle = RemarkablePage.Width / 2f;
        return
        [
            .. ink.Strokes.Select(stroke => new PenStroke([.. stroke.Points.Select(point => new PenPoint(Middle + point.X * Point, point.Y * Point))], stroke.Width * Point, Packed(stroke.Color), stroke.IsHighlighter)),
            .. ink.Highlights.Select(box => new PenStroke(
                [new PenPoint(Middle + (float)box.X * Point, (float)(box.Y + box.Height / 2) * Point), new PenPoint(Middle + (float)(box.X + box.Width) * Point, (float)(box.Y + box.Height / 2) * Point)],
                (float)box.Height * Point, Packed(box.Color), IsHighlighter: true)),
        ];
    }

    private static uint Packed(InkColor color) => (uint)((color.R << 16) | (color.G << 8) | color.B);
}
