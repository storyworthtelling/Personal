using Android.Content;
using Android.OS;
using AndroidX.Media3.DataSource;
using Codex.Infrastructure.Casting;
using Codex.Ui;
using Storyworthtelling.Cast;

namespace Score;

/// <summary>Score's playback service as the speakers reach it, on the main thread.</summary>
internal interface ISpeakerHost
{
    IDataSourceFactory Songs { get; }

    /// <summary>Puts what is on, from where it is, on the speaker.</summary>
    /// <param name="play">Plays it there even if it was paused.</param>
    void MoveTo(SpeakerStage stage, bool play);

    /// <summary>Takes it back to this phone at the same place, and says what it was and where.</summary>
    (string? Title, TimeSpan At) ComeHome(bool play);
}

/// <summary>Something went wrong with a speaker, waiting behind the dog-ear until it is answered or something else is chosen.</summary>
internal sealed record SpeakerNotice(SpeakerTrouble Trouble, Speaker Speaker, string? Song, TimeSpan At);

/// <summary>
/// Where Score's sound is: this phone, or a speaker, screen or group in the house (the owner's approved mock-ups, Jan 2027).
/// Score only casts. Nothing here starts by itself, and nothing starts out of the phone because a speaker went away: that
/// waits, paused. Main thread only.
/// </summary>
internal static class Speakers
{
    private const string Tag = "Speakers"; // not copy: a log tag

    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(10);

    private static ISpeakerHost? host;
    private static SpeakerStage? stage;
    private static WifiAnnouncements? finder;
    private static int asked;

    /// <summary>Anything here changed: where the sound is, what was found, how loud, what went wrong.</summary>
    public static event Action? Changed;

    /// <summary>The sound moved to or from a speaker, with the session that has it now.</summary>
    public static event Action<string>? Moved;

    public static IReadOnlyList<Speaker> Found { get; private set; } = [];

    /// <summary>Who is in each group found, by its id, once it has said.</summary>
    public static Dictionary<string, IReadOnlyList<GroupMember>> Groups { get; } = [];

    /// <summary>The speaker the sound is on, or null for this phone.</summary>
    public static Speaker? Current => stage?.Speaker;

    /// <summary>One chosen and not answering yet.</summary>
    public static Speaker? Connecting { get; private set; }

    public static SpeakerNotice? Notice { get; private set; }

    /// <summary>The streamed songs the last speaker stepped past.</summary>
    public static (Speaker Speaker, IReadOnlyList<string> Titles)? Passed { get; private set; }

    public static int Volume => stage?.Volume ?? 0;

    public static void Attach(ISpeakerHost service) => host = service;

    /// <summary>The service is going: whatever speaker it had is let go.</summary>
    public static void Detach(ISpeakerHost service)
    {
        if (!ReferenceEquals(host, service))
        {
            return;
        }

        host = null;
        asked++;
        Connecting = null;
        if (stage is { } old)
        {
            stage = null;
            _ = old.CloseAsync();
        }

        Changed?.Invoke();
    }

    /// <summary>Looks for speakers until <see cref="StopLooking"/>. What was found before stays listed.</summary>
    public static void Look(Context context) => finder ??= new WifiAnnouncements(
        context.ApplicationContext!, Speaker.Announced, Heard, why => HeadLog.Warn(Tag, $"SPEAKERS can’t be looked for: {why}"));

    public static void StopLooking()
    {
        finder?.Stop();
        finder = null;
    }

    private static void Heard(IReadOnlyDictionary<string, string> said, string host, int port)
    {
        if (Speaker.Read(said, host, port) is { } speaker)
        {
            Add(speaker);
        }
    }

    private static void Add(Speaker speaker)
    {
        if (Found.Contains(speaker))
        {
            return;
        }

        Found = SpeakerWords.InOrder(Found.Where(known => known.Id != speaker.Id).Append(speaker));
        if (speaker.Kind == SpeakerKind.Group)
        {
            _ = AskWhoIsInAsync(speaker);
        }

        Changed?.Invoke();
    }

    private static async Task AskWhoIsInAsync(Speaker group)
    {
        try
        {
            using var wait = new CancellationTokenSource(AnswerWait);
            Groups[group.Id] = await Task.Run(() => CastSession.MembersAsync(group, wait.Token));
            Changed?.Invoke();
        }
        catch (Exception failure)
        {
            HeadLog.Quiet(Tag, "SPEAKERS a group didn’t say who is in it", failure);
        }
    }

