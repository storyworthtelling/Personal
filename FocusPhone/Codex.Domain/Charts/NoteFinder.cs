namespace Codex.Domain.Charts;

/// <summary>
/// The note model: given one window of sound, how surely each piano key is sounding, and is being struck, at each moment.
/// (Basic Pitch, Spotify's, Apache 2.0.)
/// </summary>
public interface INoteModel
{
    /// <param name="window"><see cref="NoteFinder.WindowSamples"/> samples at <see cref="NoteFinder.SampleRate"/>.</param>
    /// <param name="sounding">Filled with <see cref="NoteFinder.WindowFrames"/> rows of <see cref="NoteFinder.Keys"/>.</param>
    /// <param name="struck">Filled the same way.</param>
    void Listen(float[] window, float[] sounding, float[] struck);
}

/// <summary>
/// Finds the notes in a whole recording. The model hears two seconds at a time, so the song is given to it in overlapping
/// windows, in order, and only the middle of each answer is kept, where it had heard both sides. The notes are picked once
/// every window is in, so none is cut at a window's edge.
/// </summary>
public static class NoteFinder
{
    public const int SampleRate = 22_050;
    public const int Hop = 256;
    public const int WindowSamples = (2 * SampleRate) - Hop;
    public const int WindowFrames = 172;
    public const int Keys = 88;
    public const int LowestPitch = 21;

    private const int Overlap = 30;
    private const int KeptFrames = WindowFrames - Overlap;
    private const int Lead = Overlap / 2 * Hop;
    private const int WindowHop = WindowSamples - (Overlap * Hop);

    private const float StruckEnough = 0.5f;
    private const float SoundingEnough = 0.3f;
    private const int QuietFramesEndIt = 11;
    private const int ShortestFrames = 6;

    /// <summary>The notes in the recording, in the order they start.</summary>
    /// <param name="progress">Told how much has been heard, 0 to 1.</param>
    public static IReadOnlyList<HeardNote> Find(
        ReadOnlyMemory<float> sound, INoteModel model, Action<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var windows = ((sound.Length + Lead) + WindowHop - 1) / WindowHop;
        var frames = windows * KeptFrames;
        var sounding = new float[frames * Keys];
        var struck = new float[frames * Keys];
        var window = new float[WindowSamples];
        var (windowSounding, windowStruck) = (new float[WindowFrames * Keys], new float[WindowFrames * Keys]);

        for (var w = 0; w < windows; w++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(window);
            var from = (w * WindowHop) - Lead;
            var first = Math.Max(0, from);
            var count = Math.Min(sound.Length, from + WindowSamples) - first;
            if (count > 0)
            {
                sound.Span.Slice(first, count).CopyTo(window.AsSpan(first - from));
            }

            model.Listen(window, windowSounding, windowStruck);
            Array.Copy(windowSounding, Overlap / 2 * Keys, sounding, w * KeptFrames * Keys, KeptFrames * Keys);
            Array.Copy(windowStruck, Overlap / 2 * Keys, struck, w * KeptFrames * Keys, KeptFrames * Keys);
            progress?.Invoke((w + 1.0) / windows);
        }

        return Pick(sounding, struck, (double)sound.Length / SampleRate);
    }

    /// <summary>When a frame of the joined answer is, in seconds.</summary>
    public static double TimeOf(int frame)
    {
        var (window, within) = Math.DivRem(frame, KeptFrames);
        return (((double)window * WindowHop) + (within * Hop)) / SampleRate;
    }

