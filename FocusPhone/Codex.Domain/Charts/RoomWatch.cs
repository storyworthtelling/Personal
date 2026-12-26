namespace Codex.Domain.Charts;

/// <summary>What the room is like while a song is listened to.</summary>
public enum RoomState
{
    /// <summary>Too little has been heard to say.</summary>
    Settling,
    Well,

    /// <summary>The song is barely over the sound of the room.</summary>
    Faint,

    /// <summary>Something louder than the song, now or a moment ago.</summary>
    Loud,
}

/// <summary>One stroke of the song's loudness, and whether it was the room rather than the song.</summary>
public readonly record struct RoomStroke(float Height, bool Loud);

/// <summary>
/// Judges the room from the microphone alone, half a second at a time. A song through one speaker stays under a ceiling of
/// its own, so what goes well over it is the room; and the room is heard by itself before the song starts, which says
/// whether the song can be told from it. Something no louder than the song can't be told apart this way.
/// </summary>
/// <remarks>Times are in seconds. The microphone opens before the song starts, so each question says when that was.</remarks>
public sealed class RoomWatch(int sampleRate)
{
    private const double Window = 0.5;

    // Rendered songs, played clean and through a simulated phone, stay within 3.5 dB of their loudest seventh. The margin
    // hasn't met a real room.
    private const double Ceiling = 0.85;
    private const double OverTheSong = 8;

    private const double OverTheRoom = 8;
    private const double Dead = 1e-12;
    private const double JoinedWithin = 2;
    private const double Recent = 5;
    private const double StillLoud = 3;

    private readonly int samples = (int)(sampleRate * Window);
    private readonly List<double> powers = [];
    private double sum;
    private int held;

    public void Take(ReadOnlySpan<float> sound)
    {
        foreach (var sample in sound)
        {
            sum += sample * sample;
            if (++held == samples)
            {
                powers.Add(sum / samples);
                (sum, held) = (0, 0);
            }
        }
    }

    /// <summary>The microphone has handed over nothing at all for a while, as it does when something else has it.</summary>
    public bool IsDead => powers.Count >= 6 && powers.TakeLast(6).All(power => power < Dead);

    /// <param name="start">When the song started, or null while it hasn't.</param>
    public RoomState Now(double? start)
    {
        var now = powers.Count * Window;
        if (start is not { } from || now - from < Recent)
        {
            return RoomState.Settling;
        }
        return Loud(from, now).Any(stretch => stretch.To > now - from - StillLoud) ? RoomState.Loud
            : IsFaint(now - Recent, now, from) ? RoomState.Faint
            : RoomState.Well;
    }

    /// <summary>Where something was louder than the song, in the song's own time.</summary>
    public IReadOnlyList<LoudStretch> Loud(double start, double end)
    {
        var found = new List<LoudStretch>();
        var limit = CeilingOf(start, end) + OverTheSong;
        foreach (var at in Between(start, end).Where(at => Decibels(powers[at]) > limit))
        {
            var (from, to) = (Math.Max(0, (at * Window) - start), ((at + 1) * Window) - start);
            if (found.Count > 0 && from - found[^1].To <= JoinedWithin)
            {
                found[^1] = found[^1] with { To = to };
            }
            else
            {
                found.Add(new LoudStretch(from, to));
            }
        }
        return found;
    }

    /// <summary>The whole song was barely over the room.</summary>
    public bool IsFaint(double start, double end) => IsFaint(start, end, start);

    private bool IsFaint(double from, double to, double start) => OverRoom(from, to, start) is < OverTheRoom;

    /// <summary>How far the song stood over the room, in decibels, or null when the room was never heard alone.</summary>
    public double? OverRoom(double start, double end) => OverRoom(start, end, start);

    private double? OverRoom(double from, double to, double start)
    {
        var (song, room) = (Between(from, to).ToList(), Between(0, start).ToList());
        return song.Count == 0 || room.Count == 0 ? null : At(song, 0.5) - At(room, 0.5);
    }

    /// <summary>The loudest moment against the song's own ceiling, in decibels.</summary>
    public double OverSong(double start, double end)
    {
        var heard = Between(start, end).ToList();
        return heard.Count == 0 ? 0 : At(heard, 1) - At(heard, Ceiling);
    }

    /// <summary>The loudness drawn as far as it has been heard, of <paramref name="count"/> strokes for the whole song.</summary>
    public IReadOnlyList<RoomStroke> Strokes(double start, double length, int count)
    {
        var end = Math.Min(powers.Count * Window, start + length);
        if (length <= 0 || end <= start)
        {
            return [];
        }

        var loud = Loud(start, end);
        var each = length / count;
        var strokes = new List<(double Height, bool Loud)>();
        for (var at = 0; at < count && start + ((at + 1) * each) <= end + 1e-6; at++)
        {
            var (from, to) = (at * each, (at + 1) * each);
            // A stroke can be shorter than a window, so it takes whichever it falls in.
            var first = Math.Min(powers.Count - 1, (int)((start + from) / Window));
            var last = Math.Clamp((int)Math.Ceiling((start + to) / Window), first + 1, powers.Count);
            strokes.Add((Math.Sqrt(powers.Skip(first).Take(last - first).Average()), loud.Any(stretch => stretch.From < to && stretch.To > from)));
        }

        var loudest = strokes.Select(stroke => stroke.Height).DefaultIfEmpty(0).Max();
        return [.. strokes.Select(stroke => new RoomStroke(loudest <= 0 ? 0 : (float)(stroke.Height / loudest), stroke.Loud))];
    }

    private double CeilingOf(double start, double end)
    {
        var heard = Between(start, end).ToList();
        return heard.Count == 0 ? double.MaxValue : At(heard, Ceiling);
    }

    // The windows wholly inside a stretch.
    private IEnumerable<int> Between(double from, double to)
    {
        var first = (int)Math.Ceiling((from / Window) - 1e-6);
        var last = Math.Min(powers.Count, (int)Math.Floor((to / Window) + 1e-6));
        return Enumerable.Range(first, Math.Max(0, last - first));
    }

    private double At(List<int> windows, double share)
    {
        var levels = windows.Select(at => Decibels(powers[at])).Order().ToList();
        return levels[(int)Math.Round((levels.Count - 1) * share)];
    }

    private static double Decibels(double power) => 10 * Math.Log10(Math.Max(power, Dead));
}

/// <summary>
/// Holds a recording to one unbroken take. What the microphone has heard and where the song says it is move together; the
/// gap between them is when the song started, and a gap that changes means it stalled, jumped or was paused.
/// </summary>
public sealed class OneTake
{
    private const double Settled = 5;
    private const double Slack = 1;
    private const int Strikes = 3;
    private const int Kept = 8;

    private readonly List<double> recent = [];
    private int strikes;

    /// <summary>When the song started, in the recording's seconds.</summary>
    public double? Start { get; private set; }

    public bool Broken { get; private set; }

    /// <param name="heard">How much has been recorded, in seconds.</param>
    /// <param name="position">Where the song says it is.</param>
    public void Observe(double heard, double position)
    {
        if (position <= 0 || Broken)
        {
            return;
        }

        var start = heard - position;
        if (Start is { } known && position > Settled)
        {
            strikes = Math.Abs(start - known) > Slack ? strikes + 1 : 0;
            Broken = strikes >= Strikes;
            return;
        }

        // A player can say it is playing a moment before it is, so the first seconds are only believed once they agree.
        recent.Add(start);
        if (recent.Count > Kept)
        {
            recent.RemoveAt(0);
        }
        Start = recent.Order().ElementAt(recent.Count / 2);
    }
}
