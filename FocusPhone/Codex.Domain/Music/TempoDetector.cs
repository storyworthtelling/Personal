namespace Codex.Domain.Music;

/// <summary>What a passage of audio says about its own tempo.</summary>
/// <param name="Bpm">The beat it repeats at most strongly.</param>
/// <param name="Strength">How strongly, 0 to 1: how alike the music's hits are one, two, three and four beats apart.</param>
public sealed record TempoReading(double Bpm, double Strength)
{
    /// <summary>
    /// Below this the passage has no steady beat worth the name (speech, a rubato piano, birdsong), and the song stays
    /// unmeasured: a wrong tempo is worse than none, since a workout would play music that doesn't keep step.
    /// </summary>
    public const double Sure = 0.16;

    /// <summary>The tempo to keep, or null when the passage isn't sure of one.</summary>
    public int? Kept => Strength >= Sure ? (int)Math.Round(Bpm, MidpointRounding.AwayFromZero) : null;
}

/// <summary>
/// Finds the tempo of a passage of music from its sound alone, for a song no tag and no catalog gives one for.
///
/// Three steps: how much louder each band of the sound gets from one hundredth of a second to the next (a drum, a strummed
/// chord and a sung syllable all show as a spike); how alike that series is to itself a while later; and the beat whose
/// first four multiples are all alike, weighed toward the tempos music is usually counted at. It may still come out at half
/// or double what a person would tap, which costs nothing here: a workout's pool counts both (<see cref="TempoPool"/>).
/// </summary>
public static class TempoDetector
{
    /// <summary>The slowest and fastest beat looked for.</summary>
    public const double Slowest = 55;
    public const double Fastest = 200;

    /// <summary>Less than this isn't enough beats to tell a tempo from a coincidence.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromSeconds(12);

    /// <summary>Which listening filled a stored answer: raised when this learns to hear better, so unsure songs are heard again.</summary>
    public const int Version = 1;

    /// <summary>How much of a song is listened to: enough beats to be sure, little enough to fetch.</summary>
    public static readonly TimeSpan Passage = TimeSpan.FromSeconds(45);

    private const int WorkingRate = 11_025; // the beat lives well under 5 kHz
    internal const int StepsPerSecond = 100;
    private const int Window = 512;
    private const int Bands = 24;
    private const double LowestBand = 40;
    private const double UsualBpm = 120;
    private const int Multiples = 4;

    /// <summary>Which part of a song to listen to: its middle, clear of a slow opening and a fade.</summary>
    public static (TimeSpan From, TimeSpan Length) PassageOf(Track track)
    {
        var length = track.Duration < Passage ? track.Duration : Passage;
        return ((track.ClipStart ?? TimeSpan.Zero) + ((track.Duration - length) / 2), length);
    }

    /// <summary>Reads one channel of audio, samples from -1 to 1. Null for silence or a passage too short.</summary>
    public static TempoReading? Read(ReadOnlySpan<float> samples, int sampleRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (samples.Length < Shortest.TotalSeconds * sampleRate)
        {
            return null;
        }

        return ReadHits(Hits(samples, sampleRate));
    }

    /// <summary>How hard the music hits at each hundredth of a second, for finding the beats themselves (a chord chart).</summary>
    internal static double[] Hits(ReadOnlySpan<float> samples, int sampleRate)
    {
        var (thinned, rate) = Thin(samples, sampleRate);
        return Hits(thinned, rate);
    }

    internal static TempoReading? ReadHits(double[] hits)
    {
        var alike = Alike(hits, (int)(StepsPerSecond * 60 / Slowest * (Multiples + 1)));
        return alike is null ? null : Best(alike);
    }

    // Averaging whole groups of samples is a coarse low-pass, and enough: nothing here listens to pitch.
    private static (float[] Samples, double Rate) Thin(ReadOnlySpan<float> samples, int sampleRate)
    {
        var group = Math.Max(1, sampleRate / WorkingRate);
        var thinned = new float[samples.Length / group];
        for (var i = 0; i < thinned.Length; i++)
        {
            var sum = 0f;
            foreach (var sample in samples.Slice(i * group, group))
            {
                sum += sample;
            }
            thinned[i] = sum / group;
        }
        return (thinned, (double)sampleRate / group);
    }

