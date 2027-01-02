using Android.Content;
using Android.OS;
using Codex.Domain.Diagnostics;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Score.Google;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Google.Android;

namespace Score;

/// <summary>
/// Bringing a YouTube Music library over from a Google Takeout export in Drive: found and counted, then added when asked.
/// It is kept here, outside every screen, so leaving the page loses nothing. Everything but the work itself is on the main
/// thread.
/// </summary>
internal static class YouTubeMusicImportJob
{
    private const string Tag = "YouTubeMusic"; // not copy: a log source

    private static readonly Handler Main = new(Looper.MainLooper!);

    /// <summary>What went in, so that and nothing else can be taken back out.</summary>
    internal sealed record Taken(YouTubeMusicImport Import, IReadOnlyList<string> SongIds);

    internal sealed record State(string Working = "", string Problem = "", YouTubeMusicImport? Found = null, Taken? Added = null);

    public static State Current { get; private set; } = new();

    /// <summary>The page has something new to say.</summary>
    public static event Action? Changed;

    public static void Find(Context context)
    {
        if (Current.Working.Length > 0)
        {
            return;
        }

        var app = context.ApplicationContext!;
        var action = TapWatch.Action(ScoreKeyActions.YouTubeImport, TimeSpan.FromMinutes(10));
        Show(new("Looking for your export in Drive…"));
        _ = Task.Run(async () =>
        {
            try
            {
                var tokens = new DeviceAccountTokenProvider();
                var files = await new DriveMusicClient(tokens).ListTakeoutAsync(CancellationToken.None);
                var export = TakeoutArchives.Newest(files, file => new BlockStream(new DriveSeekableStream(
                    file.Id, file.Size, tokens.GetAccessToken, DeviceAccountTokens.ForgetEverywhere, HeadHttp.Shared)), CancellationToken.None);
                if (export is null)
                {
                    HeadLog.Info(Tag, $"YOUTUBE IMPORT no list in {files.Count} files"); // not copy: a log line
                    Say(new(Problem: "There’s no Google Takeout export with a YouTube Music library in Drive. Make one at " +
                        "takeout.google.com with music library songs and playlists selected, sent to Drive."));
                    action.Failed("no export"); // not copy: a log line
                    return;
                }

                Say(new("Asking YouTube about the songs…"));
                const string prefix = YouTubeMusicCatalogClient.IdPrefix;
                var answers = YouTubeMusicAccess.Key(app) is { } key
                    ? await YouTubeMusicAccess.Catalog(key).LookUpManyAsync(YouTubeMusicImport.Ids(export, prefix), CancellationToken.None)
                    : new Dictionary<string, StreamLookup>();
                var found = YouTubeMusicImport.Plan(
                    export, prefix,
                    answers.Where(answer => answer.Value.Answered).ToDictionary(answer => answer.Key, answer => answer.Value.Track),
                    Saved(app).Load().Select(track => track.Id).ToHashSet(StringComparer.Ordinal), new PlaylistStore(app).Load());
                HeadLog.Info(Tag, found.Log());
                Say(new(Found: found));
                action.Succeeded();
            }
            catch (Exception e)
            {
                HeadLog.Quiet(Tag, "YOUTUBE IMPORT not read", e); // not copy: a log line
                Say(new(Problem: "Couldn’t read the export: " + PlainError.Describe(e, "Google Drive")));
                action.Failed(e.GetType().Name);
            }
        });
    }

    public static void Add(Context context)
    {
        if (Current is not { Working: "", Found: { IsEmpty: false } found })
        {
            return;
        }

        var app = context.ApplicationContext!;
        Show(new("Adding them to Music…"));
        Work(() => Saved(app).AddAll(found.Songs), "add", ids =>
        {
            // On the main thread, where every other change to the playlists is made.
            var store = new PlaylistStore(app);
            store.Save([.. store.Load(), .. found.Playlists]);
            Show(new(Added: new(found, ids)));
            StreamingService.SayLibraryBrought();
        }, new(Found: found));
    }

    public static void Undo(Context context)
    {
        if (Current is not { Working: "", Added: { } added })
        {
            return;
        }

        var app = context.ApplicationContext!;
        Show(new("Taking them back out…"));
        Work(() =>
        {
            Saved(app).Remove(added.SongIds);
            return added.SongIds;
        }, "undo", _ =>
        {
            var gone = added.Import.Playlists.Select(list => list.Id).ToHashSet(StringComparer.Ordinal);
            var store = new PlaylistStore(app);
            store.Save([.. store.Load().Where(list => !gone.Contains(list.Id))]);
            Show(new(Found: added.Import));
            StreamingService.SayLibraryBrought();
        }, new(Added: added));
    }

    private static void Work(Func<IReadOnlyList<string>> write, string what, Action<IReadOnlyList<string>> then, State before) => Task.Run(() =>
    {
        try
        {
            var ids = write();
            HeadLog.Info(Tag, $"YOUTUBE IMPORT {what}: {ids.Count} songs"); // not copy: a log line
            Main.Post(() => then(ids));
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, $"YOUTUBE IMPORT {what} failed", e); // not copy: a log line
            Say(before with { Problem = "Couldn’t change the library: " + PlainError.Describe(e, "the phone") });
        }
    });

    private static SavedStreamTracksStore Saved(Context app) => new(app, YouTubeMusicStreaming.Saved);

    private static void Say(State state) => Main.Post(() => Show(state));

    private static void Show(State state)
    {
        Current = state;
        Changed?.Invoke();
    }
}
