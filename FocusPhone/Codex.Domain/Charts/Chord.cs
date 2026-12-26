namespace Codex.Domain.Charts;

public enum ChordKind
{
    Major,
    Minor,
    Diminished,
    Dominant7,
    Major7,
    Minor7,
    Suspended4,
}

/// <summary>The key a song is in. Tonic 0 is C, 11 is B.</summary>
public readonly record struct MusicKey(int Tonic, bool Minor)
{
    /// <summary>The sharps in its signature, or the flats as a negative number.</summary>
    public int Fifths => Minor
        ? Spelling.Place(Tonic, -3) - 3 // the signature of the major key three places up
        : Spelling.Place(Tonic, -5);

    /// <summary>"A♭", "F minor".</summary>
    public string Name => Spelling.Name(Minor ? Fifths + 3 : Fifths) + (Minor ? " minor" : string.Empty);

    public MusicKey Moved(int semitones) => this with { Tonic = Spelling.Wrap(Tonic + semitones, 12) };

    /// <summary>Whether a note belongs to the key; a minor key's raised seventh does.</summary>
    public bool Holds(int pitchClass)
    {
        var step = Spelling.Wrap(pitchClass - Tonic, 12);
        return Minor ? step is 0 or 2 or 3 or 5 or 7 or 8 or 10 or 11 : step is 0 or 2 or 4 or 5 or 7 or 9 or 11;
    }

    /// <summary>Where a note falls on the circle of fifths as this key writes it, which is its spelling.</summary>
    internal int PlaceOf(int pitchClass) => Spelling.Place(pitchClass, Fifths - (Minor ? 3 : 5));
}

/// <summary>A chord: its root, its kind, and the note in the bass when that isn't the root.</summary>
public readonly record struct Chord(int Root, ChordKind Kind, int? Bass = null)
{
    public Chord Moved(int semitones) =>
        new(Spelling.Wrap(Root + semitones, 12), Kind, Bass is { } bass ? Spelling.Wrap(bass + semitones, 12) : null);

    /// <summary>The chord without its seventh, suspension or bass: what tells one chord from another.</summary>
    public Chord Triad => new(Root, Kind switch
    {
        ChordKind.Minor or ChordKind.Minor7 => ChordKind.Minor,
        ChordKind.Diminished => ChordKind.Diminished,
        _ => ChordKind.Major,
    });

    /// <summary>Whether a note is the chord's own; a bass that isn't one of its notes isn't.</summary>
    public bool Holds(int pitchClass) => Steps.Contains(Spelling.Wrap(pitchClass - Root, 12));

    /// <summary>The note at the bottom: the root unless it is written over another.</summary>
    public int Lowest => Bass ?? Root;

    /// <summary>The notes in it, as semitones above the root.</summary>
    public IReadOnlyList<int> Steps => Kind switch
    {
        ChordKind.Minor => [0, 3, 7],
        ChordKind.Diminished => [0, 3, 6],
        ChordKind.Dominant7 => [0, 4, 7, 10],
        ChordKind.Major7 => [0, 4, 7, 11],
        ChordKind.Minor7 => [0, 3, 7, 10],
        ChordKind.Suspended4 => [0, 5, 7],
        _ => [0, 4, 7],
    };

    /// <summary>"E♭/G", spelled as the key would.</summary>
    public string Name(MusicKey key)
    {
        var suffix = Kind switch
        {
            ChordKind.Minor => "m",
            ChordKind.Diminished => "dim",
            ChordKind.Dominant7 => "7",
            ChordKind.Major7 => "maj7",
            ChordKind.Minor7 => "m7",
            ChordKind.Suspended4 => "sus4",
            _ => string.Empty,
        };
        return Spelling.Name(key.PlaceOf(Root)) + suffix + (Bass is { } bass && bass != Root ? "/" + NoteName(key, bass) : string.Empty);
    }

    /// <summary>Its notes by name from the root up, in thirds: B♭ D♭ F♭, never B♭ C♯ E.</summary>
    public IReadOnlyList<string> Notes(MusicKey key)
    {
        var (root, chord) = (Root, this);
        return [.. Steps.Select(step => chord.NoteName(key, root + step))];
    }

    /// <summary>One note's name in this chord.</summary>
    public string NoteName(MusicKey key, int pitchClass)
    {
        var step = Spelling.Wrap(pitchClass - Root, 12);
        var place = key.PlaceOf(Root);
        return Spelling.Name(Steps.Contains(step) ? place + Spelling.FifthsUp(step) : key.PlaceOf(Spelling.Wrap(pitchClass, 12)));
    }
}

/// <summary>Spelling by the circle of fifths: C is 0, each sharp-ward step is one more, so a place is one written name.</summary>
internal static class Spelling
{
    private const string Letters = "FCGDAEB";

    public static int Wrap(int value, int by) => ((value % by) + by) % by;

    /// <summary>The place of a pitch class among the twelve starting at <paramref name="lowest"/>.</summary>
    public static int Place(int pitchClass, int lowest) => lowest + Wrap((pitchClass * 7) - lowest, 12);

    /// <summary>How far round the circle a chord's note is from its root.</summary>
    public static int FifthsUp(int semitones) => semitones switch
    {
        3 => -3,
        4 => 4,
        5 => -1,
        6 => -6,
        7 => 1,
        10 => -2,
        11 => 5,
        _ => 0,
    };

    public static string Name(int place)
    {
        var letter = Wrap(place + 1, 7);
        var raised = (place + 1 - letter) / 7;
        return Letters[letter] + (raised >= 0 ? new string('♯', raised) : new string('♭', -raised));
    }
}
