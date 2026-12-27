namespace Codex.Domain.Charts;

public enum Clef
{
    Treble,
    Bass,
}

/// <summary>Where a note is written: its line or space counted in letters from the lowest C (middle C is 28), and how many
/// half steps it is raised or lowered there.</summary>
public readonly record struct StaffPitch(int Place, int Alter)
{
    private const string Letters = "CDEFGAB";
    private const string ByFifths = "FCGDAEB";
    private const int MostSharps = 12; // B sharp
    private const int MostFlats = -8; // F flat
    private static readonly int[] Naturals = [0, 2, 4, 5, 7, 9, 11];

    public static StaffPitch Of(int pitch, MusicKey key)
    {
        // From the lowered third round to the raised fifth, or in a minor key the raised fourth and seventh: how tunes step
        // outside a key. Nothing is written with a double sharp or flat; the plain note beside it reads quicker.
        var place = Spelling.Place(pitch % 12, key.Fifths - (key.Minor ? 2 : 3));
        place = place > MostSharps ? place - 12 : place < MostFlats ? place + 12 : place;
        var fifth = Spelling.Wrap(place + 1, 7);
        var raised = (place + 1 - fifth) / 7;
        var letter = Letters.IndexOf(ByFifths[fifth]);
        var octave = (pitch - raised - Naturals[letter]) / 12;
        return new StaffPitch(((octave - 1) * 7) + letter, raised);
    }

    /// <summary>What the key signature already does to a line or space.</summary>
    public static int SignedBy(int fifths, int place)
    {
        var order = ByFifths.IndexOf(Letters[Spelling.Wrap(place, 7)]);
        return order < fifths ? 1 : 6 - order < -fifths ? -1 : 0;
    }

    public static MusicSign Sign(int alter) => alter switch
    {
        < 0 => MusicSign.Flat,
        > 0 => MusicSign.Sharp,
        _ => MusicSign.Natural,
    };
}

/// <summary>Notes struck together, in sixteenths from the start of the song.</summary>
public sealed record StruckNotes(int Step, int Steps, IReadOnlyList<int> Pitches)
{
    public int End => Step + Steps;
}

/// <summary>One note's head, with the accidental written before it if it needs one.</summary>
public readonly record struct WrittenHead(StaffPitch At, MusicSign? Accidental = null);

/// <summary>Notes on one stem, or a rest when there are none. The step is counted from the start of its bar.</summary>
/// <param name="Held">Tied to the one after it.</param>
/// <param name="Continues">Tied from the one before it, so nothing new is struck.</param>
public sealed record WrittenChord(int Step, int Steps, IReadOnlyList<WrittenHead> Heads, bool Held = false, bool Continues = false)
{
    public bool IsRest => Heads.Count == 0;

    /// <summary>How many beams or flags its value has.</summary>
    public int Beams => Steps switch { 1 => 2, 2 or 3 => 1, _ => 0 };

    public bool Dotted => Steps is 3 or 6 or 12;
}

/// <summary>What is sung on a note: a word, or part of one that goes on.</summary>
public readonly record struct WrittenSyllable(int Step, string Text, bool GoesOn);

/// <summary>A bar: each staff's voices from the top down, the chord names over it and the words under the first staff.</summary>
public sealed record WrittenBar(
    IReadOnlyList<IReadOnlyList<IReadOnlyList<WrittenChord>>> Staves,
    IReadOnlyList<(int Step, string Name)> Names,
    IReadOnlyList<WrittenSyllable> Words,
    bool Blank = false);

/// <summary>A part written out, bar by bar, ready to be engraved at any width.</summary>
/// <param name="FirstBar">Where its first bar is in the piece, for a section written on its own.</param>
public sealed record WrittenScore(IReadOnlyList<Clef> Staves, MusicKey Key, int BeatsInBar, IReadOnlyList<WrittenBar> Bars, int FirstBar = 0);

/// <summary>Turns notes into written ones: values that show the beat, ties, rests and accidentals.</summary>
public static class ScoreScribe
{
    private const int Beat = LineNote.StepsInABeat;

    /// <summary>
    /// A heard line made fit to read: a note let go a hair before the next reaches it, and a sixteenth on its own with
    /// room after it is an eighth.
    /// </summary>
    public static IReadOnlyList<LineNote> Tidied(IReadOnlyList<LineNote> line) =>
        [.. line.Select((note, at) => note with { Steps = Reach(note.Step, note.End, at + 1 < line.Count ? line[at + 1].Step : int.MaxValue) - note.Step })];

