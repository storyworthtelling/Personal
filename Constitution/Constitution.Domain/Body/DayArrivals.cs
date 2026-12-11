namespace Constitution.Domain.Body;

/// <summary>
/// The writers of Health Connect records, as words. A record's data origin is a package name, which Body uses only to
/// tell two writers apart (<see cref="DailyReadings"/>); a log line names the writer by one of these words instead, so the
/// trail never carries a package name, yet still says whether the watch's data came through Fitbit (A65).
/// </summary>
public static class DataOrigins
{
    /// <summary>Fitbit's Android app: the Pixel Watch's own data reaches Health Connect through it.</summary>
    public const string FitbitPackage = "com.fitbit.FitbitMobile";

    /// <summary>Google Fit, which also writes steps and sleep on some phones.</summary>
    public const string FitPackage = "com.google.android.apps.fitness";

    /// <summary>The word for a writer: fitbit, fit, constitution (Beat's sessions, written back), unknown (no origin given) or other.</summary>
    public static string Word(string origin)
    {
        ArgumentNullException.ThrowIfNull(origin);
        return origin switch
        {
            FitbitPackage => "fitbit",
            FitPackage => "fit",
            ConstitutionIdentity.ApplicationId => "constitution",
            "" => "unknown",
            _ => "other",
        };
    }
}

/// <summary>
/// W-9.1.1 (A27): the watch's all-day steps, resting heart rate and sleep are not sent by Beat; Fitbit writes them to Health
/// Connect and Body reads them there with its existing reads. So each Body pass says, for yesterday (a whole day for every
/// one of the three; a night belongs to the day it ended), whether each arrived and from which writers, as words and record
/// counts. The weekly log loop reads it: "nothing arrived" or "only empty records" is a problem phrase
/// (<see cref="Diagnostics.TrailLevel"/>), so a pipe that stops shows up within the week. Never a value.
/// </summary>
public static class DayArrivals
{
    /// <summary>The signals the watch records all day, through Fitbit.</summary>
    public static IReadOnlyList<BodySignal> Watched { get; } = [BodySignal.Steps, BodySignal.RestingHeartRate, BodySignal.Sleep];

    /// <summary>The line for <paramref name="day"/>: what arrived for it and from whom, counted.</summary>
    /// <exception cref="ArgumentException"><paramref name="signal"/> is not one of <see cref="Watched"/>.</exception>
    public static string Line(BodySignal signal, IEnumerable<HealthSample> samples, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (!Watched.Contains(signal))
        {
            throw new ArgumentException($"{signal} is not one the watch records all day.", nameof(signal));
        }

        var prefix = $"body yesterday {BodySignals.Id(signal)}: ";
        var ofDay = samples.Where(sample => sample.Day == day).ToList();
        if (ofDay.Count == 0)
        {
            return prefix + "nothing arrived";
        }

        var arrived = ofDay.Any(sample => double.IsFinite(sample.Amount) && sample.Amount > 0);
        var writers = ofDay
            .GroupBy(sample => DataOrigins.Word(sample.Origin), StringComparer.Ordinal)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key} ({group.Count()} {(group.Count() == 1 ? "record" : "records")})");
        return prefix + (arrived ? "arrived" : "only empty records") + ", from " + string.Join(", ", writers);
    }
}
