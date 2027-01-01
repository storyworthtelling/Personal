using System.Text.Json;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Google.Apis.Download;
using Google.Apis.Drive.v3;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>A reading plan in the owner's Drive: a sheet, or the PDF a church published.</summary>
public sealed record PlanSheet(string Id, string Name);

/// <summary>A plan's rows as they were last read. The version says which PDF they came from; a sheet has none.</summary>
public sealed record PlanCopy(string Id, string Csv, string? Version = null);

/// <summary>Which sheet or PDF is the reading plan. None and not off means Foreword may look for one.</summary>
public sealed record PlanChoice(PlanSheet? Sheet = null, bool Off = false)
{
    public static PlanChoice Read(string json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? new PlanChoice() : JsonSerializer.Deserialize<PlanChoice>(json) ?? new PlanChoice();
        }
        catch (JsonException)
        {
            return new PlanChoice();
        }
    }

    public string Write() => JsonSerializer.Serialize(this);
}

/// <summary>The plans in the owner's Drive, read only.</summary>
public interface IPlanSheets
{
    /// <summary>Every PDF laid out as a reading plan, then every sheet or PDF named one, the newest changed first.</summary>
    Task<IReadOnlyList<PlanSheet>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The plan as comma-separated rows; <paramref name="kept"/> again when it is a PDF that hasn't changed since.</summary>
    Task<PlanCopy> ReadAsync(string id, PlanCopy? kept, CancellationToken cancellationToken);
}

public sealed class DrivePlanSheets(Func<CancellationToken, Task<DriveService>> service) : IPlanSheets
{
    // not copy: media types
    private const string SheetType = "application/vnd.google-apps.spreadsheet";
    private const string PdfType = "application/pdf";

    // A published plan seldom has "reading plan" in its name, so Drive is asked for the PDFs that read like one: the parts
    // of the Bible and the days of the week as a plan shortens them, which a commentary or a scanned book doesn't have.
    private static readonly string LaidOutAsAPlan = DriveQuery.And(
        [DriveQuery.MimeTypeIs(PdfType), "trashed=false", // not copy: a query
            .. new[] { "psalm", "gospel", "mon", "tue", "wed", "thu", "fri" }.Select(word => $"fullText contains {DriveQuery.Literal(word)}")]); // not copy: a query

    public async Task<IReadOnlyList<PlanSheet>> ListAsync(CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        // Drive won't sort a search of what files say.
        var published = await DrivePaging.ListFilesAsync(drive, LaidOutAsAPlan, "id,name", 50, cancellationToken);
        // Drive matches a name's words from their start and may not split one at an underscore, so the names are read here.
        var files = await DrivePaging.ListFilesAsync(
            drive, DriveQuery.And($"({DriveQuery.MimeTypeIs(SheetType)} or {DriveQuery.MimeTypeIs(PdfType)})", "trashed=false"), "id,name", 200, cancellationToken, "modifiedTime desc"); // not copy: a query
        return [.. published.Concat(files.Where(file => ReadingPlanSheet.IsPlan(file.Name))).DistinctBy(file => file.Id).Select(file => new PlanSheet(file.Id, file.Name))];
    }

