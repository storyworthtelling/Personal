namespace Watch.Domain.Dash;

/// <summary>What the system's dictation gave back (Release 2).</summary>
public enum DictationOutcome
{
    /// <summary>Words came back.</summary>
    Words,

    /// <summary>It closed with nothing said, or nothing it heard.</summary>
    Empty,

    /// <summary>The owner backed out of it.</summary>
    Cancelled,

    /// <summary>This watch has no dictation to open.</summary>
    Unavailable,
}

/// <summary>How a dictation ended, from what the system's screen handed back (Release 2).</summary>
public static class Dictations
{
    /// <param name="returned">Whether the screen came back with a result rather than being backed out of.</param>
    /// <param name="said">The words it gave, if any.</param>
    public static DictationOutcome Of(bool returned, string? said) =>
        !returned ? DictationOutcome.Cancelled
        : string.IsNullOrWhiteSpace(said) ? DictationOutcome.Empty
        : DictationOutcome.Words;
}

/// <summary>How a call back from the wrist went (Release 2).</summary>
public enum DialOutcome
{
    /// <summary>The platform took the call to place.</summary>
    Placed,

    /// <summary>Post holds no number for that correspondence.</summary>
    NoNumber,

    /// <summary>Dash may not place calls: the permission was refused.</summary>
    NotAllowed,

    /// <summary>The platform refused to place it.</summary>
    Refused,

    /// <summary>The phone wasn't in reach, or didn't answer, so there was no number to ring.</summary>
    NoPhone,
}
