namespace Codex.Domain.Music;

/// <summary>What the clipping on Playing shows.</summary>
public enum PlayingSide
{
    Cover,
    Words,

    /// <summary>The song's chart, following along.</summary>
    Chords,
}

/// <summary>Turning the clipping over: cover, words, chords, and round again, passing over what the song hasn't got.</summary>
public static class PlayingSides
{
    public static PlayingSide Next(PlayingSide from, bool words, bool chords) => from switch
    {
        PlayingSide.Cover when words => PlayingSide.Words,
        PlayingSide.Cover or PlayingSide.Words when chords => PlayingSide.Chords,
        _ => PlayingSide.Cover,
    };

    /// <summary>The side a song shows for the one last turned to.</summary>
    public static PlayingSide Shown(PlayingSide wanted, bool words, bool chords) => wanted switch
    {
        PlayingSide.Chords when chords => PlayingSide.Chords,
        PlayingSide.Chords or PlayingSide.Words when words => PlayingSide.Words,
        _ => PlayingSide.Cover,
    };

    /// <param name="oldWords">What a Score with only the first two sides kept.</param>
    public static PlayingSide Read(string? kept, bool oldWords) =>
        Enum.TryParse<PlayingSide>(kept, out var side) ? side : oldWords ? PlayingSide.Words : PlayingSide.Cover;

    /// <summary>The clipping read aloud, with what a tap turns it to.</summary>
    public static string Said(PlayingSide side, bool words, bool chords)
    {
        var next = Next(side, words, chords);
        return next == side ? $"The {Name(side)}." : $"The {Name(side)}. Tap for the {Name(next)}.";
    }

    public static string Name(PlayingSide side) => side switch
    {
        PlayingSide.Words => "words",
        PlayingSide.Chords => "chords",
        _ => "cover",
    };
}
