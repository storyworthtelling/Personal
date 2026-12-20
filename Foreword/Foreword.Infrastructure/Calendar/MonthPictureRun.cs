using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using SkiaSharp;

namespace Foreword.Infrastructure.Calendar;

/// <summary>
/// Where each month's picture is kept on the phone: one file a month, shrunk to the width the wall
/// calendar draws it at and saved as WebP. Only this month's is offered; an older one is let go.
/// </summary>
public sealed class MonthPictureShelf(string folder)
{
    public const int Width = 900;
    private const int Quality = 82;

    public string? PathFor(DateOnly today)
    {
        var path = Path.Combine(folder, MonthPictureSchedule.FileName(today));
        return File.Exists(path) ? path : null;
    }

    /// <summary>Keeps <paramref name="picture"/> as this month's, and lets every other month's go. False when it will not open.</summary>
    public bool Keep(DateOnly today, byte[] picture)
    {
        // A codec first: SKBitmap.Decode throws on bytes it cannot name, where this wants a plain no.
        using var codec = SKCodec.Create(new SKMemoryStream(picture));
        using var decoded = codec is null ? null : SKBitmap.Decode(codec);
        if (decoded is null || decoded.Width == 0)
        {
            return false;
        }

        var height = (int)Math.Round(decoded.Height * (double)Width / decoded.Width);
        using var resized = decoded.Resize(new SKImageInfo(Width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var image = SKImage.FromBitmap(resized ?? decoded);
        using var data = image.Encode(SKEncodedImageFormat.Webp, Quality);

        Directory.CreateDirectory(folder);
        var name = MonthPictureSchedule.FileName(today);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path + ".part", data.ToArray());
        File.Move(path + ".part", path, overwrite: true);

        foreach (var old in Directory.GetFiles(folder, "month-*.webp").Where(file => Path.GetFileName(file) != name)) // not copy: a file pattern
        {
            File.Delete(old);
        }

        return true;
    }
}

/// <summary>
/// Paints this month's picture (owner's ruling, Dec 2026): a copy in Drive is taken back first; else
/// the month's entries go to Claude, which names a few plain subjects, and Gemini paints them in the
/// approved linocut. The picture is kept on the phone and backed up. One log line a try, outcome only.
/// </summary>
public sealed class MonthPictureRun(
    IGoogleCalendarClient calendar,
    IMonthSubjectReader subjects,
    IMonthPainter painter,
    MonthPictureShelf shelf,
    IMonthPictureBackup backup,
    Action<string> log)
{
    public async Task<MonthPictureOutcome> RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var month = MonthPictureSchedule.Month(today);

        var held = await Quietly(() => backup.Find(month, cancellationToken));
        if (held is not null && shelf.Keep(today, held))
        {
            log(MonthPictureLog.Restored);
            return new MonthPictureOutcome(true, string.Empty);
        }

        IReadOnlyList<string> titles;
        try
        {
            var first = new DateOnly(today.Year, today.Month, 1);
            var read = await calendar.GetEventsInRange(first, first.AddMonths(1).AddDays(-1));
            titles = MonthPictureFacts.Titles(today, read.Events);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return NotPainted("the calendar didn’t read");
        }

        var chosen = titles.Count == 0 ? [] : await subjects.Read(today, titles, cancellationToken);
        var painting = await painter.Paint(MonthPicturePrompt.For(today, chosen), cancellationToken);
        if (painting.Picture is null)
        {
            return NotPainted(painting.Why);
        }

        if (!shelf.Keep(today, painting.Picture))
        {
            return NotPainted("the picture didn’t open");
        }

        log(MonthPictureLog.Painted(chosen.Count));

        try
        {
            await backup.Keep(month, painting.Picture, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            log("MONTH PICTURE not backed up: " + exception.GetType().Name);
        }

        return new MonthPictureOutcome(true, string.Empty);
    }

    private MonthPictureOutcome NotPainted(string why)
    {
        log(MonthPictureLog.NotPainted(why));
        return new MonthPictureOutcome(false, why);
    }

    private static async Task<byte[]?> Quietly(Func<Task<byte[]?>> find)
    {
        try
        {
            return await find();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }
}
