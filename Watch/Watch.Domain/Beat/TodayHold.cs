namespace Watch.Domain.Beat;

/// <summary>
/// Today's answer from Constitution, held in memory only (P14 D3, W-7.1.2): the watch keeps no plan on disk. It is shown
/// only on its own day, and asked again when the day has turned or it is more than <see cref="Fresh"/> old (a swap made on the
/// phone that morning reaches the wrist within that). It goes with the process. Pure; one per process, used on the main thread.
/// </summary>
public sealed class TodayHold
{
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    private BeatToday? held;
    private DateTimeOffset askedAt;

    public static TodayHold Shared { get; } = new();

    public void Keep(BeatToday today, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(today);
        held = today;
        askedAt = at;
    }

    /// <summary>The answer for <paramref name="day"/>, or null when none is held for it.</summary>
    public BeatToday? For(DateOnly day) => held is { } today && today.Day == day ? today : null;

    public bool NeedsAsk(DateOnly day, DateTimeOffset now) => For(day) is null || now - askedAt >= Fresh;
}
