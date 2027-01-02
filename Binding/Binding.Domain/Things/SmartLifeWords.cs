using Storyworthtelling.Things;
using Storyworthtelling.Time;

namespace Binding.Domain.Things;

/// <summary>What Settings, under Connections, says about Smart Life.</summary>
public static class SmartLifeWords
{
    /// <summary>The id its health is kept under, frozen.</summary>
    public const string CredentialId = "smart-life";

    public const string Hint =
        "From a free project at iot.tuya.com: its Access ID and Access Secret. Link your Smart Life app to the project first, under Devices. "
        + "They’re kept in the vault, and your other phone finds them there.";

    public static string Done(int keys) => $"Binding can work {Quantities.Count(keys, "thing")} from Smart Life. Look for them next.";

    /// <summary>What went wrong and the step to go back to. Null when nothing did.</summary>
    public static string? Problem(TuyaKeysOutcome outcome) => outcome switch
    {
        TuyaKeysOutcome.Got => null,
        TuyaKeysOutcome.WrongCodes => "Tuya doesn’t know those codes. Copy both again from the project’s Overview page.",
        TuyaKeysOutcome.NoAppLinked => "The project has no things in it. Link your Smart Life app to it, under Devices, then Link App Account.",
        TuyaKeysOutcome.NotAllowed => "The project isn’t allowed to list your things. Under Service API, add IoT Core to it.",
        TuyaKeysOutcome.TrialOver => "Tuya’s trial of IoT Core has run out. Extend it at iot.tuya.com, under Cloud. What you already have keeps working.",
        TuyaKeysOutcome.Unreachable => "Couldn’t reach Tuya. Try again when you have a connection.",
        _ => "Tuya turned Binding away without saying why. Try again in a while.",
    };
}
