namespace Binding.Domain.Diagnostics;

/// <summary>Binding's key actions for the tap watch: the taps that start work in the background. Wire names in the logs.</summary>
public static class BindingKeyActions
{
    /// <summary>Find my things: answered once something is found, or the looking is over.</summary>
    public const string Find = "binding.find";

    /// <summary>A mending step: answered once the thing has been asked again.</summary>
    public const string Mend = "binding.mend";

    /// <summary>Turning a thing on or off, or blinking it, from the list.</summary>
    public const string Switch = "binding.switch";

    public const string SignIn = "binding.sign-in";

    /// <summary>Connecting Smart Life: answered once Tuya has said yes or no.</summary>
    public const string SmartLife = "binding.smart-life";

    public const string SendLogsNow = "binding.send-logs-now";

    public static IReadOnlyList<string> All { get; } = [Find, Mend, Switch, SignIn, SmartLife, SendLogsNow];
}
