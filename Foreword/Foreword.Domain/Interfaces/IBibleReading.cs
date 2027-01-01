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

/// <summary>The owner's own reading: a chapter over two days, with the commentaries scanned for it.</summary>
public interface IOwnReadings
{
    /// <summary>Today's, or null when there is none or nothing is scanned for the chapter.</summary>
    Task<OwnReading?> ForAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>What today's Read Bible line says under it, or null when the owner has no reading of their own.</summary>
    Task<string?> LineAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>It is on the tablet, so its Read Bible box counts from here.</summary>
    void Landed(OwnReading reading, DateOnly date);

    /// <summary>The Read Bible box was checked on that day's page.</summary>
    void Checked(DateOnly page);
}
