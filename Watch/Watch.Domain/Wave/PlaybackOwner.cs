namespace Watch.Domain.Wave;

/// <summary>Who plays what the owner starts (A20).</summary>
public enum StartPlan
{
    /// <summary>The device the owner started it on.</summary>
    Here,

    /// <summary>The phone: a track only the phone plays (A62), or the watch has no headphones and the phone, which has, is near.</summary>
    OnPhone,

    /// <summary>It needs the phone, and the phone is not in reach.</summary>
    NeedsPhone,

    /// <summary>The watch has no headphones and no phone near to play it instead.</summary>
    NoHeadphones,
}

/// <summary>What a move asked for comes to.</summary>
public enum MoveVerdict
{
    /// <summary>One side pauses and the other plays from the same place.</summary>
    Move,

    /// <summary>It is already playing there.</summary>
    AlreadyThere,

    /// <summary>Nothing is playing or paused to move.</summary>
    Nothing,

    /// <summary>The phone is not in reach, to hand over to or to pause.</summary>
    NeedsPhone,

    /// <summary>The watch has no headphones to play it on.</summary>
    NoHeadphones,

    /// <summary>It plays only through the phone (A62), so it stays there.</summary>
    StaysOnPhone,
}

/// <summary>A move (A20): who pauses, who plays, from where, and whether it goes on playing or stays paused.</summary>
public sealed record MovePlan(MoveVerdict Verdict, WaveSide? Pauses, WaveSide? Plays, TimeSpan From, bool Playing);

/// <summary>Where a control made on one device goes (A20: either device controls the other).</summary>
public enum ControlRoute
{
    /// <summary>To this device's own player: it plays, or nothing does and a play starts here.</summary>
    Here,

    ToPhone,

    ToWatch,

    /// <summary>The other device plays and is not in reach.</summary>
    Unreachable,
}

/// <summary>The one quiet line under Now playing on the watch (A20, A62, A73, the mockups' words).</summary>
public enum WaveLine
{
    None,

    /// <summary>The watch plays and the phone is near: tap to move it there.</summary>
    PlayOnPhone,

    /// <summary>The phone plays: tap to move it here.</summary>
    PlayingOnPhone,

    /// <summary>It needs the phone, and the phone is away.</summary>
    NeedsPhone,
}

/// <summary>
/// Who plays (A18, A20, P14 W-6.1.4): whoever starts playback owns it, the device with the headphones plays, a track that
/// plays only through the phone stays there (A62), either device controls the other, and one tap on the quiet line moves it
/// mid-song. Positions travel as a run of reports (<see cref="WavePosition.Seq"/>), and where a report says playback was is
/// carried forward by the hearer's own clock, so the two devices' clocks never have to agree.
/// </summary>
public static class PlaybackOwner
{
    /// <summary>
    /// Who plays what the owner starts on <paramref name="here"/>. The phone plays anything it starts. The watch plays what it
    /// starts when it can; a track only the phone plays goes to the phone, as does anything the watch starts with no
    /// headphones while the phone is near; with the phone away, each says why.
    /// </summary>
    public static StartPlan Start(WaveSide here, bool phoneOnly, bool phoneNear, bool watchHeadphones)
    {
        if (here == WaveSide.Phone)
        {
            return StartPlan.Here;
        }
        if (phoneOnly)
        {
            return phoneNear ? StartPlan.OnPhone : StartPlan.NeedsPhone;
        }
        if (watchHeadphones)
        {
            return StartPlan.Here;
        }
        return phoneNear ? StartPlan.OnPhone : StartPlan.NoHeadphones;
    }

    /// <summary>The device playing after <paramref name="plan"/>, made on <paramref name="here"/>; null when nothing plays.</summary>
    public static WaveSide? PlayerAfter(StartPlan plan, WaveSide here) => plan switch
    {
        StartPlan.Here => here,
        StartPlan.OnPhone => WaveSide.Phone,
        _ => null,
    };

