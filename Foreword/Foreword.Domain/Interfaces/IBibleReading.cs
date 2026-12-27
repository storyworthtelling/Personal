using Foreword.Domain.Reading;

namespace Foreword.Domain.Interfaces;

/// <summary>The year's reading plan: what it asks for on a day, or null when there is no plan or it doesn't cover the day.</summary>
public interface IReadingPlan
{
    Task<PlanDay?> ForAsync(DateOnly date, CancellationToken cancellationToken);
}

/// <summary>A passage's words. Never throws for a failed call: the problem says what went wrong.</summary>
public interface IScriptureText
{
    Task<ScriptureText> ReadAsync(BiblePassage passage, CancellationToken cancellationToken);
}

/// <summary>A morning's readings with their words, or null when there are none to print.</summary>
public interface IMorningReadings
{
    Task<MorningReading?> ForAsync(DateOnly date, CancellationToken cancellationToken);
}
