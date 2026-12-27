using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>
/// Everything worked out about a song, kept so it is worked out once: the key, the beats, the chords, the tune, the bass and
/// the sections, and every note heard, which the piano score is written from. The recording itself is never kept.
/// </summary>
/// <param name="Version">The <see cref="ChartMaker.Version"/> that made it.</param>
/// <param name="BlankBars">Bars the room drowned out, left for the owner to fill in.</param>
/// <param name="Moved">How many half steps the owner moved the key, for every instrument alike.</param>
/// <param name="Capo">The fret the owner put the capo on, or null for the easiest.</param>
/// <param name="Piece">What was played, or null when nothing has said yet.</param>
public sealed record SongChart(
    int Version,
    MusicKey Key,
    BeatGrid Grid,
    IReadOnlyList<PlacedChord> Chords,
    IReadOnlyList<LineNote> Melody,
    IReadOnlyList<LineNote> Bass,
    IReadOnlyList<ChartSection> Sections,
    IReadOnlyList<HeardNote> Notes,
    IReadOnlyList<int> BlankBars,
    int Moved = 0,
    int? Capo = null,
    PieceKind? Piece = null)
{
    /// <summary>The key it is played in now.</summary>
    public MusicKey PlayedKey => Key.Moved(Moved);

    public bool IsBlank(int bar) => BlankBars.Contains(bar);
}

/// <summary>A stretch of the recording something in the room drowned out, in seconds.</summary>
public readonly record struct LoudStretch(double From, double To);

/// <summary>What Score is doing while it makes a chart, in order.</summary>
public enum ChartStep
{
    Beat,
    Notes,
    Chords,
    Lines,
}

/// <summary>
/// Makes a chart from one whole recording. Each step reads the whole song and starts only once the one before it is
/// finished, so nothing can be missed or land out of order.
/// </summary>
public static class ChartMaker
{
    public const int Version = 2;

    /// <summary>A chart an older Score made, with its lines written from its notes as they are now. What the owner put right
    /// isn't touched.</summary>
    public static SongChart Renewed(SongChart chart) => chart.Version >= Version ? chart : chart with
    {
        Version = Version,
        Melody = LineFinder.Melody(chart.Notes, chart.Grid),
        Bass = LineFinder.Bass(chart.Notes, chart.Grid),
    };

    /// <param name="sound">The whole song, one channel at <see cref="NoteFinder.SampleRate"/>.</param>
    /// <param name="words">The song's words, when there are any: timed ones name its sections.</param>
    /// <param name="loud">Where the room was too loud to hear: those bars are left blank, never guessed.</param>
    /// <param name="progress">Told the step, and how much of it is done.</param>
    /// <returns>The chart, or null when no notes could be heard.</returns>
    public static SongChart? Make(
        ReadOnlyMemory<float> sound,
        INoteModel model,
        Lyrics? words,
        IReadOnlyList<LoudStretch> loud,
        Action<ChartStep, double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Invoke(ChartStep.Beat, 0);
        var beats = BeatFinder.Beats(sound.Span, NoteFinder.SampleRate);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Invoke(ChartStep.Notes, 0);
        var heard = NoteFinder.Find(sound, model, share => progress?.Invoke(ChartStep.Notes, share), cancellationToken);
        if (BeatFinder.Bars(beats, heard) is not { } grid || heard.Count == 0)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Invoke(ChartStep.Chords, 0);
        var blank = Enumerable.Range(0, grid.Bars)
            .Where(bar => loud.Any(stretch => stretch.From < grid.Beats[(bar + 1) * grid.BeatsInBar] && stretch.To > grid.BarStart(bar)))
            .ToList();
        var notes = OutsideThe(blank, heard, grid);
        var (key, chords) = ChordFinder.Find(notes, grid);

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Invoke(ChartStep.Lines, 0);
        return new SongChart(
            Version,
            key,
            grid,
            chords,
            LineFinder.Melody(notes, grid),
            LineFinder.Bass(notes, grid),
            SectionFinder.Find(grid, chords, words),
            notes,
            blank);
    }

    // A note held into a blank bar stops at it, and one struck in it is not believed.
    private static IReadOnlyList<HeardNote> OutsideThe(List<int> blank, IReadOnlyList<HeardNote> notes, BeatGrid grid)
    {
        if (blank.Count == 0)
        {
            return notes;
        }

        var kept = new List<HeardNote>();
        foreach (var note in notes)
        {
            // The hair's breadth a note may be early for its bar.
            var bar = (int)Math.Floor((grid.PlaceOf(note.Start) + 0.12) / grid.BeatsInBar);
            if (blank.Contains(bar))
            {
                continue;
            }

            var next = blank.Where(other => other > bar).Select(other => grid.BarStart(other)).DefaultIfEmpty(double.MaxValue).Min();
            kept.Add(note with { End = Math.Min(note.End, next) });
        }
        return kept;
    }
}
