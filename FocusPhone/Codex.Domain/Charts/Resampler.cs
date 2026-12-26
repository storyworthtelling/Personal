namespace Codex.Domain.Charts;

/// <summary>
/// Turns one channel of sound at any rate into the rate the note model listens at, as it arrives, so a long song is never
/// held twice. Each new sample is weighed from those around it by a windowed sinc, which keeps out what the lower rate
/// can't hold: folded back, a cymbal would read as notes nobody played.
/// </summary>
public sealed class Resampler
{
    private const int Reach = 16; // of the slower rate's samples, each side
    private const int Steps = 256; // of the kernel between two samples

    private readonly double ratio;
    private readonly double scale;
    private readonly int half;
    private readonly float[] kernel;
    private readonly List<float> waiting = [];
    private long firstWaiting;
    private long arrived;
    private long made;

    public Resampler(int fromRate, int toRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fromRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(toRate);
        ratio = (double)fromRate / toRate;
        scale = Math.Min(1, 1 / ratio);
        half = (int)Math.Ceiling(Reach / scale);
        kernel = new float[(half * Steps) + 2];
        for (var i = 0; i < kernel.Length; i++)
        {
            var x = (double)i / Steps;
            var window = x >= half ? 0 : 0.5 + (0.5 * Math.Cos(Math.PI * x / half));
            var angle = Math.PI * x * scale * 0.95;
            kernel[i] = (float)(window * scale * 0.95 * (angle == 0 ? 1 : Math.Sin(angle) / angle));
        }
    }

    /// <summary>Takes the next stretch of sound and hands on what can be made of it so far.</summary>
    public void Take(ReadOnlySpan<float> samples, Action<float> made)
    {
        foreach (var sample in samples)
        {
            waiting.Add(sample);
        }
        arrived += samples.Length;
        Make(made, arrived - half);
        Forget();
    }

    /// <summary>The sound has ended: hands on the rest.</summary>
    public void Finish(Action<float> made) => Make(made, arrived);

    private void Make(Action<float> hand, long before)
    {
        for (var centre = made * ratio; centre < before; centre = ++made * ratio)
        {
            var sum = 0f;
            var from = Math.Max(firstWaiting, (long)Math.Ceiling(centre - half));
            var to = Math.Min(arrived - 1, (long)Math.Floor(centre + half));
            for (var at = from; at <= to; at++)
            {
                sum += waiting[(int)(at - firstWaiting)] * kernel[(int)(Math.Abs(at - centre) * Steps)];
            }
            hand(sum);
        }
    }

    private void Forget()
    {
        var keepFrom = Math.Max(firstWaiting, (long)(made * ratio) - half - 1);
        waiting.RemoveRange(0, (int)Math.Min(waiting.Count, keepFrom - firstWaiting));
        firstWaiting = keepFrom;
    }
}
