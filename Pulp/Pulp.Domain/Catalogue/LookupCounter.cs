namespace Pulp.Domain.Catalogue;

/// <summary>The outside sources Pulp looks titles up in.</summary>
public enum LookupSource
{
    StreamingAvailability,
    TvMaze,
    /// <summary>Retired with its key (D374); kept so an older count still reads.</summary>
    Omdb,
    YouTube,

    /// <summary>MLB's own Stats API (D208).</summary>
    MlbStats,

    /// <summary>ESPN's public JSON (D208).</summary>
    Espn,

    /// <summary>The calendar file the PWHL's own site offers for syncing to a calendar (D354).</summary>
    PwhlCalendar,

    /// <summary>Wikidata's public SPARQL endpoint, for a film's published US certification (D374).</summary>
    Wikidata,
}

/// <summary>
/// Counts each request sent to a source, for Diagnostics (D261: the allowance is recorded there and
/// never raised as a notice). The clients count; nothing else reads the count back into the app.
/// </summary>
public interface ILookupCounter
{
    void Counted(LookupSource source);
}