    /// <summary>Moves what is on to a speaker once it answers. Until then it plays on where it is.</summary>
    public static async void PlayOn(Context context, Speaker chosen, bool play = false)
    {
        var mine = ++asked;
        var speaker = Found.FirstOrDefault(found => found.Id == chosen.Id) ?? chosen; // it may have a new address since
        Connecting = speaker;
        Notice = null;
        Changed?.Invoke();
        CastSession? session = null;
        try
        {
            using var wait = new CancellationTokenSource(AnswerWait);
            session = await Task.Run(() => CastSession.ConnectAsync(speaker, wait.Token));
            if (mine != asked || host is not { } service)
            {
                await session.DisposeAsync();
                if (mine == asked)
                {
                    Connecting = null;
                    Changed?.Invoke();
                }

                return;
            }

            var old = stage;
            stage = new SpeakerStage(context.ApplicationContext!, speaker, session, service.Songs, OnEnded, OnIdle);
            stage.PassedChanged += SayPassed;
            stage.Player.AddListener(new CarWatch());
            Passed = null;
            Connecting = null;
            service.MoveTo(stage, play);
            HeadLog.Info(Tag, SpeakerWords.Log("joined", speaker));
            if (old is not null)
            {
                _ = old.CloseAsync();
            }

            Moved?.Invoke(PlaybackService.DriveSessionId);
        }
        catch (Exception failure)
        {
            HeadLog.Quiet(Tag, SpeakerWords.Log("didn’t answer", speaker), failure);
            if (session is not null && stage?.Speaker != speaker)
            {
                await session.DisposeAsync();
            }

            if (mine != asked)
            {
                return;
            }

            Connecting = null;
            Notice = new(SpeakerTrouble.NoAnswer, speaker, null, TimeSpan.Zero);
        }

        Changed?.Invoke();
    }

    /// <summary>Brings the sound back to this phone at the same second.</summary>
    public static void ComeHome(bool play) => Leave(play, null);

    public static void Forget()
    {
        Notice = null;
        Changed?.Invoke();
    }

    public static void SetVolume(int volume) => stage?.SetVolume(volume);

    /// <summary>The speakers of the group playing, each as loud as it is. Empty for one alone.</summary>
    public static async Task<IReadOnlyList<GroupMember>> MembersAsync()
    {
        if (stage is not { Speaker.Kind: SpeakerKind.Group } playing)
        {
            return [];
        }

        try
        {
            using var wait = new CancellationTokenSource(AnswerWait);
            return Groups[playing.Speaker.Id] = await playing.MembersAsync(wait.Token);
        }
        catch (Exception failure)
        {
            HeadLog.Quiet(Tag, "SPEAKERS the group’s volumes didn’t come", failure);
            return [];
        }
    }

    /// <summary>Turns one room of a group up or down. Only a speaker that has been found can be asked.</summary>
    public static async void SetVolume(GroupMember member, double level)
    {
        if (Found.FirstOrDefault(found => found.Id == member.Id) is not { } speaker)
        {
            return;
        }

        try
        {
            using var wait = new CancellationTokenSource(AnswerWait);
            await Task.Run(() => CastSession.SetVolumeAsync(speaker, level, wait.Token));
        }
        catch (Exception failure)
        {
            HeadLog.Quiet(Tag, "SPEAKERS one room’s volume didn’t change", failure);
        }
    }

    private static void Leave(bool play, SpeakerTrouble? trouble)
    {
        asked++;
        Connecting = null;
        if (stage is not { } old || host is null)
        {
            Changed?.Invoke();
            return;
        }

        var (title, at) = host.ComeHome(play);
        stage = null;
        Notice = trouble is { } wrong ? new(wrong, old.Speaker, title, at) : null;
        _ = old.CloseAsync();
        Changed?.Invoke();
    }

    /// <summary>The service says which session has the sound, once it is home.</summary>
    public static void Home(string session) => Moved?.Invoke(session);

    private static void OnEnded(SpeakerStage from, SessionEnd how)
    {
        if (!ReferenceEquals(from, stage))
        {
            return;
        }

        HeadLog.Warn(Tag, SpeakerWords.Log(how == SessionEnd.Lost ? "stopped answering" : "was taken", from.Speaker));
        Leave(play: false, how == SessionEnd.Lost ? SpeakerTrouble.Lost : SpeakerTrouble.Taken);
    }

    private static void OnIdle(SpeakerStage from)
    {
        if (ReferenceEquals(from, stage))
        {
            Leave(play: false, null);
        }
    }

    private static void SayPassed()
    {
        if (stage is { } playing)
        {
            Passed = (playing.Speaker, [.. playing.Passed]);
            Changed?.Invoke();
        }
    }
}
