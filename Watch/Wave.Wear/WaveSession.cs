using Android.Content;
using Watch.Domain.Keys;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Logs;
using Watch.Domain.Wave.Sources;

namespace Wave.Wear;

/// <summary>
/// What Wave holds for the life of its process (P14 C3), in memory and nowhere else: where to fetch the items asked about
/// (<see cref="HeldSources"/>), the library's words, the phone's last report and the two queues, what the watch heard and has
/// not yet told Score, the one token source, Wave's own log lines until Score takes them, and the one sentence the last act
/// left to say. A process that ends forgets it
/// all, and the next one asks again. Nothing here is written down or logged.
/// </summary>
internal static class WaveSession
{
    private static readonly Lock Gate = new();
    private static WatchTokenSource? tokens;
    private static string? said;
    private static DateTimeOffset? libraryCheckedAt;
    private static bool tempoOn;
    private static int? cadence;
    private static HeldCue? beatCue;

    public static HeldSources Sources { get; } = new();

    /// <summary>Wave's own log lines, held in memory until Score takes them (P14 C4, <see cref="WaveLogRelay"/>).</summary>
    public static WristLogRing Logs { get; } = new WristLogRing();

    public static HeldLibrary Library { get; } = new();

    public static HeldPlayback Playback { get; } = new();

    public static SignalBatches Signals { get; } = new(NewAct);

    public static ScoreLink Link => ScoreLink.Shared;

    /// <summary>
    /// Items Score named no whereabouts for this session (it plays only through the phone, or the phone has none): not asked
    /// about again ahead of time, though a start still asks.
    /// </summary>
    public static System.Collections.Concurrent.ConcurrentDictionary<string, bool> Unfetchable { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Browse's pages (P14 C4), by an opaque name of the wrist's own: where each leads and the list it was opened from. A screen
    /// is handed only the name, so no artist, title or search ever goes to the system to keep; a process that ends forgets them,
    /// and a screen whose name is gone opens on Browse's first page. Capped (<see cref="BrowsePages{TPage}.Most"/>), since a
    /// screen the system ends without finishing never forgets its own.
    /// </summary>
    public static BrowsePages<BrowseStep> Steps { get; } = new();

    /// <summary>When the library's editions were last looked at (<see cref="LibraryRefresh.Due"/>), or null.</summary>
    public static DateTimeOffset? LibraryCheckedAt
    {
        get
        {
            lock (Gate)
            {
                return libraryCheckedAt;
            }
        }
        set
        {
            lock (Gate)
            {
                libraryCheckedAt = value;
            }
        }
    }

    /// <summary>
    /// Whether the music on this watch follows the owner's steps (P14 C5, W-6.1.9), turned on and off on Match your steps and
    /// held in memory only: a process that ends forgets it, and the tempo is the track's own again.
    /// </summary>
    public static bool TempoOn
    {
        get
        {
            lock (Gate)
            {
                return tempoOn;
            }
        }
        set
        {
            lock (Gate)
            {
                tempoOn = value;
            }
        }
    }

    /// <summary>
    /// Beat's last good beat (P14 D4, <c>beat/tempo</c>), on the clock since boot, kept by <see cref="BeatTempoReceiver"/>: while
    /// it is fresh (<see cref="TempoLead.Fresh"/>) the music follows it, whether or not Match your steps is on. In memory only.
    /// </summary>
    public static HeldCue? BeatCue
    {
        get
        {
            lock (Gate)
            {
                return beatCue;
            }
        }
        set
        {
            lock (Gate)
            {
                beatCue = value;
            }
        }
    }

    /// <summary>The steps a minute last counted while the tempo followed them, for Match your steps to say, or null.</summary>
    public static int? Cadence
    {
        get
        {
            lock (Gate)
            {
                return cadence;
            }
        }
        set
        {
            lock (Gate)
            {
                cadence = value;
            }
        }
    }

    /// <summary>The sentence the last act left for Now playing's quiet line, or null.</summary>
    public static string? Said
    {
        get
        {
            lock (Gate)
            {
                return said;
            }
        }
        set
        {
            lock (Gate)
            {
                said = value;
            }
        }
    }

    // The sign-in observed in use (P14 C4): each route's outcome said once, then at 10, 100 …, by route and outcome only.
    private static readonly TokenRoutes Routes = new TokenRoutes(
        seen => WaveLog.Info(KeyLogLines.Route(seen)),
        letGo => WaveLog.Warn(KeyLogLines.LetGo(letGo)));

    /// <summary>The one token source (A83): the watch's own account first, the phone's handover second.</summary>
    public static WatchTokenSource Tokens(Context context)
    {
        lock (Gate)
        {
            var application = context.ApplicationContext ?? context;
            return tokens ??= new WatchTokenSource(new WatchGoogleAccount(application), new ScoreKeys(application), () => DateTimeOffset.UtcNow, Routes);
        }
    }

    /// <summary>A name of the wrist's own for a control, a batch or a sitting (1–64 of a–z 0–9 -).</summary>
    public static string NewAct() => "w-" + Guid.NewGuid().ToString("n")[..16];
}

/// <summary>One page of browse as the wrist holds it: where it leads, and the songs or episodes of the list it was opened from.</summary>
internal sealed record BrowseStep(BrowseTarget Target, IReadOnlyList<string> List);
