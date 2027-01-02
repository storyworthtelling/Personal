using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using Codex.Domain.Audio;

namespace Score;

/// <summary>
/// The playback service with its sound on a speaker. The speaker's player takes the Drive session's place, so the lock
/// screen, a headset, the watch and the phone's volume keys all work the speaker, and the phone's own players wait.
/// </summary>
public partial class PlaybackService : ISpeakerHost
{
    private SpeakerStage? stage;

    IDataSourceFactory ISpeakerHost.Songs => readFactory!;

    void ISpeakerHost.MoveTo(SpeakerStage to, bool play)
    {
        var now = Held();
        RecordCurrentPosition();
        ActivePlayer()?.Pause();
        stage = to;
        activeSessionId = DriveSessionId;
        driveMediaSession!.Player = to.Player;
        if (now is not null)
        {
            ((IWavePlayer)this).Start(play ? now with { Play = true } : now);
        }

        CarLink.Tell();
    }

    (string? Title, TimeSpan At) ISpeakerHost.ComeHome(bool play)
    {
        var now = Held();
        RecordCurrentPosition();
        stage = null;
        driveMediaSession!.Player = player!;
        if (now is not null)
        {
            ((IWavePlayer)this).Start(now with { Play = play && now.Play });
        }

        Speakers.Home(activeSessionId);
        CarLink.Tell();
        return (now?.Items[now.Index].MediaMetadata?.Title?.ToString(), now?.From ?? TimeSpan.Zero);
    }

    // The queue as it stands, to be started again somewhere else.
    private PhoneStart? Held()
    {
        if (ActivePlayer() is not { MediaItemCount: > 0 } active)
        {
            return null;
        }

        var items = Enumerable.Range(0, active.MediaItemCount).Select(at => active.GetMediaItemAt(at)!).ToList();
        var index = Math.Clamp(active.CurrentMediaItemIndex, 0, items.Count - 1);
        var feed = items[index].MediaMetadata?.Extras?.GetString(PodcastsArea.FeedIdExtraKey);
        var settings = feed is null ? new PlaybackSettings() : new PlaybackSettingsStore(this).Load().For(feed);
        return new PhoneStart(
            items, index, TimeSpan.FromMilliseconds(Math.Max(0, active.CurrentPosition)), settings.Speed, settings.SkipSilence,
            active.PlayWhenReady && active.PlaybackState != BasePlayer.InterfaceConsts.StateEnded);
    }
}
