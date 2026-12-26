using Codex.Domain.Music;
using Storyworthtelling.Time;

namespace Codex.Domain.Charts;

/// <summary>A song heard through the microphone, whole, from its first moment, held in memory until its chart is made.</summary>
/// <param name="Sound">One channel at <see cref="NoteFinder.SampleRate"/>.</param>
/// <param name="Loud">Where the room drowned it out.</param>
public sealed record HeardSong(ReadOnlyMemory<float> Sound, IReadOnlyList<LoudStretch> Loud);

/// <summary>Why a recording was thrown away.</summary>
public enum WhyStopped
{
    Left,
    Paused,
    Stalled,
    Headphones,
    MicrophoneTaken,
    MicrophoneFailed,
    NeverStarted,
    OnlyAClip,
}

/// <summary>What the Listening page says (the approved boards 2 and 3).</summary>
public static class ListeningWords
{
    public const string Title = "Listening";
    public const string KeepNear = "Keep the phone near the speaker";
    public const string SongFinished = "The song has finished";
    public const string Interrupted = "The recording was thrown away";

    public const string HowItWorks =
        "Score records the whole song first, then works out the chart from all of it at once. The recording is held in memory only. "
        + "It’s never saved, and it’s gone when the chart is done.";

    public const string TakeOutHeadphones = "Take the headphones out. Score hears the song through the microphone, so it has to play aloud.";
    public const string AllowMicrophone =
        "Score hears the song through the microphone, and Android hasn’t allowed that yet. Start listening asks again. If nothing appears, allow it for Score in Android’s settings.";
    public const string TurnItUp = "The sound is turned all the way down. Turn it up first, since Score hears the song through the microphone.";

    public const string Stop = "Stop listening";
    public const string Begin = "Start listening";
    public const string Again = "Listen again";
    public const string MakeAnyway = "Make the chart";

    public const string LoudChoice = "Listen again for a clean chart, or make it from this and Score will leave gaps where it couldn’t hear.";
    public const string FaintOverall = "The song was hard to hear over the room.";
    public const string FaintChoice = "Listen again with it turned up, or make the chart from this and expect mistakes.";

    public static string Say(RoomState state, bool started) => state switch
    {
        RoomState.Well => "Quiet enough. Hearing it well.",
        RoomState.Faint => "Hard to hear. Turn it up, or move the phone closer.",
        RoomState.Loud => "That was loud. Score will ask about it at the end.",
        _ => started ? "Hearing the start of it." : "Hearing the room, then the song starts.",
    };

    /// <summary>"Something loud from 1:48 to 2:01."</summary>
    public static string WhereLoud(IReadOnlyList<LoudStretch> loud)
    {
        var where = $"from {Clock(Math.Floor(loud[0].From))} to {Clock(Math.Ceiling(loud[0].To))}.";
        return loud.Count == 1 ? $"Something loud {where}" : $"Something loud in {Quantities.Count(loud.Count, "place")}, first {where}";
    }

    /// <summary>"1:58 of 4:05"</summary>
    public static string At(TimeSpan heard, TimeSpan song) =>
        song > TimeSpan.Zero ? $"{PlaybackTimeline.Elapsed(heard < song ? heard : song)} of {PlaybackTimeline.Elapsed(song)}" : PlaybackTimeline.Elapsed(heard);

    public static string Why(WhyStopped why) => why switch
    {
        WhyStopped.Left => "You left Score partway, and Android lets it listen only while it’s open. It starts again from the top.",
        WhyStopped.Paused => "The song stopped partway. It starts again from the top.",
        WhyStopped.Stalled => "The song skipped or stopped to load, so the recording had a hole in it. It starts again from the top.",
        WhyStopped.Headphones => "Headphones went in, so Score couldn’t hear the song. Take them out and it starts again from the top.",
        WhyStopped.MicrophoneTaken => "Something else is using the microphone, so Score couldn’t hear. Close it and listen again.",
        WhyStopped.MicrophoneFailed => "The microphone wouldn’t open. Close anything else that’s using it and listen again.",
        WhyStopped.NeverStarted => "The song didn’t start. Check that it plays, then listen again.",
        _ => "Only a short clip of this song played, so there’s no whole song to chart. A streaming service sends clips when it won’t give Score the whole song.",
    };

    /// <summary>What played is far shorter than the song, as a streaming service's previews are.</summary>
    /// <param name="playing">The length the player gives, or zero before it says.</param>
    public static bool IsOnlyAClip(TimeSpan playing, TimeSpan song) => playing > TimeSpan.Zero && playing < song * 0.7;

    /// <summary>The log's line for a song heard to its end: levels and counts, never the song.</summary>
    public static string Log(RoomWatch room, double start, double end)
    {
        var loud = room.Loud(start, end);
        var over = room.OverRoom(start, end) is { } decibels ? $"{decibels:0} dB over the room" : "room not heard alone"; // not copy: a log line
        return $"LISTENED {end - start:0} s: {over}, loudest {room.OverSong(start, end):0} dB over the song, "
            + $"{Quantities.Count(loud.Count, "loud stretch", "loud stretches")} ({loud.Sum(stretch => stretch.To - stretch.From):0} s)";
    }

    public static string Log(WhyStopped why, double heard) => $"LISTENED stopped after {heard:0} s: {why}";

    private static string Clock(double seconds) => PlaybackTimeline.Elapsed(TimeSpan.FromSeconds(seconds));
}