    // How much louder the bands got at each step, less the second around it, so a loud chorus doesn't outweigh a quiet verse.
    private static double[] Hits(float[] samples, double rate)
    {
        var steps = (int)((samples.Length - Window) / rate * StepsPerSecond);
        var bandOf = BandOfBin(rate);
        var taper = new double[Window];
        for (var i = 0; i < Window; i++)
        {
            taper[i] = 0.5 - (0.5 * Math.Cos(2 * Math.PI * i / Window));
        }

        var real = new double[Window];
        var imaginary = new double[Window];
        var before = new double[Bands];
        var raw = new double[steps];
        for (var step = 0; step < steps; step++)
        {
            var from = (int)(step * rate / StepsPerSecond);
            for (var i = 0; i < Window; i++)
            {
                real[i] = samples[from + i] * taper[i];
                imaginary[i] = 0;
            }
            Fourier.Forward(real, imaginary);

            var now = new double[Bands];
            for (var bin = 1; bin < Window / 2; bin++)
            {
                if (bandOf[bin] is >= 0 and var band)
                {
                    now[band] += Math.Sqrt((real[bin] * real[bin]) + (imaginary[bin] * imaginary[bin]));
                }
            }
            for (var band = 0; band < Bands; band++)
            {
                now[band] = Math.Log(1 + (10 * now[band]));
                raw[step] += step == 0 ? 0 : Math.Max(0, now[band] - before[band]);
            }
            before = now;
        }

        var hits = new double[steps];
        for (var step = 0; step < steps; step++)
        {
            var from = Math.Max(0, step - (StepsPerSecond / 2));
            var to = Math.Min(steps, step + (StepsPerSecond / 2));
            hits[step] = Math.Max(0, raw[step] - raw.AsSpan(from, to - from).ToArray().Average());
        }
        return hits;
    }

    private static int[] BandOfBin(double rate)
    {
        var highest = rate / 2;
        var bands = new int[Window / 2];
        for (var bin = 0; bin < bands.Length; bin++)
        {
            var frequency = bin * rate / Window;
            bands[bin] = frequency < LowestBand
                ? -1
                : Math.Min(Bands - 1, (int)(Bands * Math.Log(frequency / LowestBand) / Math.Log(highest / LowestBand)));
        }
        return bands;
    }

    // How alike the hits are to themselves so many steps later: 1 for the same, 0 for no relation. Null for silence.
    private static double[]? Alike(double[] hits, int furthest)
    {
        var average = hits.Average();
        var centred = hits.Select(hit => hit - average).ToArray();
        var whole = centred.Sum(hit => hit * hit) / centred.Length;
        if (whole < 1e-9)
        {
            return null;
        }

        var alike = new double[Math.Min(furthest + 2, centred.Length / 2)];
        for (var lag = 0; lag < alike.Length; lag++)
        {
            var sum = 0.0;
            for (var i = 0; i + lag < centred.Length; i++)
            {
                sum += centred[i] * centred[i + lag];
            }
            alike[lag] = sum / (centred.Length - lag) / whole;
        }
        return alike;
    }

    private static TempoReading? Best(double[] alike)
    {
        TempoReading? best = null;
        var most = double.NegativeInfinity;
        for (var bpm = Slowest; bpm <= Fastest; bpm += 0.25)
        {
            var beat = StepsPerSecond * 60 / bpm;
            var strength = 0.0;
            for (var multiple = 1; multiple <= Multiples; multiple++)
            {
                strength += Near(alike, beat * multiple) / Multiples;
            }

            var octaves = Math.Log2(bpm / UsualBpm);
            var weighed = strength * Math.Exp(-0.5 * octaves * octaves);
            if (weighed > most)
            {
                most = weighed;
                best = new TempoReading(bpm, Math.Clamp(strength, 0, 1));
            }
        }
        return best;
    }

    // Between two steps, in proportion; past the end, nothing is alike.
    private static double Near(double[] alike, double lag)
    {
        var at = (int)lag;
        return at + 1 >= alike.Length ? 0 : alike[at] + ((lag - at) * (alike[at + 1] - alike[at]));
    }
}
