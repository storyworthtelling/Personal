using Codex.Domain.Charts;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Charts;

public class ChartMakerTests
{
    private const int Rate = NoteFinder.SampleRate;

    private static readonly InventedSong Song = new()
    {
        Chords = ["Ab", "Eb/G", "Fm7", "Db", "Ab", "Eb", "Db", "Eb7", "Ab", "Eb/G", "Fm7", "Db"],
        Tune = [(80, 2), (82, 2), (79, 4), (80, 3), (77, 1), (77, 4), (84, 2), (80, 2)],
    };

    /// <summary>Answers as the real model does for the invented song: the keys that sound, and those struck, frame by frame.</summary>
    private sealed class KnowsTheSong(IReadOnlyList<HeardNote> notes) : INoteModel
    {
        private int window;

        public int Windows => window;

        public void Listen(float[] sound, float[] sounding, float[] struck)
        {
            Assert.Equal(NoteFinder.WindowSamples, sound.Length);
            Array.Clear(sounding);
            Array.Clear(struck);
            var from = ((window++ * (NoteFinder.WindowSamples - (30 * NoteFinder.Hop))) - (15 * NoteFinder.Hop)) / (double)Rate;
            foreach (var note in notes)
            {
                var first = (int)Math.Round((note.Start - from) * Rate / NoteFinder.Hop);
                var last = (int)Math.Round((note.End - from) * Rate / NoteFinder.Hop);
                for (var frame = Math.Max(0, first); frame < Math.Min(NoteFinder.WindowFrames, last); frame++)
                {
                    sounding[(frame * NoteFinder.Keys) + note.Pitch - NoteFinder.LowestPitch] = (float)note.Loudness;
                }
                if (first >= 0 && first < NoteFinder.WindowFrames)
                {
                    struck[(first * NoteFinder.Keys) + note.Pitch - NoteFinder.LowestPitch] = 0.9f;
                }
            }
        }
    }

    [Fact]
    public void TheNotesComeBackAcrossTheWindows()
    {
        // Every note is there once, however the two-second windows cut the song.
        var notes = Song.Notes();
        var found = NoteFinder.Find(Song.Sound(Rate), new KnowsTheSong(notes));

        Assert.InRange(found.Count, notes.Count * 0.97, notes.Count * 1.03);
        Assert.All(notes.Where(note => note.Pitch < 48), note =>
            Assert.Contains(found, other => other.Pitch == note.Pitch && Math.Abs(other.Start - note.Start) < 0.025 && Math.Abs(other.End - note.End) < 0.06));
        Assert.All(found, note => Assert.InRange(note.Loudness, 0.3, 1));
    }

    [Fact]
    public void AWholeSongBecomesAChartInOrder()
    {
        var steps = new List<ChartStep>();
        var last = (Step: ChartStep.Beat, Share: 0.0);

        var chart = ChartMaker.Make(Song.Sound(Rate), new KnowsTheSong(Song.Notes()), Lyrics.None, [], (step, share) =>
        {
            if (steps.Count == 0 || steps[^1] != step)
            {
                steps.Add(step);
            }
            else
            {
                Assert.True(share >= last.Share);
            }
            last = (step, share);
        })!;

        Assert.Equal([ChartStep.Beat, ChartStep.Notes, ChartStep.Chords, ChartStep.Lines], steps);
        Assert.Equal("A♭", chart.Key.Name);
        Assert.InRange(chart.Grid.BeatsPerMinute, 91, 93);
        Assert.Equal(["A♭", "E♭/G", "Fm7", "D♭"], chart.Chords.Take(4).Select(chord => chord.Chord.Name(chart.Key)));
        Assert.Contains(chart.Melody, note => note.Pitch == 84);
        Assert.NotEmpty(chart.Bass);
        Assert.NotEmpty(chart.Sections);
    }

    [Fact]
    public void ABarTheRoomDrownedIsLeftBlank()
    {
        var bar = 4 * Song.Beat;
        var loud = new LoudStretch(Song.Lead + (4 * bar) + 0.1, Song.Lead + (5 * bar) + 0.3);

        var chart = ChartMaker.Make(Song.Sound(Rate), new KnowsTheSong(Song.Notes()), Lyrics.None, [loud])!;

        var bars = Enumerable.Range(0, chart.Grid.Bars).Where(chart.IsBlank).ToList();
        Assert.Equal(2, bars.Count);
        foreach (var blank in bars)
        {
            var (from, to) = (blank * 4, (blank + 1) * 4);
            Assert.DoesNotContain(chart.Chords, chord => chord.Beat < to && chord.Beat + chord.Beats > from);
            Assert.DoesNotContain(chart.Melody.Concat(chart.Bass), note => note.Step < to * 4 && note.End > from * 4);
        }
    }

    [Fact]
    public void SilenceMakesNoChart() => Assert.Null(ChartMaker.Make(new float[Rate * 10], new KnowsTheSong([]), Lyrics.None, []));

    [Fact]
    public void AskedToStopItStops()
    {
        using var stop = new CancellationTokenSource();
        var model = new KnowsTheSong(Song.Notes());
        Assert.Throws<OperationCanceledException>(() => ChartMaker.Make(Song.Sound(Rate), model, Lyrics.None, [], (step, _) =>
        {
            if (step == ChartStep.Notes)
            {
                stop.Cancel();
            }
        }, stop.Token));
        Assert.InRange(model.Windows, 0, 2);
    }

    [Fact]
    public void AChartIsKeptWhole()
    {
        var chart = ChartMaker.Make(Song.Sound(Rate), new KnowsTheSong(Song.Notes()), Lyrics.None, [new LoudStretch(1, 2)])!;
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var store = new ChartStore(connection);

        Assert.Null(store.Load("song"));
        store.Save("song", chart, "Song", DateTimeOffset.UnixEpoch);
        store.Save("song", chart, "Song", DateTimeOffset.UnixEpoch);
        var kept = store.Load("song")!;

        Assert.Equal(["song"], store.Ids());
        Assert.Equal(SongChartCodec.Write(chart), SongChartCodec.Write(kept));
        Assert.Equal(chart.Key, kept.Key);
        Assert.Equal(chart.Chords.Select(chord => (chord.Beat, chord.Beats, chord.Chord, chord.Sure)), kept.Chords.Select(chord => (chord.Beat, chord.Beats, chord.Chord, chord.Sure)));
        Assert.Equal(chart.Chords[0].Others, kept.Chords[0].Others);
        Assert.Equal(chart.Melody, kept.Melody);
        Assert.Equal(chart.Bass, kept.Bass);
        Assert.Equal(chart.Sections, kept.Sections);
        Assert.Equal(chart.BlankBars, kept.BlankBars);
        Assert.Equal(chart.Notes.Count, kept.Notes.Count);
        Assert.All(chart.Notes.Zip(kept.Notes), pair => Assert.True(pair.First.Pitch == pair.Second.Pitch && Math.Abs(pair.First.Start - pair.Second.Start) < 0.001));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"v\":99}")]
    public void AChartThatWontReadIsNoChart(string text) => Assert.Null(SongChartCodec.Read(text));
}
