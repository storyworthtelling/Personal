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

    private const string BeatWrist = "Watch/Beat.Wear";

    private const string BeatWristLog = "Watch/Beat.Wear/BeatLog.cs";

    private static readonly string[] BeatHoles = ["contract", "read.Version", "BeatCodec.Version", "reader", "outcome", "count", "typeName", "wristEvent", "healthEvent", "TempoCue.Version"];

    private static readonly string[] BeatParameters =
        ["string path", "Exception failure", "ContractRead<BeatMessage> read", "BeatEnd reader", "BeatOutcome outcome", "int count = 0", "BeatWristEvent wristEvent",
         "BeatHealthEvent healthEvent", "TempoSendOutcome outcome"];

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

    [Fact]
    public void TheBeatWristLogsOnlyBeatLines()
    {
        // P14 D3: the wrist holds a finished session (heart, cadence, sets) until Constitution keeps it, and today's plan in
        // memory; its log holds neither. Every line goes through BeatLog, as a BeatLogLines line or a plain literal.
        var sources = Sources(BeatWrist).ToList();
        Assert.Contains(sources, source => source.Path == BeatWristLog);
        foreach (var file in new[] { "ConstitutionLink.cs", "HandBack.cs", "PendingSessions.cs", "QuietHold.cs", "SessionActivity.cs", "TodayActivity.cs", "PhoneNearListener.cs", "HealthSession.cs", "SensorAccess.cs", "TempoCourier.cs" })
        {
            Assert.Contains(sources, source => source.Path.EndsWith(file, StringComparison.Ordinal));
        }

        var other = sources.Where(source => source.Path != BeatWristLog)
            .SelectMany(source => LogCall().Matches(Code(source.Text)).Select(match => $"{source.Path}: {match.Value}"))
            .ToList();
        Assert.True(other.Count == 0, "Beat on the wrist logs through BeatLog only:\n" + string.Join("\n", other));

        var calls = sources.SelectMany(source => CallsOf(Code(source.Text), BeatWristCall()).Select(call => (source.Path, Call: call))).ToList();
        Assert.NotEmpty(calls);
        var payload = calls.Where(entry => !IsBeatWristLine(entry.Call)).Select(entry => $"{entry.Path}: {entry.Call}").ToList();
        Assert.True(payload.Count == 0, "A Beat wrist log line that could carry a payload:\n" + string.Join("\n", payload));
    }

    [Fact]
    public void TheBeatWristsLogWritesTheLineAndTheShapeOnly()
    {
        var code = Code(Read(BeatWristLog));
        var calls = LogCalls(code).ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.Matches(@"^Log\.(?:Info|Warn)\(Tag, (?:line|Shape\(line, failure\))\)$", Regex.Replace(call, @"\s+", " ")));
        Assert.Contains("GetType().FullName", code, StringComparison.Ordinal);
        Assert.DoesNotContain(".Message", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BeatLog.Info($\"Sent {session.Id}\")")]
    [InlineData("BeatLog.Info(exercise.Name)")]
    [InlineData("BeatLog.Warn(\"Held \" + count)")]
    [InlineData("BeatLog.Quiet(BeatLogLines.Sent(path), failure)")]
    [InlineData("BeatLog.Info(BeatLogLines.Sent(path), bpm)")]
    public void TheBeatWristRuleSeesAPayload(string call)
    {
        Assert.False(IsBeatWristLine(call));
    }

    [Theory]
    [InlineData("BeatLog.Info(BeatLogLines.Outcome(WatchIdentity.BeatSessionPath, BeatOutcome.Kept))")]
    [InlineData("BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.QuietNoAccess))")]
    [InlineData("BeatLog.Quiet(\"BEAT a session would not seal\", failure)")]
    public void TheBeatWristRuleLeavesItsLinesAlone(string call)
    {
        Assert.True(IsBeatWristLine(call));
    }

    // A Beat wrist line: BeatLog.Info or Warn with a BeatLogLines line or a plain literal, or BeatLog.Quiet with a plain literal
    // and the exception.
    private static bool IsBeatWristLine(string call)
    {
        var open = call.IndexOf('(');
        var name = Regex.Replace(call[..open], @"\s", string.Empty);
        var arguments = Arguments(call[(open + 1)..^1]);
        if (call.Contains("$\"", StringComparison.Ordinal) || arguments.Count == 0)
        {
            return false;
        }

        var message = arguments[0];
        var line = message.StartsWith("BeatLogLines.", StringComparison.Ordinal) && !message.Contains('+', StringComparison.Ordinal)
            || PlainLiteral().IsMatch(message);
        return name switch
        {
            "BeatLog.Info" or "BeatLog.Warn" => arguments.Count == 1 && line,
            "BeatLog.Quiet" => arguments.Count == 2 && PlainLiteral().IsMatch(message),
            _ => false,
        };
    }

    [GeneratedRegex(@"\bBeatLog\s*\.\s*\w+\s*\(")]
    private static partial Regex BeatWristCall();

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
