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

/// <summary>A chart on its way to the reMarkable, one at a time and kept outside every screen, so leaving doesn't stop it.</summary>
internal static class ChartSend
{
    // The upload's own limit, and time to set the pages first.
    private static readonly TimeSpan Longest = RemarkableLimits.Timeout + TimeSpan.FromMinutes(1);
    private static readonly Handler Main = new(Looper.MainLooper!);

    /// <summary>What was asked for, and how it went: still sending, sent, or why not.</summary>
    internal sealed record State(
        Track Track, SongChart Chart, Task<Lyrics> Words, IReadOnlyList<TabletPart> Parts, bool Sending = true, bool Sung = false, string? Problem = null);

    public static TabletPairing Pairing { get; } =
        new(new DeviceAccountTokenProvider().GetAccessToken, () => !string.IsNullOrEmpty(MusicSettingsStore.GoogleAccountEmail), "Score");

    /// <summary>The send going on, or the last one. Read and set on the main thread.</summary>
    public static State? Current { get; private set; }

    /// <summary>Raised on the main thread.</summary>
    public static event Action? Changed;

    /// <param name="words">The song's words, which may still be on their way.</param>
    public static void Start(Track track, SongChart chart, Task<Lyrics> words, IReadOnlyList<TabletPart> parts) =>
        Again(new State(track, chart, words, parts));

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
                var words = await asked.Words;
                sung = words.Timed;
                var bound = ChartDocument.Bind(asked.Chart, words, asked.Track.DisplayTitle, asked.Track.DisplayArtist, asked.Parts);
                using var pdf = new MemoryStream(bound.Pdf);
                await Pairing.DeliverToRoot(asked.Track.DisplayTitle, pdf, pdf.Length);
                action.Succeeded();
                AudioDiagnostics.LogInfo("Chart", TabletPages.Log(asked.Parts.Count, bound.Pages, bound.Pdf.Length));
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