    public async Task<PlanCopy> ReadAsync(string id, PlanCopy? kept, CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        var asked = drive.Files.Get(id);
        asked.Fields = "mimeType,md5Checksum"; // not copy: field names
        var file = await asked.ExecuteAsync(cancellationToken);

        using var stream = new MemoryStream();
        if (file.MimeType != PdfType)
        {
            Landed(await drive.Files.Export(id, "text/csv").DownloadAsync(stream, cancellationToken)); // not copy: a media type
            return new PlanCopy(id, System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        }

        // A published plan is megabytes and seldom changes, so it is fetched and read once.
        var version = $"{ReadingPlanPdf.Reader}:{file.Md5Checksum}";
        if (kept?.Id == id && kept.Version == version)
        {
            return kept;
        }

        Landed(await drive.Files.Get(id).DownloadAsync(stream, cancellationToken));
        stream.Position = 0;
        return new PlanCopy(id, await Task.Run(() => ReadingPlanPdf.ToCsv(stream), cancellationToken), version);
    }

    // The downloader reports a failure in what it returns rather than throwing.
    private static void Landed(IDownloadProgress progress)
    {
        if (progress.Exception is { } failure)
        {
            throw new IOException("Drive couldn’t read the reading plan.", failure);
        }
    }
}

/// <summary>
/// The reading plan, read from its sheet or PDF each morning so a change there is on the next page, with the last copy that read
/// kept on the phone for a morning Drive can't be reached. With no sheet chosen, or once the chosen one's year is over,
/// the owner's phone looks for a plan that covers the days ahead; a phone that isn't the owner's only uses one it chose.
/// </summary>
public sealed class ReadingPlans(
    IPlanSheets sheets, Func<PlanChoice> choice, Action<PlanChoice> choose, Func<bool> mayLook, string cachePath, ILogger<ReadingPlans> logger) : IReadingPlan
{
    public const string FileName = "reading-plan.json"; // not copy: a file on the phone

    /// <summary>A plan is taken up this many days before its first, so Settings can ask for what it needs in time.</summary>
    private const int DaysAhead = 14;

    private readonly SemaphoreSlim gate = new(1, 1);
    private (DateOnly Date, string SheetId, PlanDay Day)? last;

    /// <summary>Takes this plan up if it has days Foreword can read; the plan in use stays when it hasn't.</summary>
    public async Task<bool> ChooseAsync(PlanSheet sheet, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var copy = await sheets.ReadAsync(sheet.Id, LastCopy(sheet), cancellationToken);
            if (!ReadingPlanSheet.HasDays(copy.Csv))
            {
                logger.LogWarning("READING PLAN not taken up: no days in it");
                return false;
            }

            Keep(copy);
            last = null;
            choose(new PlanChoice(sheet));
            return true;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<PlanDay?> ForAsync(DateOnly date, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var chosen = choice();
            if (chosen.Off)
            {
                return null;
            }

            // The Day and the prayer document ask on the same morning; the second gets the first's answer.
            if (last is { } known && known.Date == date && known.SheetId == chosen.Sheet?.Id)
            {
                return known.Day;
            }

            if (chosen.Sheet is { } sheet && await ReadAsync(sheet, cancellationToken) is { } csv)
            {
                if (ReadingPlanSheet.DayOn(csv, sheet.Name, date) is { } day)
                {
                    return Remember(date, sheet, day);
                }

                if (Covers(csv, sheet, date))
                {
                    return null;
                }
            }
            else if (chosen.Sheet is not null)
            {
                return null; // it couldn't be read this morning, which is no reason to pick another
            }

            return await LookAsync(date, chosen.Sheet, cancellationToken) is { } found ? Remember(date, found.Sheet, found.Day) : null;
        }
        finally
        {
            gate.Release();
        }
    }

    private PlanDay? Remember(DateOnly date, PlanSheet sheet, PlanDay? day)
    {
        last = day is null ? null : (date, sheet.Id, day);
        return day;
    }

    private async Task<(PlanSheet Sheet, PlanDay? Day)?> LookAsync(DateOnly date, PlanSheet? not, CancellationToken cancellationToken)
    {
        if (!mayLook())
        {
            return null;
        }

        try
        {
            foreach (var sheet in (await sheets.ListAsync(cancellationToken)).Where(sheet => sheet.Id != not?.Id).Take(8))
            {
                if (await TryAsync(sheet, cancellationToken) is { } copy && Covers(copy.Csv, sheet, date))
                {
                    Keep(copy);
                    choose(new PlanChoice(sheet));
                    logger.LogInformation("READING PLAN found");
                    return (sheet, ReadingPlanSheet.DayOn(copy.Csv, sheet.Name, date));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("READING PLAN not looked for ({Kind})", ex.GetType().Name);
        }

        return null;
    }

    // One file that won't open doesn't hide the plan behind it.
    private async Task<PlanCopy?> TryAsync(PlanSheet sheet, CancellationToken cancellationToken)
    {
        try
        {
            return await sheets.ReadAsync(sheet.Id, null, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("READING PLAN candidate not read ({Kind})", ex.GetType().Name);
            return null;
        }
    }

    private static bool Covers(string csv, PlanSheet sheet, DateOnly date) =>
        Enumerable.Range(0, DaysAhead + 1).Any(ahead => ReadingPlanSheet.DayOn(csv, sheet.Name, date.AddDays(ahead)) is not null);

    private async Task<string?> ReadAsync(PlanSheet sheet, CancellationToken cancellationToken)
    {
        var kept = LastCopy(sheet);
        try
        {
            var copy = await sheets.ReadAsync(sheet.Id, kept, cancellationToken);
            if (!ReferenceEquals(copy, kept))
            {
                Keep(copy);
            }

            return copy.Csv;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("READING PLAN not read ({Kind}); {Copy}", ex.GetType().Name, kept is null ? "no copy kept" : "using the last copy");
            return kept?.Csv;
        }
    }

    private void Keep(PlanCopy copy)
    {
        try
        {
            var temporary = cachePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(copy));
            File.Move(temporary, cachePath, overwrite: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning("READING PLAN copy not kept ({Kind})", ex.GetType().Name);
        }
    }

    private PlanCopy? LastCopy(PlanSheet sheet)
    {
        try
        {
            return File.Exists(cachePath) && JsonSerializer.Deserialize<PlanCopy>(File.ReadAllText(cachePath)) is { } kept && kept.Id == sheet.Id ? kept : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }
}