    /// <summary>Where a note let go at <paramref name="end"/> is written to, with the next struck at <paramref name="next"/>.</summary>
    internal static int Reach(int step, int end, int next)
    {
        end = Math.Min(end, next);
        return next - end <= 1 ? next : end % 2 != 0 ? Math.Min(end + 1, next) : Math.Max(end, step + 1);
    }

    /// <summary>One voice of the song as written bars. Nothing in it sounds over anything else.</summary>
    public static IReadOnlyList<IReadOnlyList<WrittenChord>> Voice(IReadOnlyList<StruckNotes> notes, MusicKey key, int beatsInBar, int bars)
    {
        var length = beatsInBar * Beat;
        var written = new List<IReadOnlyList<WrittenChord>>();
        var next = 0;
        for (var bar = 0; bar < bars; bar++)
        {
            var (from, until) = (bar * length, (bar + 1) * length);
            while (next < notes.Count && notes[next].End <= from)
            {
                next++;
            }

            var chords = new List<WrittenChord>();
            var at = from;
            for (var i = next; i < notes.Count && notes[i].Step < until; i++)
            {
                var note = notes[i];
                var start = Math.Max(at, note.Step);
                var end = Math.Min(until, note.End);
                Rest(chords, at - from, start - from, length);
                var heads = note.Pitches.Order().Select(pitch => new WrittenHead(StaffPitch.Of(pitch, key))).ToList();
                for (var step = start; step < end;)
                {
                    var steps = Longest(step - from, end - step, length);
                    chords.Add(new WrittenChord(step - from, steps, heads, step + steps < note.End, step > note.Step));
                    step += steps;
                }
                at = Math.Max(at, end);
            }
            Rest(chords, at - from, length, length);
            written.Add(chords);
        }
        return written;
    }

    private static void Rest(List<WrittenChord> chords, int from, int until, int length)
    {
        while (from < until)
        {
            var left = until - from;
            var steps = left == length ? length
                : from % (2 * Beat) == 0 && left >= 2 * Beat && length != 3 * Beat ? 2 * Beat
                : from % Beat == 0 && left >= Beat ? Beat
                : from % 2 == 0 && left >= 2 ? 2
                : 1;
            chords.Add(new WrittenChord(from, steps, []));
            from += steps;
        }
    }

    // The longest value that starts here and still shows where the beats are.
    private static int Longest(int step, int left, int length)
    {
        int[] values = (step % Beat) switch
        {
            0 when step == 0 => [16, 12, 8, 6, 4, 3, 2, 1],
            0 => step % (2 * Beat) == 0 ? [12, 8, 6, 4, 3, 2, 1] : [8, 6, 4, 3, 2, 1],
            2 when step % (2 * Beat) == 2 && length % (2 * Beat) == 0 => [4, 2, 1],
            2 => [2, 1],
            1 => [3, 2, 1],
            _ => [1],
        };

        // A dotted value followed by a scrap is a plain one tied to the rest of it.
        return values.First(value => value <= left && !(value is 6 or 12 && left - value is > 0 and < Beat));
    }

    /// <summary>The voices of one staff in one bar with their accidentals: written once, and again only when the note changes.</summary>
    public static IReadOnlyList<IReadOnlyList<WrittenChord>> Marked(IReadOnlyList<IReadOnlyList<WrittenChord>> voices, MusicKey key)
    {
        var heads = voices.Select(voice => voice.Select(chord => chord.Heads.ToArray()).ToArray()).ToArray();
        var now = new Dictionary<int, int>();
        foreach (var (voice, at) in voices.SelectMany((voice, v) => voice.Select((chord, at) => (Voice: v, At: at)))
                     .OrderBy(where => voices[where.Voice][where.At].Step).ThenBy(where => where.Voice))
        {
            if (voices[voice][at].Continues)
            {
                continue;
            }
            foreach (ref var head in heads[voice][at].AsSpan())
            {
                var (place, alter) = head.At;
                if (now.GetValueOrDefault(place, StaffPitch.SignedBy(key.Fifths, place)) != alter)
                {
                    head = head with { Accidental = StaffPitch.Sign(alter) };
                    now[place] = alter;
                }
            }
        }
        return [.. voices.Select((voice, v) => (IReadOnlyList<WrittenChord>)[.. voice.Select((chord, at) => chord with { Heads = heads[v][at] })])];
    }
}
