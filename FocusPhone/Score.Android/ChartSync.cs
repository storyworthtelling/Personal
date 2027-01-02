using Codex.Domain.Charts;
using Codex.Infrastructure.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// Backs every chart up to a "Score charts" folder in My Drive and brings back what this phone lacks (the rule is
/// <see cref="ChartBackup"/>). A pass runs once when Score opens and again a little after a chart is made or changed, so a run
/// of corrections goes up once. Best effort: without Google sign-in or on any failure the phone keeps its charts, says one
/// line in the log, and the next pass tries again.
/// </summary>
internal static class ChartSync
{
    private const string JsonType = "application/json"; // not copy: a MIME type

    private static readonly PassQueue Passes = new(PassAsync, TimeSpan.FromSeconds(10));
    private static int opened;

    // The shelf to tell when a pass brought a chart back, held weakly so one gone with its Activity isn't kept.
    private static WeakReference<ChartShelf>? watcher;

    /// <summary>Names the shelf to tell, the latest winning, and asks for the process's first pass.</summary>
    public static void OnOpen(ChartShelf shelf)
    {
        watcher = new WeakReference<ChartShelf>(shelf);
        if (Interlocked.Exchange(ref opened, 1) == 0)
        {
            Request();
        }
    }

    public static void Request() => _ = Passes.Request();

    private static async Task PassAsync()
    {
        try
        {
            using var database = MusicDatabase.Open(global::Android.App.Application.Context);
            var outcome = await new ChartBackupRun(
                    database.Catalog.Charts, new MarkedDriveFolder(new Storyworthtelling.Voice.DriveFolder(ChartBackup.FolderName, ChartBackup.FolderMark, NameIsOurs: true), JsonType, "a chart"))
                .RunAsync(CancellationToken.None);
            if (outcome.Failed > 0)
            {
                HeadLog.Warn("Chart", outcome.Line());
            }
            else if (outcome.Uploaded > 0 || outcome.Restored > 0)
            {
                HeadLog.Info("Chart", outcome.Line());
            }

            if (outcome.Restored > 0 && watcher?.TryGetTarget(out var shelf) == true)
            {
                shelf.Recount();
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Chart", "CHARTS backup failed", e);
        }
    }
}
