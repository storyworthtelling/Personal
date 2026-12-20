using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Calendar;
using Google.Apis.Drive.v3;
using Microsoft.Extensions.DependencyInjection;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace Foreword.Android;

/// <summary>
/// This month's picture for Today's wall calendar (owner's ruling, Dec 2026): painted on the phone
/// once a month, from the month's calendar, the first time Today opens or a morning runs in it, and a
/// try that failed waits six hours before the next. The Gemini key is the shared vault's, read for
/// the one call and never kept. Until a month is painted the season's picture stays up.
/// </summary>
internal static class MonthPictures
{
    public const string NoticeKey = "month-picture"; // not copy: a notice key

    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public static MonthPictureShelf Shelf { get; } =
        new(Path.Combine(FileSystem.AppDataDirectory, "calendar")); // not copy: a folder name

    /// <summary>The picture Today hangs: this month's painting, or the season's.</summary>
    public static string PictureFor(DateOnly today) =>
        Shelf.PathFor(today) ?? Seasons.Picture(Seasons.Of(today.Month));

    /// <summary>Paints this month's picture when it is due. True when a new picture was kept. Never throws.</summary>
    public static async Task<bool> RunIfDueAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        if (!CredentialStore.IsGoogleConfigured)
        {
            return false;
        }

        if (Shelf.PathFor(today) is not null)
        {
            CredentialStore.MonthPicturePainted = MonthPictureSchedule.Month(today);
        }

        if (!MonthPictureSchedule.Due(today, CredentialStore.MonthPicturePainted, CredentialStore.MonthPictureTried, DateTimeOffset.UtcNow)
            || !await OneAtATime.WaitAsync(0, cancellationToken))
        {
            return false;
        }

        try
        {
            CredentialStore.MonthPictureTried = DateTimeOffset.UtcNow;
            var geminiKey = await GeminiKeyAsync(services, cancellationToken);
            var run = new MonthPictureRun(
                services.GetRequiredService<IGoogleCalendarClient>(),
                services.GetRequiredService<IMonthSubjectReader>(),
                new GeminiMonthPainter(services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(GeminiMonthPainter)), () => geminiKey, Storyworthtelling.Maui.Health.MauiCredentialHealth.Store()),
                Shelf,
                new DriveBackup(services),
                line => MauiLog.Current?.Write("Calendar", Microsoft.Extensions.Logging.LogLevel.Information, line, null));
            var outcome = await run.RunAsync(today, cancellationToken);

            CredentialStore.MonthPictureProblem = outcome.Painted ? string.Empty : MonthPictureSchedule.Month(today) + "|" + outcome.Why;
            if (outcome.Painted)
            {
                CredentialStore.MonthPicturePainted = MonthPictureSchedule.Month(today);
            }

            return outcome.Painted;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Calendar", Microsoft.Extensions.Logging.LogLevel.Warning, "MONTH PICTURE try failed", exception);
            CredentialStore.MonthPictureProblem = MonthPictureSchedule.Month(today) + "|" + Storyworthtelling.Diagnostics.PlainError.Describe(exception, "Foreword");
            return false;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>Why this month's picture is not up yet, or null when there is nothing to say.</summary>
    public static string? Problem(DateOnly today)
    {
        var kept = CredentialStore.MonthPictureProblem;
        var month = MonthPictureSchedule.Month(today) + "|";
        return kept.StartsWith(month, StringComparison.Ordinal) && Shelf.PathFor(today) is null ? kept[month.Length..] : null;
    }

    private static async Task<string?> GeminiKeyAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var vault = await services.GetRequiredService<SecretsVaultService>().LoadAsync(cancellationToken);
        return vault.Status == SecretsVaultStatus.Loaded ? vault.Vault.Gemini.ApiKey : null;
    }

    /// <summary>Each month's picture in a plain "Foreword calendar pictures" folder in My Drive, marked with its month.</summary>
    private sealed class DriveBackup(IServiceProvider services) : IMonthPictureBackup
    {
        private const string FolderName = "Foreword calendar pictures";
        private const string MonthMark = "forewordMonth"; // not copy: a Drive app property
        private const string PngType = "image/png"; // not copy: a MIME type

        public async Task<byte[]?> Find(string month, CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            var folder = await FolderAsync(drive, create: false, cancellationToken);
            if (folder is null)
            {
                return null;
            }

            var found = await DrivePaging.ListFilesAsync(
                drive, DriveQuery.And(DriveQuery.InFolder(folder), DriveQuery.AppPropertyIs(MonthMark, month)), "id", 1, cancellationToken);
            if (found.Count == 0)
            {
                return null;
            }

            using var stream = new MemoryStream();
            var progress = await drive.Files.Get(found[0].Id).DownloadAsync(stream, cancellationToken);
            return progress.Exception is null ? stream.ToArray() : throw new IOException("Drive could not read the month’s picture.", progress.Exception);
        }

        public async Task Keep(string month, byte[] picture, CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            var folder = await FolderAsync(drive, create: true, cancellationToken);
            using var content = new MemoryStream(picture);
            var upload = drive.Files.Create(
                new DriveFile { Name = month + ".png", Parents = [folder!], AppProperties = new Dictionary<string, string> { [MonthMark] = month } },
                content,
                PngType);
            upload.Fields = "id";
            var result = await upload.UploadAsync(cancellationToken);
            if (result.Exception is not null)
            {
                throw new IOException("Drive did not take the month’s picture.", result.Exception);
            }
        }

        private async Task<DriveService> ServiceAsync() =>
            Storyworthtelling.Google.Android.GoogleDrive.Service(
                await services.GetRequiredService<Foreword.Infrastructure.Google.IGoogleAccessTokenProvider>().GetAccessToken(), "Foreword");

        private static async Task<string?> FolderAsync(DriveService drive, bool create, CancellationToken cancellationToken)
        {
            var found = await DrivePaging.ListFilesAsync(
                drive,
                DriveQuery.And(DriveQuery.InFolder("root"), DriveQuery.FoldersOnly, DriveQuery.NameIs(FolderName)),
                "id",
                1,
                cancellationToken);
            if (found.Count > 0 || !create)
            {
                return found.Count > 0 ? found[0].Id : null;
            }

            var make = drive.Files.Create(new DriveFile { Name = FolderName, MimeType = DriveQuery.FolderMimeType, Parents = ["root"] });
            make.Fields = "id";
            return (await make.ExecuteAsync(cancellationToken)).Id;
        }
    }
}