    /// <summary>
    /// A move to <paramref name="to"/>, with one tap: the side playing pauses and the other takes it up where it is now,
    /// carried forward from a report heard <paramref name="heardAgo"/> by this device's clock. Either way the phone must be
    /// near: to hand over to, or to be told to pause.
    /// </summary>
    public static MovePlan Move(NowPlaying? now, TimeSpan heardAgo, WaveSide to, bool phoneOnly, bool phoneNear, bool watchHeadphones, TimeSpan? length)
    {
        if (now is null)
        {
            return Refused(MoveVerdict.Nothing);
        }
        if (now.Player == to)
        {
            return Refused(MoveVerdict.AlreadyThere);
        }
        if (to == WaveSide.Watch && phoneOnly)
        {
            return Refused(MoveVerdict.StaysOnPhone);
        }
        if (!phoneNear)
        {
            return Refused(MoveVerdict.NeedsPhone);
        }
        if (to == WaveSide.Watch && !watchHeadphones)
        {
            return Refused(MoveVerdict.NoHeadphones);
        }
        return new MovePlan(MoveVerdict.Move, now.Player, to, Where(now, heardAgo, length), now.Playing);
    }

    /// <summary>Where a control made on <paramref name="here"/> goes, with <paramref name="player"/> playing.</summary>
    public static ControlRoute Route(WaveSide here, WaveSide? player, bool otherNear)
    {
        if (player is null || player == here)
        {
            return ControlRoute.Here;
        }
        if (!otherNear)
        {
            return ControlRoute.Unreachable;
        }
        return player == WaveSide.Phone ? ControlRoute.ToPhone : ControlRoute.ToWatch;
    }

    /// <summary>
    /// Where playback is now, from <paramref name="now"/> heard <paramref name="heardAgo"/> ago: on by the elapsed time at its
    /// speed while it plays, still while paused, never past <paramref name="length"/> (or the longest a track may be).
    /// </summary>
    public static TimeSpan Where(NowPlaying now, TimeSpan heardAgo, TimeSpan? length)
    {
        var end = length is { } known && known > TimeSpan.Zero ? known : WaveLimits.Length;
        var elapsed = now.Playing && heardAgo > TimeSpan.Zero ? heardAgo * (now.Rate / 1000.0) : TimeSpan.Zero;
        var where = now.Position + elapsed;
        return where < TimeSpan.Zero ? TimeSpan.Zero : where > end ? end : where;
    }

    /// <summary>Whether <paramref name="heard"/> is a later report than <paramref name="held"/>: later in the run, and the phone's on a tie.</summary>
    public static bool IsNewer(WavePosition held, WavePosition heard)
    {
        if (heard.Seq != held.Seq)
        {
            return heard.Seq > held.Seq;
        }
        return heard.Now?.Player == WaveSide.Phone && held.Now?.Player != WaveSide.Phone;
    }

    /// <summary>The next report's place in the run, after the one held.</summary>
    public static long NextSeq(WavePosition? held) => held is null ? 1 : held.Seq + 1;

    /// <summary>The quiet line on the watch, with <paramref name="player"/> playing (null: nothing).</summary>
    public static WaveLine Line(WaveSide? player, bool phoneOnly, bool phoneNear) => player switch
    {
        WaveSide.Watch => phoneNear ? WaveLine.PlayOnPhone : WaveLine.None,
        WaveSide.Phone => phoneNear ? WaveLine.PlayingOnPhone : WaveLine.NeedsPhone,
        _ => phoneOnly && !phoneNear ? WaveLine.NeedsPhone : WaveLine.None,
    };

    /// <summary>Where a tap on the line moves playback to, or null for a line that moves nothing.</summary>
    public static WaveSide? Tap(WaveLine line) => line switch
    {
        WaveLine.PlayOnPhone => WaveSide.Phone,
        WaveLine.PlayingOnPhone => WaveSide.Watch,
        _ => null,
    };

    private static MovePlan Refused(MoveVerdict verdict) => new(verdict, null, null, TimeSpan.Zero, false);
}