    /// <summary>
    /// The model's authors' own way of reading its answer: from the last strike back to the first, each key is followed for
    /// as long as it sounds, and what it accounts for is taken off that key and its neighbors; then whatever still sounds
    /// without a strike is a note too.
    /// </summary>
    internal static IReadOnlyList<HeardNote> Pick(float[] sounding, float[] struck, double length)
    {
        var frames = sounding.Length / Keys;
        var strikes = WithSuddenSounds(sounding, struck, frames);
        var left = (float[])sounding.Clone();
        var notes = new List<HeardNote>();

        for (var start = frames - 2; start >= 1; start--)
        {
            for (var key = Keys - 1; key >= 0; key--)
            {
                var strike = strikes[(start * Keys) + key];
                if (strike < StruckEnough || strike <= strikes[((start - 1) * Keys) + key] || strike <= strikes[((start + 1) * Keys) + key])
                {
                    continue;
                }

                var end = start + 1;
                var quiet = 0;
                while (end < frames - 1 && quiet < QuietFramesEndIt)
                {
                    quiet = left[(end * Keys) + key] < SoundingEnough ? quiet + 1 : 0;
                    end++;
                }
                end -= quiet;
                if (end - start > ShortestFrames)
                {
                    TakeOff(left, start, end, key);
                    Add(start, end, key);
                }
            }
        }

        foreach (var (at, key) in LoudestFirst(sounding))
        {
            if (left[(at * Keys) + key] <= SoundingEnough)
            {
                continue;
            }

            var end = Follow(left, at, key, frames, +1);
            var start = Follow(left, at, key, frames, -1);
            if (end - start > ShortestFrames)
            {
                Add(start, end, key);
            }
        }

        return [.. notes.OrderBy(note => note.Start).ThenBy(note => note.Pitch)];

        void Add(int start, int end, int key)
        {
            var sum = 0.0;
            for (var frame = start; frame < end; frame++)
            {
                sum += sounding[(frame * Keys) + key];
            }

            if (TimeOf(start) < length)
            {
                notes.Add(new HeardNote(TimeOf(start), Math.Min(length, TimeOf(end)), key + LowestPitch, sum / (end - start)));
            }
        }
    }

    // A key that grows louder all at once was struck, whether or not the model said so.
    private static float[] WithSuddenSounds(float[] sounding, float[] struck, int frames)
    {
        var sudden = new float[sounding.Length];
        for (var i = 2 * Keys; i < frames * Keys; i++)
        {
            sudden[i] = Math.Max(0, Math.Min(sounding[i] - sounding[i - Keys], sounding[i] - sounding[i - (2 * Keys)]));
        }

        var most = sudden.Length == 0 ? 0 : sudden.Max();
        if (most <= 0)
        {
            return struck;
        }

        var scale = struck.Max() / most;
        for (var i = 0; i < sudden.Length; i++)
        {
            sudden[i] = Math.Max(struck[i], sudden[i] * scale);
        }
        return sudden;
    }

    private static void TakeOff(float[] left, int start, int end, int key)
    {
        for (var frame = start; frame < end; frame++)
        {
            for (var near = Math.Max(0, key - 1); near <= Math.Min(Keys - 1, key + 1); near++)
            {
                left[(frame * Keys) + near] = 0;
            }
        }
    }

    private static List<(int Frame, int Key)> LoudestFirst(float[] sounding)
    {
        var loud = new List<int>();
        for (var i = 0; i < sounding.Length; i++)
        {
            if (sounding[i] > SoundingEnough)
            {
                loud.Add(i);
            }
        }
        loud.Sort((a, b) => sounding[b] != sounding[a] ? sounding[b].CompareTo(sounding[a]) : a.CompareTo(b));
        return [.. loud.Select(i => Math.DivRem(i, Keys))];
    }

    // Walks out from a moment for as long as the key sounds, taking off what it passes, and says where it stopped.
    private static int Follow(float[] left, int from, int key, int frames, int step)
    {
        left[(from * Keys) + key] = 0;
        var at = from + step;
        var quiet = 0;
        while (at > 0 && at < frames - 1 && quiet < QuietFramesEndIt)
        {
            quiet = left[(at * Keys) + key] < SoundingEnough ? quiet + 1 : 0;
            TakeOff(left, at, at + 1, key);
            at += step;
        }
        return step > 0 ? at - 1 - quiet : at + 1 + quiet;
    }
}
