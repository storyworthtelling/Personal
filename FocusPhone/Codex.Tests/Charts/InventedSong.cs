using Codex.Domain.Charts;

namespace Codex.Tests.Charts;

/// <summary>A song made here, so its chords, bars and tune are known: a bass on the beat, a strummed chord and a tune.</summary>
internal sealed class InventedSong
{
    public required string[] Chords { get; init; }
    public double Bpm { get; init; } = 92;
    public int BeatsInBar { get; init; } = 4;
    public double Lead { get; init; } = 0.4;

    /// <summary>The tune as (pitch, beats) through the song, 0 for a rest.</summary>
    public (int Pitch, double Beats)[] Tune { get; init; } = [];

    public double Beat => 60 / Bpm;
    public double Length => Lead + (Chords.Length * BeatsInBar * Beat);

    public static readonly Dictionary<string, (int Bass, int[] Tones)> Shapes = new()
    {
        ["Ab"] = (32, [56, 60, 63]), ["Eb/G"] = (31, [58, 63, 67]), ["Fm7"] = (29, [56, 60, 63, 65]), ["Db"] = (37, [56, 61, 65]),
        ["Eb"] = (39, [55, 58, 63]), ["Eb7"] = (39, [55, 58, 61, 63]), ["Fm"] = (29, [56, 60, 65]),
        ["C"] = (36, [55, 60, 64]), ["G"] = (31, [55, 59, 62]), ["G7"] = (31, [55, 59, 62, 65]), ["Am"] = (33, [57, 60, 64]),
        ["F"] = (41, [57, 60, 65]), ["Dm"] = (38, [57, 62, 65]), ["E7"] = (40, [56, 59, 62, 64]), ["Fmaj7"] = (41, [57, 60, 64, 65]),
        ["Gsus4"] = (31, [55, 60, 62]), ["Em"] = (40, [55, 59, 64]), ["D"] = (38, [57, 62, 66]), ["Bdim"] = (35, [59, 62, 65]),
    };

    public IReadOnlyList<HeardNote> Notes()
    {
        var notes = new List<HeardNote>();
        for (var bar = 0; bar < Chords.Length; bar++)
        {
            var (bass, tones) = Shapes[Chords[bar]];
            for (var beat = 0; beat < BeatsInBar; beat++)
            {
                var at = Lead + (((bar * BeatsInBar) + beat) * Beat);
                notes.Add(new HeardNote(at, at + (Beat * 0.9), bass, beat == 0 ? 0.7 : 0.5));
                notes.AddRange(tones.Select(tone => new HeardNote(at, at + (Beat * 0.8), tone, 0.45)));
            }
        }

        var when = Lead;
        foreach (var (pitch, beats) in Tune)
        {
            if (pitch > 0)
            {
                notes.Add(new HeardNote(when, when + (beats * Beat * 0.92), pitch, 0.75));
            }
            when += beats * Beat;
        }
        return [.. notes.OrderBy(note => note.Start).ThenBy(note => note.Pitch)];
    }

    /// <summary>The beats as they really fall.</summary>
    public BeatGrid Grid() => new(
        [.. Enumerable.Range(0, (Chords.Length * BeatsInBar) + 1).Select(beat => Lead + (beat * Beat))], BeatsInBar);

    /// <summary>The song as sound: a struck tone for each note, and a knock on every beat.</summary>
    public float[] Sound(int rate)
    {
        var sound = new float[(int)(Length * rate)];
        foreach (var note in Notes())
        {
            Strike(sound, rate, note.Start, 440 * Math.Pow(2, (note.Pitch - 69) / 12.0), note.Loudness * 0.12, 4);
        }
        for (var beat = 0; beat < Chords.Length * BeatsInBar; beat++)
        {
            Strike(sound, rate, Lead + (beat * Beat), beat % BeatsInBar == 0 ? 60 : 180, 0.35, 30);
        }
        return sound;
    }

    private static void Strike(float[] sound, int rate, double at, double frequency, double loudness, double fade)
    {
        var from = (int)(at * rate);
        for (var i = 0; i < rate && from + i < sound.Length; i++)
        {
            sound[from + i] += (float)(loudness * Math.Exp(-fade * i / rate) * Math.Sin(2 * Math.PI * frequency * i / rate));
        }
    }
}
