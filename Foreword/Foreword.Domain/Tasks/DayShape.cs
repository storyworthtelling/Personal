namespace Foreword.Domain.Tasks;

/// <summary>
/// The two edges of one person's day that decide a band: when their own work starts and when the
/// children go to bed. Each is optional, because an install may not have set either, and a missing
/// edge is simply not an edge.
/// </summary>
public readonly record struct DayShape(TimeOnly? WorkStart, TimeOnly? Bedtime);
