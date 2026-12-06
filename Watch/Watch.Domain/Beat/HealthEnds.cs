namespace Watch.Domain.Beat;

/// <summary>Why the system ended an exercise, from Health Services' end reason.</summary>
public enum SystemEnd
{
    PermissionLost,
    PauseExpired,
    MissingListener,
    Superseded,
    Unknown,
}

/// <summary>The word for an end the system chose (P14 D4).</summary>
public static class HealthEnds
{
    public static BeatHealthEvent Said(SystemEnd why) => why switch
    {
        SystemEnd.PermissionLost => BeatHealthEvent.EndedPermissionLost,
        SystemEnd.PauseExpired => BeatHealthEvent.EndedPauseExpired,
        SystemEnd.MissingListener => BeatHealthEvent.EndedMissingListener,
        SystemEnd.Superseded => BeatHealthEvent.EndedSuperseded,
        _ => BeatHealthEvent.EndedBySystem,
    };
}
