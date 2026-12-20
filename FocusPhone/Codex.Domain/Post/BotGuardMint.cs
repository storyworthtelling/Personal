using System.Text.Json;

namespace Codex.Domain.Post;

/// <summary>How making the BotGuard token went.</summary>
public enum BotGuardOutcome
{
    Pending,
    Made,
    /// <summary>The Messages config had no account or request key (the sign-in didn't take).</summary>
    NoConfig,
    /// <summary>Google's challenge service answered with something other than a challenge.</summary>
    ChallengeRefused,
    /// <summary>Google's check script would not load into the page.</summary>
    InterpreterBlocked,
    ScriptFailed,
    TimedOut,
}

/// <summary>What the page answered: the outcome and, when made, the token's JSON for the bridge.</summary>
public sealed record BotGuardRead(BotGuardOutcome Outcome, string TokenJson);

/// <summary>
/// Google's security check for a Messages-for-Web pairing. Google refuses the pairing call with
/// 403 "The caller does not have permission" unless it carries a BotGuard token, which only a
/// real page can make: libgm's own script (gmbridge's BotGuardScript) runs in Post's sign-in page
/// once it has landed on messages.google.com, asks Google for a challenge, runs Google's check
/// script and answers with the token. The page's script cannot hand a promise back through the
/// web view, so it leaves its answer in <see cref="Slot"/> and Post reads the slot until it is
/// there or <see cref="Patience"/> runs out — no JavaScript interface is added to the page.
/// </summary>
public static class BotGuardMint
{
    /// <summary>Where the page leaves its answer: a string, the token's JSON.</summary>
    public const string Slot = "window.__postBotGuard";

    public static TimeSpan Patience { get; } = TimeSpan.FromSeconds(30);

    public static TimeSpan PollEvery { get; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The script to evaluate in the page: libgm's script, its answer left in the slot.</summary>
    public static string Start(string script)
    {
        var expression = script.Trim().TrimEnd(';').Trim();
        return Slot + " = null; Promise.resolve(" + expression + ").then("
            + "function (r) { " + Slot + " = (r && r.botguard_token) || JSON.stringify({ error: 'no token' }); }, "
            + "function (e) { " + Slot + " = JSON.stringify({ error: String((e && e.message) || e) }); }); 'started';";
    }

    /// <summary>The script that reads the slot back.</summary>
    public const string Poll = Slot;

    /// <summary>Reads what evaluating <see cref="Poll"/> returned (a JSON value, as the web view gives it).</summary>
    public static BotGuardRead Read(string? evaluated)
    {
        if (string.IsNullOrWhiteSpace(evaluated) || evaluated is "null" or "undefined")
        {
            return Pending;
        }
        string inner;
        try
        {
            using var outer = JsonDocument.Parse(evaluated);
            if (outer.RootElement.ValueKind != JsonValueKind.String)
            {
                return Failed(BotGuardOutcome.ScriptFailed);
            }
            inner = outer.RootElement.GetString() ?? string.Empty;
        }
        catch (JsonException)
        {
            return Failed(BotGuardOutcome.ScriptFailed);
        }
        if (inner.Length == 0)
        {
            return Pending;
        }
        try
        {
            using var answer = JsonDocument.Parse(inner);
            var root = answer.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failed(BotGuardOutcome.ScriptFailed);
            }
            if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String
                && error.GetString() is { Length: > 0 } words)
            {
                return Failed(Sort(words));
            }
            return Has(root, "token") && Has(root, "salt")
                ? new BotGuardRead(BotGuardOutcome.Made, inner)
                : Failed(BotGuardOutcome.ScriptFailed);
        }
        catch (JsonException)
        {
            return Failed(BotGuardOutcome.ScriptFailed);
        }
    }

    /// <summary>One log line for how it went. Words only: the token and the script's own words stay out.</summary>
    public static string Line(BotGuardOutcome outcome) => outcome switch
    {
        BotGuardOutcome.Made => "BOTGUARD made",
        BotGuardOutcome.TimedOut => "BOTGUARD timed out",
        BotGuardOutcome.Pending => "BOTGUARD pending",
        BotGuardOutcome.NoConfig => "BOTGUARD failed: no config",
        BotGuardOutcome.ChallengeRefused => "BOTGUARD failed: challenge refused",
        BotGuardOutcome.InterpreterBlocked => "BOTGUARD failed: check script blocked",
        _ => "BOTGUARD failed: script",
    };

    private static readonly BotGuardRead Pending = new(BotGuardOutcome.Pending, string.Empty);

    private static BotGuardRead Failed(BotGuardOutcome outcome) => new(outcome, string.Empty);

    private static bool Has(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrEmpty(value.GetString());

    // The script's own messages (libgm's botguard.js); anything else is the page failing.
    private static BotGuardOutcome Sort(string words) =>
        words.StartsWith("missing email or request key", StringComparison.Ordinal) ? BotGuardOutcome.NoConfig
        : words.StartsWith("unexpected Waa/Create response", StringComparison.Ordinal) ? BotGuardOutcome.ChallengeRefused
        : words.StartsWith("failed to load BotGuard interpreter", StringComparison.Ordinal) ? BotGuardOutcome.InterpreterBlocked
        : BotGuardOutcome.ScriptFailed;
}
