namespace Storyworthtelling.Things;

/// <summary>How a thing has been answering, which is the order of the Things list: the worst first.</summary>
public enum ThingHealth
{
    NotAnswering,
    Slow,
    Steady,

    /// <summary>Found, and never asked yet.</summary>
    Unknown,
}

/// <summary>One ask, kept as long as it can matter.</summary>
public sealed record ThingAsk(DateTimeOffset At, ThingOutcome Outcome, int Milliseconds);

/// <summary>
/// The last week of asks of one thing. It isn't answering once its last two asks came to nothing, since one lost message is
/// ordinary Wi-Fi; it is slow when more than one answer in five took over a second or never came.
/// </summary>
public sealed record ThingRecord(IReadOnlyList<ThingAsk> Asks)
{
    public static readonly ThingRecord Empty = new([]);

    /// <summary>The owner's own measure of a light that works: on within a second by day.</summary>
    public static readonly TimeSpan Quick = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan Kept = TimeSpan.FromDays(7);
    private const int Most = 200;
    private const int SilentInARow = 2;
    private const int EnoughToJudge = 5;

    public ThingRecord With(DateTimeOffset at, ThingAnswer answer) => new(
        Asks.Append(new ThingAsk(at, answer.Outcome, (int)answer.Took.TotalMilliseconds))
            .Where(ask => at - ask.At <= Kept)
            .TakeLast(Most)
            .ToList());

    public ThingHealth Health(DateTimeOffset now)
    {
        var recent = Asks.Where(ask => now - ask.At <= Kept).ToList();
        if (recent.Count == 0)
        {
            return ThingHealth.Unknown;
        }

        if (recent[^1].Outcome == ThingOutcome.Refused
            || (recent.Count >= SilentInARow && recent.TakeLast(SilentInARow).All(ask => ask.Outcome != ThingOutcome.Answered)))
        {
            return ThingHealth.NotAnswering;
        }

        var poor = recent.Count(ask => ask.Outcome != ThingOutcome.Answered || ask.Milliseconds > Quick.TotalMilliseconds);
        return recent.Count >= EnoughToJudge && poor * 5 > recent.Count ? ThingHealth.Slow : ThingHealth.Steady;
    }
}
