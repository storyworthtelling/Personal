using Codex.Domain.Charts;
using Codex.Infrastructure.Storage;

namespace Codex.Infrastructure.Music;

/// <summary>What one pass moved, counted; one log line, never a song.</summary>
public sealed record ChartBackupOutcome(int Uploaded, int Restored, int Failed)
{
    public string Line() => $"CHARTS backup: {Uploaded} up, {Restored} back, {Failed} failed";
}

/// <summary>
/// One backup pass over the charts (<see cref="ChartBackup"/>). A chart that fails is counted and the rest still go; the
/// listing failing throws, since nothing can be planned without it.
/// </summary>
public sealed class ChartBackupRun(ChartStore store, IMarkedFolder drive)
{
    public async Task<ChartBackupOutcome> RunAsync(CancellationToken cancellationToken)
    {
        var listed = await drive.ListAsync(cancellationToken);
        var names = listed.ToDictionary(file => file.Id, file => file.Name, StringComparer.Ordinal);
        var plan = ChartBackup.Plan(store.Kept(), listed.Select(file => ChartBackup.FromMarks(file.Id, file.Marks, file.Md5)).OfType<DriveChart>());
        foreach (var copy in plan.Settled)
        {
            store.Backed(copy.SongId, copy.Md5);
        }

        int uploaded = 0, restored = 0, failed = 0;
        foreach (var (song, id) in plan.Create.Select(kept => (kept.Copy.SongId, (string?)null))
            .Concat(plan.Replace.Select(backup => (backup.Copy.SongId, (string?)backup.Id))))
        {
            if (await TryAsync(() => SendAsync(song, id, cancellationToken)))
                uploaded++;
            else
                failed++;
        }

        foreach (var backup in plan.Restore)
        {
            if (await TryAsync(async () => store.Restore(
                    backup.Copy,
                    await drive.DownloadAsync(backup.Id, cancellationToken),
                    ChartBackup.NameFrom(names[backup.Id], backup.Copy.SongId),
                    backup.InPlaceOf)))
                restored++;
            else
                failed++;
        }

        return new(uploaded, restored, failed);
    }

    // The chart as it is now, which may be newer than the plan; what is marked as agreed is what was sent.
    private async Task<bool> SendAsync(string song, string? id, CancellationToken cancellationToken)
    {
        if (store.ToSend(song) is not { } sending)
        {
            return false;
        }

        using var content = new MemoryStream(sending.Text);
        var marks = ChartBackup.Marks(sending.Copy);
        if (id is null)
        {
            await drive.CreateAsync(ChartBackup.DriveName(sending.Name, song), marks, content, cancellationToken);
        }
        else
        {
            await drive.ReplaceAsync(id, sending.Name is null ? null : ChartBackup.DriveName(sending.Name, song), marks, content, cancellationToken);
        }

        store.Backed(song, sending.Copy.Md5);
        return true;
    }

    // One chart's failure is counted where it happened; cancellation still ends the pass.
    private static async Task<bool> TryAsync(Func<Task<bool>> step)
    {
        try
        {
            return await step();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException
            or global::Google.GoogleApiException)
        {
            return false;
        }
    }
}
