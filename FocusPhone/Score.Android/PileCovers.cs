using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Podcasts;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// The covers of Discover's pile, kept in the app's own files (<c>pile-covers/</c>) so the pile draws them as Music
/// draws its own. Looked for once per pick, one pick at a time, as the pile opens; a look that found nothing is tried
/// again after a week (<see cref="PickCoverBook"/>), and a pile's covers go when the pile does.
/// One line a pass, counts only (<c>PILE COVERS 4 found, 1 missing, 0 failed</c>).
/// </summary>
internal sealed class PileCovers(Context context)
{
    private readonly string folder = Path.Combine(context.FilesDir!.AbsolutePath, "pile-covers");
    private readonly PickCoverFinder finder = new(HeadHttp.Shared, new PodcastSearchClient(
        HeadHttp.Shared, line => HeadLog.Warn("Podcasts", line)));
    private readonly Lock gate = new();
    private PickCoverBook? book;
    private bool running;

    private string BookFile => Path.Combine(folder, "book.json");

    public PickCover? Find(string key)
    {
        lock (gate)
        {
            book ??= Load();
            return book.Find(key);
        }
    }

    /// <summary>The cover's file on this phone, or null.</summary>
    public string? FileOf(string key) => Find(key)?.File is { } name ? Path.Combine(folder, name) : null;

    /// <summary>Looks for every pick still without a cover, then calls <paramref name="changed"/> once if any was found.
    /// One pass at a time; a pass already running is left to finish.</summary>
    public void Fill(IReadOnlyList<Recommendation> picks, Action changed)
    {
        lock (gate)
        {
            if (running)
            {
                return;
            }

            running = true;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await FillAsync(picks, changed);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                HeadLog.Quiet("Discover", "PILE COVERS pass failed", e);
            }
            finally
            {
                lock (gate)
                {
                    running = false;
                }
            }
        });
    }

    private async Task FillAsync(IReadOnlyList<Recommendation> picks, Action changed)
    {
        Directory.CreateDirectory(folder);
        int found = 0, missing = 0, failed = 0;
        var keys = picks.Select(Discoveries.Key).ToList();
        PickCoverBook current;
        lock (gate)
        {
            book ??= Load();
            var kept = book.KeepOnly(keys);
            foreach (var gone in book.Dropped(kept))
            {
                File.Delete(Path.Combine(folder, gone));
            }

            book = kept;
            current = book;
        }

        foreach (var pick in picks)
        {
            var key = Discoveries.Key(pick);
            var now = DateTimeOffset.UtcNow;
            if (!current.NeedsLook(key, now))
            {
                continue;
            }

            var look = await finder.FindAsync(pick, CancellationToken.None);
            if (!look.Answered)
            {
                failed++;
                continue; // nobody could be asked; that is not "it has no cover"
            }

            string? name = null;
            if (look.Picture is { } bytes)
            {
                name = $"{Hash(key)}.jpg";
                var path = Path.Combine(folder, name);
                await File.WriteAllBytesAsync(path + ".part", bytes);
                File.Move(path + ".part", path, overwrite: true);
                CoverCache.Forget(path);
                found++;
            }
            else
            {
                missing++;
            }

            lock (gate)
            {
                book = book!.With(key, new PickCover(name, look.Songs, look.Released, look.Album, now));
                current = book;
                File.WriteAllText(BookFile, PickCoverBookCodec.Write(book));
            }
        }

        if (found + missing + failed > 0)
        {
            HeadLog.Info("Discover", $"PILE COVERS {found} found, {missing} missing, {failed} failed");
        }

        if (found + missing > 0)
        {
            changed();
        }
    }

    private PickCoverBook Load() =>
        File.Exists(BookFile) ? PickCoverBookCodec.Read(File.ReadAllText(BookFile)) : PickCoverBook.Empty;

    // FNV-1a: a stable file name that says nothing about the pick.
    private static string Hash(string key)
    {
        var hash = 2166136261u;
        foreach (var ch in key)
        {
            hash = (hash ^ ch) * 16777619u;
        }

        return hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
    }
}
