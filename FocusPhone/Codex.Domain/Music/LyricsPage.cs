namespace Codex.Domain.Music;

/// <summary>How one line of the words is set on the turned-over clipping.</summary>
public enum LyricLook
{
    /// <summary>Untimed words: set plainly, nothing followed.</summary>
    Plain,

    /// <summary>Already sung: the soft ink.</summary>
    Sung,

    /// <summary>Being sung: the Serif, with a band of Playing's colour behind it.</summary>
    Now,

    /// <summary>The next few: full ink, readable before they arrive.</summary>
    Coming,

    /// <summary>Further on: the soft ink again.</summary>
    Far,
}

/// <summary>
/// The turned-over clipping's rules (the Score card's approved board 1): the line being sung in a band, the lines
/// before it faded, the next four in full ink, an instrumental as three quiet dots so the band has somewhere to rest,
/// a tap on a timed line going to it, and the side last shown remembered for the next song.
/// </summary>
public static class LyricsPage
{
    /// <summary>How many lines after the sung one stay in full ink.</summary>
    public const int ComingLines = 4;

    /// <summary>An instrumental, where a timed file has an empty line.</summary>
    public const string RestDots = "· · ·";

    public static LyricLook Look(Lyrics lyrics, int index, int lit)
    {
        if (!lyrics.Timed)
        {
            return LyricLook.Plain;
        }

        if (index == lit)
        {
            return LyricLook.Now;
        }

        if (index < lit)
        {
            return LyricLook.Sung;
        }

        return index - lit <= ComingLines ? LyricLook.Coming : LyricLook.Far;
    }

    /// <summary>A timed empty line: a rest, which the band can land on.</summary>
    public static bool IsRest(Lyrics lyrics, int index) =>
        lyrics.Timed && index >= 0 && index < lyrics.Lines.Count && string.IsNullOrWhiteSpace(lyrics.Lines[index].Text);

    public static string Words(Lyrics lyrics, int index) =>
        IsRest(lyrics, index) ? RestDots : lyrics.Lines[index].Text;

    /// <summary>Where a tap on a line goes, or null for untimed words.</summary>
    public static TimeSpan? GoTo(Lyrics lyrics, int index) =>
        lyrics.Timed && index >= 0 && index < lyrics.Lines.Count ? lyrics.Lines[index].At : null;

    /// <summary>Whether a new song turns over to its words once they arrive.</summary>
    public static bool OpensOnWords(bool rememberedWords, Lyrics lyrics) => rememberedWords && !lyrics.IsEmpty;
}
