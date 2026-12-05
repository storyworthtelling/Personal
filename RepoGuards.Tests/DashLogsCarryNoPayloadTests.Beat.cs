using System.Text.RegularExpressions;

namespace RepoGuards.Tests;

/// <summary>
/// Beat (P14 D1) is held to Dash's rule, and more is at stake: <c>beat/session</c> carries Body values (heart rates, cadence,
/// distance) by design, and the log never does (plan §2.5, §5; the suite's Body rule). <c>BeatLogLines</c> takes no message
/// and fills its lines from a path, a version, a word, a count and an exception's type name; the codec and the rules in
/// <c>Watch.Domain/Beat</c> log nothing at all (<see cref="TheCodecAndTheRelayNeverLog"/>). Constitution's listener and carrier
/// (<c>Constitution.Android/Beat</c>, P14 D2) log only those lines, a plain literal, or an exception by its shape; and the phone's
/// own Beat rules (<c>Constitution.Infrastructure/Beat</c>) log nothing at all.
/// </summary>
public partial class DashLogsCarryNoPayloadTests
{
    private const string BeatLines = "Watch/Watch.Domain/Beat/BeatLogLines.cs";

    private const string ConstitutionBeat = "Constitution/Constitution.Android/Beat";

    private const string ConstitutionBeatRules = "Constitution/Constitution.Infrastructure/Beat";

    private static readonly string[] BeatHoles = ["contract", "read.Version", "BeatCodec.Version", "reader", "outcome", "count", "typeName"];

    private static readonly string[] BeatParameters =
        ["string path", "Exception failure", "ContractRead<BeatMessage> read", "BeatEnd reader", "BeatOutcome outcome", "int count = 0"];

    [Fact]
    public void TheBeatLinesAreFilledFromNoPayload()
    {
        var code = Code(Read(BeatLines));
        var holes = Interpolated().Matches(code)
            .SelectMany(literal => Hole().Matches(literal.Value).Select(hole => hole.Groups["value"].Value.Trim()))
            .ToList();

        Assert.NotEmpty(holes);
        var other = holes.Where(hole => !BeatHoles.Contains(hole, StringComparer.Ordinal)).Distinct().ToList();
        Assert.True(other.Count == 0, "A Beat log line filled from something other than a path, version, word, count or type name:\n" + string.Join("\n", other));
    }

    [Fact]
    public void TheBeatLinesTakeNoMessage()
    {
        var code = Code(Read(BeatLines));
        var signatures = PublicMethod().Matches(code).ToList();

        Assert.NotEmpty(signatures);
        var parameters = signatures
            .SelectMany(signature => signature.Groups["parameters"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(parameter => !BeatParameters.Contains(parameter, StringComparer.Ordinal))
            .Distinct()
            .ToList();

        Assert.True(parameters.Count == 0, "A Beat log line that takes more than a path, a read, a word or a count:\n" + string.Join("\n", parameters));
    }

    [Fact]
    public void ConstitutionsBeatLogsOnlyBeatLines()
    {
        var sources = Sources(ConstitutionBeat).ToList();
        Assert.Contains(sources, source => source.Path.EndsWith("BeatListener.cs", StringComparison.Ordinal));

        var calls = sources.SelectMany(source => LogCalls(Code(source.Text)).Select(call => (source.Path, Call: call))).ToList();
        Assert.NotEmpty(calls);
        var other = calls.Where(entry => !IsBeatLine(entry.Call)).Select(entry => $"{entry.Path}: {entry.Call}").ToList();

        Assert.True(other.Count == 0,
            "Constitution's Beat half logs a BeatLogLines line or a plain literal through HeadLog, and an exception only by its shape (HeadLog.Quiet):\n"
            + string.Join("\n", other));
    }

    [Fact]
    public void ConstitutionsBeatRulesNeverLog()
    {
        var sources = Sources(ConstitutionBeatRules).ToList();
        Assert.NotEmpty(sources);

        var calls = sources.SelectMany(source => LogCalls(Code(source.Text)).Select(call => $"{source.Path}: {call}")).ToList();

        Assert.True(calls.Count == 0, "The phone's Beat rules hold sessions and the birthdate's limits; they log nothing:\n" + string.Join("\n", calls));
    }

    // A Constitution Beat line: HeadLog.Info or Warn with a BeatLogLines line or a plain literal, or HeadLog.Quiet with a plain
    // literal and the exception; never an interpolation, a concatenation or a value.
    private static bool IsBeatLine(string call)
    {
        var open = call.IndexOf('(');
        var name = Regex.Replace(call[..open], @"\s", string.Empty);
        var arguments = Arguments(call[(open + 1)..^1]);
        if (call.Contains("$\"", StringComparison.Ordinal) || arguments.Count < 2)
        {
            return false;
        }

        var message = arguments[1];
        var line = message.StartsWith("BeatLogLines.", StringComparison.Ordinal) && !message.Contains('+', StringComparison.Ordinal)
            || PlainLiteral().IsMatch(message);
        return name switch
        {
            "HeadLog.Info" or "HeadLog.Warn" => arguments.Count == 2 && line,
            "HeadLog.Quiet" => arguments.Count == 3 && PlainLiteral().IsMatch(message),
            _ => false,
        };
    }
}
