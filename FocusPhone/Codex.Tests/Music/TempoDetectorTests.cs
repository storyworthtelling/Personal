using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>The detector over music made here, whose tempo is therefore known.</summary>
public class TempoDetectorTests
{
    private const int Rate = 44_100;

    [Theory]
    [InlineData(70)]
    [InlineData(92)]
    [InlineData(100)]
    [InlineData(120)]
    [InlineData(128)]
    [InlineData(143)]
    [InlineData(165)]
    [InlineData(174)]
    public void ASongWithDrumsReadsAtItsTempo(int bpm)
    {
        var reading = TempoDetector.Read(Song(bpm, seconds: 30), Rate)!;

        Assert.NotNull(reading.Kept);
        AssertKeepsStep(bpm, reading.Bpm);
    }

    [Fact]
    public void AThreeFourSongReadsAtItsTempo()
    {
        AssertKeepsStep(150, TempoDetector.Read(Song(150, seconds: 30, beatsInABar: 3), Rate)!.Bpm);
    }

    // 48 kHz thins to a rate that isn't a round number of steps, so an error here shows as a tempo that is a little off.
    [Theory]
    [InlineData(22_050)]
    [InlineData(32_000)]
    [InlineData(48_000)]
    [InlineData(96_000)]
    public void TheSampleRateMakesNoDifference(int rate)
    {
        AssertKeepsStep(128, TempoDetector.Read(Song(128, seconds: 30, rate: rate), rate)!.Bpm);
    }

    [Fact]
    public void ALoudChorusDoesNotDrownAQuietVerse()
    {
        var song = Song(112, seconds: 30);
        for (var i = 0; i < song.Length / 2; i++)
        {
            song[i] *= 0.08f;
        }

        AssertKeepsStep(112, TempoDetector.Read(song, Rate)!.Bpm);
    }

    [Fact]
    public void HitsWithNoBeatKeepNothing()
    {
        var random = new Random(7);
        var samples = Hiss(seconds: 30, 0.01f, random);
        for (var at = 0.0; at < 29; at += 0.15 + (random.NextDouble() * 0.9))
        {
            Strike(samples, Rate, at, 180, 0.6);
        }

        Assert.Null(TempoDetector.Read(samples, Rate)?.Kept);
    }

    [Fact]
    public void SteadyNoiseKeepsNothing() =>
        Assert.Null(TempoDetector.Read(Hiss(seconds: 30, 0.3f, new Random(3)), Rate)?.Kept);

    [Fact]
    public void SilenceHasNoTempo() => Assert.Null(TempoDetector.Read(new float[Rate * 30], Rate));

    [Fact]
    public void APassageTooShortHasNoTempo() => Assert.Null(TempoDetector.Read(Song(120, seconds: 8), Rate));

    [Theory]
    [InlineData(240, 97.5, 45)] // the middle of a four-minute song
    [InlineData(30, 0, 30)]     // all of a short one
    public void ThePassageIsTheSongsMiddle(int seconds, double from, int length)
    {
        var track = Tr() with { Duration = TimeSpan.FromSeconds(seconds) };

        Assert.Equal((TimeSpan.FromSeconds(from), TimeSpan.FromSeconds(length)), TempoDetector.PassageOf(track));
    }

    [Fact]
    public void AHiddenTracksPassageIsInItsOwnPartOfTheFile()
    {
        var track = Tr() with { Duration = TimeSpan.FromSeconds(145), ClipStart = TimeSpan.FromSeconds(600) };

        Assert.Equal(TimeSpan.FromSeconds(650), TempoDetector.PassageOf(track).From);
    }

    // As the workout's pool counts it: a person would tap 87 or 174 to the same song and be in step either way.
    private static void AssertKeepsStep(double expected, double actual)
    {
        var off = new[] { 0.5, 1, 2 }.Min(count => Math.Abs((actual * count) - expected));
        Assert.True(off <= 1, $"{actual} doesn't keep step with {expected}");
    }

    private static Track Tr() => new("1", "Harbour Light", "Mara Lind", "Tides", "", 1, 1, "Folk", TimeSpan.FromMinutes(4));

    // Kick on the strong beats, snare between, a quiet hat on every half beat, and a held chord that changes each bar.
    private static float[] Song(double bpm, int seconds, int beatsInABar = 4, int rate = Rate)
    {
        var samples = Hiss(seconds, 0.005f, new Random(1), rate);
        var beat = 60 / bpm;
        for (var half = 0; half * beat / 2 < seconds - 1; half++)
        {
            var at = half * beat / 2;
            Strike(samples, rate, at, 4_000, 0.08);
            if (half % 2 == 0)
            {
                Strike(samples, rate, at, half / 2 % beatsInABar == 0 ? 60 : 220, 0.5);
            }
        }
        for (var i = 0; i < samples.Length; i++)
        {
            var chord = 220 * Math.Pow(2, (int)(i / (double)rate / (beat * beatsInABar)) % 5 / 12.0);
            samples[i] += (float)(0.1 * Math.Sin(2 * Math.PI * chord * i / rate));
        }
        return samples;
    }

    private static void Strike(float[] samples, int rate, double at, double pitch, double loudness)
    {
        var from = (int)(at * rate);
        for (var i = 0; i < rate / 8 && from + i < samples.Length; i++)
        {
            samples[from + i] += (float)(loudness * Math.Exp(-i / (rate * 0.03)) * Math.Sin(2 * Math.PI * pitch * i / rate));
        }
    }

    private static float[] Hiss(int seconds, float loudness, Random random, int rate = Rate)
    {
        var samples = new float[rate * seconds];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = loudness * (float)((random.NextDouble() * 2) - 1);
        }
        return samples;
    }
}
