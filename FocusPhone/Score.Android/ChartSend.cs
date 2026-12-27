using Android.OS;
using Codex.ChartPaper;
using Codex.Domain.Charts;
using Codex.Domain.Diagnostics;
using Codex.Domain.Music;
using Codex.Tablet;
using Codex.Ui;
using Score.Google;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Remarkable;

namespace Score;

/// <summary>A chart, or a published score as it is (board 14), on its way to the reMarkable, one at a time and kept outside every screen, so leaving doesn't stop it.</summary>
internal static class ChartSend
{
    // The upload's own limit, and time to set the pages first.
    private static readonly TimeSpan Longest = RemarkableLimits.Timeout + TimeSpan.FromMinutes(1);
    private static readonly Handler Main = new(Looper.MainLooper!);

    /// <summary>What was asked for, and how it went: still sending, sent, or why not.</summary>
    internal sealed record State(
        Track Track, SongChart? Chart, Task<Lyrics> Words, IReadOnlyList<TabletPart> Parts, string? Published = null, bool Sending = true, bool Sung = false,
        string? Problem = null)
    {
        /// <summary>The page's line about it: on its way, or where it is now.</summary>
        public string Said => Sending ? TabletPages.Sending
            : Chart is { } made ? TabletPages.Sent(Parts, Sung, Sketch.Is(made))
            : PublishedWords.OnTheTablet;

        public string NotSent => Chart is null ? PublishedWords.NotSent(Track.DisplayTitle) : TabletPages.NotSent(Track.DisplayTitle);
    }

    public static TabletPairing Pairing { get; } =
        new(new DeviceAccountTokenProvider().GetAccessToken, () => !string.IsNullOrEmpty(MusicSettingsStore.GoogleAccountEmail), "Score");

    /// <summary>The send going on, or the last one. Read and set on the main thread.</summary>
    public static State? Current { get; private set; }

    /// <summary>Raised on the main thread.</summary>
    public static event Action? Changed;

    /// <param name="words">The song's words, which may still be on their way.</param>
    public static void Start(Track track, SongChart chart, Task<Lyrics> words, IReadOnlyList<TabletPart> parts) =>
        Again(new State(track, chart, words, parts));

    /// <param name="pages">Where the published score's PDF is.</param>
    public static void StartPublished(Track track, string pages) => Again(new State(track, null, Task.FromResult(Lyrics.None), [], pages));

    public static void Again(State asked)
    {
        if (Current is { Sending: true })
        {
            return;
        }

        Current = asked with { Sending = true, Problem = null };
        Changed?.Invoke();
        var action = TapWatch.Action(ScoreKeyActions.SendChart, Longest);
        _ = Task.Run(async () =>
        {
            var sung = false;
            string? problem = null;
            try
            {
                string done;
                if (asked.Chart is { } chart)
                {
                    var words = await asked.Words;
                    sung = words.Timed;
                    var bound = ChartDocument.Bind(chart, words, asked.Track.DisplayTitle, asked.Track.DisplayArtist, asked.Parts);
                    using var pdf = new MemoryStream(bound.Pdf);
                    await Pairing.DeliverToRoot(asked.Track.DisplayTitle, pdf, pdf.Length);
                    done = TabletPages.Log(asked.Parts.Count, bound.Pages, bound.Pdf.Length);
                }
                else
                {
                    await using var pages = File.OpenRead(asked.Published!);
                    await Pairing.DeliverToRoot(asked.Track.DisplayTitle, pages, pages.Length);
                    done = PublishedWords.LogSent(pages.Length);
                }
                action.Succeeded();
                AudioDiagnostics.LogInfo("Chart", done);
            }
            catch (Exception e)
            {
                action.Failed(e.GetType().Name);
                AudioDiagnostics.LogWarning("Chart", "Sending a chart to the reMarkable failed", e);
                problem = PlainError.Describe(e, "reMarkable");
            }

            Main.Post(() =>
            {
                Current = asked with { Sending = false, Sung = sung, Problem = problem };
                Changed?.Invoke();
            });
        });
    }

    /// <summary>Lets go of one that failed, once it has been said.</summary>
    public static void PutAway() => Current = null;
}
