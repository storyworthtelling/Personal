namespace Storyworthtelling.Diagnostics;

/// <summary>
/// The sources every app shares (audit 08 §31). Pulp wrote "vault" where the others wrote "Vault", and a contract line
/// went under its app's name, so the digest could not group one fault across apps. A source is one word, which the
/// reader splits a line on, so a name with a space is joined with a hyphen.
/// </summary>
public static class LogSources
{
    public const string Vault = "Vault";
    public const string Drive = "Drive";
    public const string Worker = "Worker";
    public const string Permission = "Permission";
    public const string Crash = "Crash";
    public const string Exit = "Exit";

    /// <summary>The main-thread watchdog's lines: a stall's frames and how long it took (<see cref="StallWatch"/>).</summary>
    public const string Stall = "Stall";

    /// <summary>The reMarkable cloud: the document route, the sync route it falls back to, and what each answered.</summary>
    public const string Remarkable = "Remarkable";

    /// <summary>Wave on the watch: its lines, relayed to Score and written into Score's log (P14 C4).</summary>
    public const string Wave = "Wave";

    /// <summary>Beat on the watch: its lines, relayed to Constitution and written into Constitution's log (P14 release D fix round, part 2).</summary>
    public const string Beat = "Beat";

    /// <summary>Dash on the watch: its lines, relayed to Post and written into Post's log (Release 2).</summary>
    public const string Dash = "Dash";

    /// <summary>A call to an outside service: <c>Http:plaid</c>.</summary>
    public static string Http(string service) => "Http:" + Word(service);

    /// <summary>A cross-app contract's send or receipt: <c>Contract:usage</c>.</summary>
    public static string Contract(string name) => "Contract:" + Word(name);

    private static string Word(string name) => string.Join('-', name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
