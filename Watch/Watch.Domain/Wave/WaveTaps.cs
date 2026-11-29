using Watch.Domain.Kit;

namespace Watch.Domain.Wave;

/// <summary>A command for the watch's own player.</summary>
public enum HereCommand
{
    Play,
    Pause,
    Next,
    Previous,
}

/// <summary>The speed as recorded, in the wire's thousandths.</summary>
public static class PlaybackRate
{
    public const int Recorded = 1000;
}

/// <summary>What a touch on Now playing comes to (P14 C3).</summary>
public abstract record WaveAct;

/// <summary>Tell the phone's player, and wait for its answer (A20: either device controls the other).</summary>
public sealed record TellPhone(WaveRemote Remote) : WaveAct;

/// <summary>The watch's own player does it.</summary>
public sealed record ActHere(HereCommand Command) : WaveAct;

/// <summary>The watch's own music volume, 0 to 100 (the crown, A19).</summary>
public sealed record VolumeHere(int Level) : WaveAct;

/// <summary>Start an item on the watch, from a place, playing or paused, at a speed (thousandths).</summary>
public sealed record StartHere(WaveMedium Medium, string Item, TimeSpan From, bool Playing, int Rate) : WaveAct;

/// <summary>Move what the watch plays to the phone (A20): the watch reports where it is, then asks, then pauses once the phone has it.</summary>
public sealed record MoveToPhone(WaveRemote Remote) : WaveAct;

/// <summary>Move what the phone plays to the watch: ask the phone to let it go, then take it up where it is by then.</summary>
public sealed record MoveHere(WaveRemote Remote, NowPlaying Now, TimeSpan Length) : WaveAct;

/// <summary>Nothing to do but say why, in the quiet line's place.</summary>
public sealed record SayWhy(string Sentence) : WaveAct;

/// <summary>
/// Now playing's touches (A19, A20, A62, A72): a tap on the wave pauses or plays, the left edge goes back and the right edge
/// skips, the crown sets the volume, and a tap on the quiet line moves playback to the other device. Each goes to whichever
/// device plays (<see cref="PlaybackOwner.Route"/>); nothing playing, a tap starts the item shown as the owner's start rules
/// say (<see cref="PlaybackOwner.Start"/>). <paramref name="act"/> is the wrist's own name for a control it sends.
/// </summary>
public static class WaveTaps
{
    public static WaveAct? Tap(WaveScene scene, NowPlayingFace face, WaveTarget target, string act)
    {
        switch (face.From)
        {
            case ShownFrom.Watch:
                return target switch
                {
                    WaveTarget.Back => new ActHere(HereCommand.Previous),
                    WaveTarget.Skip => new ActHere(HereCommand.Next),
                    _ when face.Now!.Playing => new ActHere(HereCommand.Pause),
                    _ => scene.Headphones ? new ActHere(HereCommand.Play) : new SayWhy(WaveWords.NoHeadphones),
                };
            case ShownFrom.Phone:
                if (PlaybackOwner.Route(WaveSide.Watch, WaveSide.Phone, scene.PhoneReachable) == ControlRoute.Unreachable)
                {
                    return new SayWhy(WaveWords.NeedsPhone);
                }
                var command = target switch
                {
                    WaveTarget.Back => RemoteCommand.Previous,
                    WaveTarget.Skip => RemoteCommand.Next,
                    _ => face.Now!.Playing ? RemoteCommand.Pause : RemoteCommand.Play,
                };
                return new TellPhone(new WaveRemote(act, command));
            case ShownFrom.Queue when target == WaveTarget.PlayPause:
                return Start(scene, face, act);
            default:
                return null;
        }
    }

    public static WaveAct? Line(WaveScene scene, NowPlayingFace face, string act)
    {
        if (PlaybackOwner.Tap(face.Line) is not { } to || face.Now is not { } now)
        {
            return null;
        }

        var plan = PlaybackOwner.Move(now, face.HeardAgo, to, face.PhoneOnly, scene.PhoneNear, scene.Headphones, face.Length);
        if (plan.Verdict != MoveVerdict.Move)
        {
            return WaveWords.For(plan.Verdict) is { } why ? new SayWhy(why) : null;
        }

        var remote = new WaveRemote(act, RemoteCommand.Move) { To = to };
        return to == WaveSide.Phone ? new MoveToPhone(remote) : new MoveHere(remote, now, face.Length);
    }

    public static WaveAct? Crown(WaveScene scene, NowPlayingFace face, int level, string act)
    {
        var volume = Math.Clamp(level, 0, WaveLimits.Loudest);
        if (face.From != ShownFrom.Phone)
        {
            return new VolumeHere(volume);
        }
        return scene.PhoneReachable
            ? new TellPhone(new WaveRemote(act, RemoteCommand.Volume) { Level = volume })
            : new SayWhy(WaveWords.NeedsPhone);
    }

    /// <summary>The phone let a move go: the watch takes it up where it is now, <paramref name="heardAgo"/> after the report.</summary>
    public static StartHere Arrived(MoveHere move, TimeSpan heardAgo) =>
        new(move.Now.Medium, move.Now.Item, PlaybackOwner.Where(move.Now, heardAgo, move.Length), move.Now.Playing, move.Now.Rate);

    // Nothing playing: the item shown starts where the owner's start rules say (A20, A62).
    private static WaveAct Start(WaveScene scene, NowPlayingFace face, string act)
    {
        var item = face.Item!;
        var plan = PlaybackOwner.Start(WaveSide.Watch, face.PhoneOnly, scene.PhoneNear, scene.Headphones);
        switch (plan)
        {
            case StartPlan.Here:
                var from = (face.Medium == WaveMedium.Music ? scene.Music : scene.Podcasts).Items.FirstOrDefault(entry => entry.Id == item)?.Resume ?? TimeSpan.Zero;
                return new StartHere(face.Medium, item, from, true, PlaybackRate.Recorded);
            case StartPlan.OnPhone when scene.PhoneReachable:
                return new TellPhone(new WaveRemote(act, RemoteCommand.Play) { Item = item, Medium = face.Medium });
            case StartPlan.OnPhone:
                return new SayWhy(WaveWords.NeedsPhone);
            default:
                return new SayWhy(WaveWords.For(plan)!);
        }
    }
}
