using System.Text.Json;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Google.Apis.Drive.v3;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>A sheet in the owner's Drive.</summary>
public sealed record PlanSheet(string Id, string Name);

/// <summary>Which sheet is the reading plan. No sheet and not off means Foreword may look for one.</summary>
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

/// <summary>The sheets in the owner's Drive, read only.</summary>
public interface IPlanSheets
{
    /// <summary>Every sheet whose name says it is a reading plan, the newest changed first.</summary>
    Task<IReadOnlyList<PlanSheet>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The sheet's first page as comma-separated text.</summary>
    Task<string> ReadAsync(string id, CancellationToken cancellationToken);
}

public sealed class DrivePlanSheets(Func<CancellationToken, Task<DriveService>> service) : IPlanSheets
{
    // not copy: a media type
    private const string SheetType = "application/vnd.google-apps.spreadsheet";

    public async Task<IReadOnlyList<PlanSheet>> ListAsync(CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        // Drive matches a name's words from their start and may not split one at an underscore, so the names are read here.
        var files = await DrivePaging.ListFilesAsync(
            drive, DriveQuery.And(DriveQuery.MimeTypeIs(SheetType), "trashed=false"), "id,name", 200, cancellationToken, "modifiedTime desc"); // not copy: a query
        return [.. files.Where(file => ReadingPlanSheet.IsPlan(file.Name)).Select(file => new PlanSheet(file.Id, file.Name))];
    }

    public async Task<string> ReadAsync(string id, CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        using var stream = new MemoryStream();
        // The downloader reports a failure in what it returns rather than throwing.
        var progress = await drive.Files.Export(id, "text/csv").DownloadAsync(stream, cancellationToken); // not copy: a media type
        return progress.Exception is { } failure
            ? throw new IOException("Drive couldn’t read the reading plan.", failure)
            : System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>
/// The reading plan, read from its sheet each morning so a change there is on the next page, with the last copy that read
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

    private sealed record Kept(string Id, string Csv);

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
                var csv = await sheets.ReadAsync(sheet.Id, cancellationToken);
                if (Covers(csv, sheet, date))
                {
                    Keep(sheet, csv);
                    choose(new PlanChoice(sheet));
                    logger.LogInformation("READING PLAN found");
                    return (sheet, ReadingPlanSheet.DayOn(csv, sheet.Name, date));
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("READING PLAN not looked for ({Kind})", ex.GetType().Name);
        }

        return null;
    }

    private static bool Covers(string csv, PlanSheet sheet, DateOnly date) =>
        Enumerable.Range(0, DaysAhead + 1).Any(ahead => ReadingPlanSheet.DayOn(csv, sheet.Name, date.AddDays(ahead)) is not null);

    private async Task<string?> ReadAsync(PlanSheet sheet, CancellationToken cancellationToken)
    {
        try
        {
            var csv = await sheets.ReadAsync(sheet.Id, cancellationToken);
            Keep(sheet, csv);
            return csv;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var kept = LastCopy(sheet);
            logger.LogWarning("READING PLAN not read ({Kind}); {Copy}", ex.GetType().Name, kept is null ? "no copy kept" : "using the last copy");
            return kept;
        }
    }

    private void Keep(PlanSheet sheet, string csv)
    {
        try
        {
            var temporary = cachePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Kept(sheet.Id, csv)));
            File.Move(temporary, cachePath, overwrite: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning("READING PLAN copy not kept ({Kind})", ex.GetType().Name);
        }
    }

    private string? LastCopy(PlanSheet sheet)
    {
        try
        {
            return File.Exists(cachePath) && JsonSerializer.Deserialize<Kept>(File.ReadAllText(cachePath)) is { } kept && kept.Id == sheet.Id ? kept.Csv : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }
}
