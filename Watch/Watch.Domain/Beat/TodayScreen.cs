namespace Watch.Domain.Beat;

/// <summary>What stood between the wrist and Constitution's answer.</summary>
public enum BeatTrouble
{
    NoPhone,
    NoAnswer,
    Unreadable,
}

/// <summary>
/// Today's workout as the mockup draws it (P14 D3, W-7.1.2, A25): the title, "35 min · 5 exercises", Start, and the
/// morning's change under it; "Rest day" with no Start; and the quiet line (WD §6), one plain sentence while the phone is
/// asked or when it could not be, under the last answer when one is held. Beat records; it shows no plan beyond today's.
/// </summary>
public sealed record TodayScreen(string? Title, string? Summary, string? Change, bool Startable, string? Quiet)
{
    public static TodayScreen Of(BeatToday? today, BeatTrouble? trouble, bool asking)
    {
        var quiet = trouble is { } stood ? BeatWords.For(stood) : asking && today is null ? BeatWords.Asking : null;
        if (today is null)
        {
            return new TodayScreen(null, null, null, false, quiet);
        }
        var change = BeatWords.Change(today.Change);
        return today.Workout is { } workout
            ? new TodayScreen(BeatWords.Title(workout.Kind), BeatWords.Summary(workout.Length, workout.Exercises.Count), change, workout.Exercises.Count > 0, quiet)
            : new TodayScreen(BeatWords.RestDay, null, change, false, quiet);
    }
}
