namespace Codex.Domain.Calls;

/// <summary>Where a ringing call is answered.</summary>
public enum AnswerRoute
{
    /// <summary>Flyleaf's own answer screen, which answers and declines through Telecom.</summary>
    FlyleafScreen,

    /// <summary>The phone app's full-screen intent, when Flyleaf may not answer calls itself.</summary>
    DialerScreen,
}

/// <summary>What the answer screen does as the call moves on.</summary>
public enum AnswerScreenStep
{
    Stay,
    OpenInCall,
    Close,
}

/// <summary>What happened on the answer screen, for the log loop.</summary>
public enum AnswerScreenAct
{
    Shown,
    Answered,
    Declined,
    OpenedPhoneApp,
    AnswerRefused,
    DeclineRefused,
}

/// <summary>
/// Flyleaf's answer screen (Phase 2, release 1). The phone app's own full screen opens when a call rings, then
/// shrinks to a strip at the top while the phone is in use, and the lockdown's disabled status bar leaves the strip
/// nowhere to be found. So Flyleaf keeps a screen of its own up while the call rings, answers or declines it through
/// Telecom (<c>ANSWER_PHONE_CALLS</c>, which the device owner grants itself), and hands over to the phone app's
/// in-call screen once it is answered. Without the permission the phone app's screen opens as before.
/// </summary>
public static class AnswerScreen
{
    public const string UnknownCaller = "Unknown caller";

    /// <summary>The caller as the phone app's notification names them; its title is the name or the number.</summary>
    public static string Caller(string? title) => string.IsNullOrWhiteSpace(title) ? UnknownCaller : title.Trim();

    public static AnswerRoute Route(bool canAnswer) => canAnswer ? AnswerRoute.FlyleafScreen : AnswerRoute.DialerScreen;

    /// <summary>
    /// The screen stays while the call rings. Answered from it, it opens the phone app's in-call screen; answered
    /// anywhere else, declined, or ended, it closes and leaves the owner where they were (the shelf keeps a way back).
    /// </summary>
    public static AnswerScreenStep Next(CallNoticeKind kind, bool answered) => kind switch
    {
        CallNoticeKind.Incoming => AnswerScreenStep.Stay,
        CallNoticeKind.Ongoing when answered => AnswerScreenStep.OpenInCall,
        _ => AnswerScreenStep.Close,
    };

    /// <summary>One line for the log loop: the act, and a refusal's type. Never the caller.</summary>
    public static string Line(AnswerScreenAct act, string? failure = null) => act switch
    {
        AnswerScreenAct.Shown => "CALL Incoming: Flyleaf’s answer screen is up",
        AnswerScreenAct.Answered => "CALL answered from Flyleaf’s answer screen",
        AnswerScreenAct.Declined => "CALL declined from Flyleaf’s answer screen",
        AnswerScreenAct.OpenedPhoneApp => "CALL opened the phone app’s screen from Flyleaf’s answer screen",
        AnswerScreenAct.AnswerRefused => $"CALL answer refused ({failure ?? "unknown"})",
        AnswerScreenAct.DeclineRefused => $"CALL decline refused ({failure ?? "unknown"})",
        _ => $"CALL {act}",
    };
}
