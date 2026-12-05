using System.Text.RegularExpressions;

namespace RepoGuards.Tests;

/// <summary>
/// Wave (P14 C1) is held to Dash's rule: its contracts carry titles, names and the queue between the phone and the wrist,
/// and the handed-over token between Score and Wave, by design; the log never does. <c>WaveLogLines</c> takes no message
/// and fills its lines from a path, a version, a word and a count; Score's listener (<c>Score.Android/Wave</c>) logs only
/// those lines, the keys lines, a plain literal, or an exception by its shape; and Wave on the watch logs through its one
/// <c>WaveLog</c> the same way, a failure by its type and frames only.
/// </summary>
public partial class DashLogsCarryNoPayloadTests
{
    private const string WaveLines = "Watch/Watch.Domain/Wave/WaveLogLines.cs";

    private const string ScoreListener = "FocusPhone/Score.Android/Wave";

    private const string WaveWrist = "Watch/Wave.Wear";

    private const string WaveWristLog = "Watch/Wave.Wear/WaveLog.cs";

    // The sources contract (P14 C2) shares the lines: its receipt reads a source message's version, and a sent line writes
    // whichever codec's own version constant the path names ("version").
    private static readonly string[] WaveHoles = ["contract", "read.Version", "WaveCodec.Version", "version", "reader", "outcome", "count", "typeName", "from"];

    private static readonly string[] WaveParameters =
    [
        "string path", "Exception failure", "ContractRead<WaveMessage> read", "ContractRead<SourceMessage> read", "WaveEnd reader",
        "WaveOutcome outcome", "int count = 0", "ContractRead<BeatTempoCue> read", "TempoFrom from",
    ];

    [Fact]
    public void TheWaveLinesAreFilledFromNoPayload()
    {
        var code = Code(Read(WaveLines));
        var holes = Interpolated().Matches(code)
            .SelectMany(literal => Hole().Matches(literal.Value).Select(hole => hole.Groups["value"].Value.Trim()))
            .ToList();

        Assert.NotEmpty(holes);
        var other = holes.Where(hole => !WaveHoles.Contains(hole, StringComparer.Ordinal)).Distinct().ToList();
        Assert.True(other.Count == 0, "A Wave log line filled from something other than a path, version, word, count or type name:\n" + string.Join("\n", other));
    }

    [Fact]
    public void TheWaveLinesTakeNoMessage()
    {
        var code = Code(Read(WaveLines));
        var signatures = PublicMethod().Matches(code).ToList();

        Assert.NotEmpty(signatures);
        var parameters = signatures
            .SelectMany(signature => signature.Groups["parameters"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Where(parameter => !WaveParameters.Contains(parameter, StringComparer.Ordinal))
            .Distinct()
            .ToList();

        Assert.True(parameters.Count == 0, "A Wave log line that takes more than a path, a read, a word or a count:\n" + string.Join("\n", parameters));
    }

    [Fact]
    public void ScoresListenerLogsOnlyItsLines()
    {
        var sources = Sources(ScoreListener).ToList();
        Assert.Contains(sources, source => source.Path.EndsWith("WaveListener.cs", StringComparison.Ordinal));

        // The release C fix round (finding 8): the carrier says a line through its one Said, logcat for the wrist's routine talk
        // and HeadLog otherwise; Said's body is those two calls with its own parameter, and each Said is read as a HeadLog line.
        var calls = sources.SelectMany(source => LogCalls(WithoutSaid(Code(source.Text))).Concat(SaidCalls(Code(source.Text))).Select(call => (source.Path, Call: call))).ToList();
        Assert.NotEmpty(calls);
        var other = calls.Where(entry => !IsScoreLine(entry.Call)).Select(entry => $"{entry.Path}: {entry.Call}").ToList();

        Assert.True(other.Count == 0,
            "Score's listener logs a KeyLogLines or WaveLogLines line or a plain literal through HeadLog, and an exception only by its shape:\n"
            + string.Join("\n", other));
    }

    [Fact]
    public void ScoresSaidWritesOnlyItsLine()
    {
        var carrier = Code(Read(ScoreListener + "/WaveCarrier.cs"));
        var said = SaidBody().Match(carrier);

        Assert.True(said.Success);
        Assert.Equal(
            ["Log.Debug(Tag, line)", "HeadLog.Info(Tag, line)"],
            LogCalls(said.Value).Select(call => Regex.Replace(call, @"\s+", " ")).ToList());
        Assert.NotEmpty(SaidCalls(carrier));
    }

    [Theory]
    [InlineData("Said(routine, $\"Sent {raw}\")")]
    [InlineData("Said(routine, source.File)")]
    public void TheScoreRuleSeesAPayloadThroughSaid(string call)
    {
        Assert.All(SaidCalls(call), line => Assert.False(IsScoreLine(line)));
    }

    // The carrier's code with Said's own body taken out.
    private static string WithoutSaid(string code) => SaidBody().Replace(code, string.Empty);

    // Each Said(routine, line) call, read as the HeadLog line it writes when it isn't routine.
    private static IEnumerable<string> SaidCalls(string code) =>
        CallsOf(WithoutSaid(code), SaidCall()).Select(call =>
        {
            var arguments = Arguments(call[(call.IndexOf('(') + 1)..^1]);
            return arguments.Count == 2 ? $"HeadLog.Info(Tag, {arguments[1]})" : call;
        });

    [GeneratedRegex(@"private static void Said\(bool routine, string line\)\s*\{.*?\n    \}", RegexOptions.Singleline)]
    private static partial Regex SaidBody();

    [GeneratedRegex(@"\bSaid\s*\(")]
    private static partial Regex SaidCall();

    [Fact]
    public void ScoresWaveCarrierIsHeldToTheRule()
    {
        // P14 C2: everything Score does with a Wave message (the carrier, the player's seam, the reads, the art, the one
        // send) sits in Score.Android/Wave, so the rule above reads all of it; the library, a source and a picture are
        // never in a line.
        var sources = Sources(ScoreListener).ToList();

        foreach (var file in new[] { "WaveCarrier.cs", "ScorePlayers.cs", "WaveReads.cs", "WaveArtwork.cs", "WristSend.cs" })
        {
            Assert.Contains(sources, source => source.Path.EndsWith(file, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheWavePlayerIsHeldToTheRule()
    {
        // P14 C3: Now playing, the player, its one HTTP seam, the link to Score and the session's holds (C5: the tile, Match your
        // steps and the relay too) all sit in Wave.Wear,
        // so the wrist rule below reads every line they log; a title, a source and a token are never among them.
        var sources = Sources(WaveWrist).ToList();

        foreach (var file in new[] { "NowPlayingActivity.cs", "WavePlayerService.cs", "WaveResolver.cs", "ScoreLink.cs", "WaveSession.cs", "BrowseActivity.cs", "UpNextActivity.cs", "WaveQueueSend.cs", "NowPlayingTileService.cs", "TempoActivity.cs", "WaveLogRelay.cs", "BeatTempoReceiver.cs" })
        {
            Assert.Contains(sources, source => source.Path.EndsWith(file, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void TheWaveWristLogsOnlyItsLines()
    {
        var sources = Sources(WaveWrist).ToList();
        Assert.Contains(sources, source => source.Path == WaveWristLog);

        var other = sources.Where(source => source.Path != WaveWristLog)
            // Media3's one setting that turns its own trace-writing off (P14 C4) is configuration, not a line: let be.
            .SelectMany(source => LogCall().Matches(Code(source.Text).Replace("AndroidX.Media3.Common.Util.Log.SetLogStackTraces(false)", string.Empty, StringComparison.Ordinal))
                .Select(match => $"{source.Path}: {match.Value}"))
            .ToList();
        Assert.True(other.Count == 0, "Wave on the wrist logs through WaveLog only:\n" + string.Join("\n", other));

        var calls = sources.SelectMany(source => CallsOf(Code(source.Text), WaveWristCall()).Select(call => (source.Path, Call: call))).ToList();
        Assert.NotEmpty(calls);
        var payload = calls.Where(entry => !IsWaveWristLine(entry.Call)).Select(entry => $"{entry.Path}: {entry.Call}").ToList();
        Assert.True(payload.Count == 0, "A Wave wrist log line that could carry a payload:\n" + string.Join("\n", payload));
    }

    [Fact]
    public void TheWaveWristsLogWritesTheLineAndTheShapeOnly()
    {
        var code = Code(Read(WaveWristLog));
        var calls = LogCalls(code).ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.Matches(@"^Log\.(?:Info|Warn)\(Tag, (?:line|Shape\(line, failure\))\)$", Regex.Replace(call, @"\s+", " ")));
        // The release C fix round (finding 1): a line's second argument says only whether the ring keeps it, a bool.
        Assert.Contains("public static void Info(string line, bool held)", code, StringComparison.Ordinal);
        Assert.Contains("public static void Warn(string line, bool held)", code, StringComparison.Ordinal);
        // P14 C4: the shape is WaveFailure's, types and frame lines only. A Java exception's own stack trace carries its
        // causes' messages, which can hold a stream's address, so the raw trace is never written.
        Assert.Contains("WaveFailure.Shape(failure)", code, StringComparison.Ordinal);
        Assert.DoesNotContain(".StackTrace", code, StringComparison.Ordinal);
        Assert.DoesNotContain(".Message", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWaveWristWritesNoAddress()
    {
        // P14 C4: a stream's address (a Drive file id, an episode's address) or a token never reaches a log or a screen. No
        // failure's message or trace is read on the wrist, and Media3's own log, which writes a playback error whole, is off.
        var sources = Sources(WaveWrist).ToList();
        Assert.Contains(sources, source => source.Path.EndsWith("WavePlayerService.cs", StringComparison.Ordinal));

        var leaks = sources.Where(source => !IsAddressFree(Code(source.Text))).Select(source => source.Path).ToList();
        Assert.True(leaks.Count == 0, "A Wave wrist file reads a failure's words, which can carry an address:\n" + string.Join("\n", leaks));

        var player = Code(Read("Watch/Wave.Wear/WavePlayerService.cs"));
        Assert.Contains("Log.LogLevel = AndroidX.Media3.Common.Util.Log.LogLevelOff", player, StringComparison.Ordinal);
        Assert.Contains("SetLogStackTraces(false)", player, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("WaveSession.Said = error.Message;")]
    [InlineData("var words = failure.LocalizedMessage;")]
    [InlineData("var place = refused.DataSpec.Uri;")]
    [InlineData("var trace = failure.StackTrace;")]
    [InlineData("var trace = Android.Util.Log.GetStackTraceString(error);")]
    [InlineData("error.PrintStackTrace();")]
    [InlineData("var trace = failure.JavaStackTrace;")]
    public void TheAddressRuleSeesALeak(string code)
    {
        Assert.False(IsAddressFree(code));
    }

    [Theory]
    [InlineData("WaveLog.Warn(\"WAVE the player stopped on an error\");")]
    [InlineData("WaveSession.Said = WaveWords.CantPlay;")]
    [InlineData("var shape = WaveFailure.Shape(failure);")]
    [InlineData("if (read.Message is not { } message)")]
    public void TheAddressRuleLeavesPlainLinesAlone(string code)
    {
        Assert.True(IsAddressFree(code));
    }

    // No failure's words: its message, its trace, a Java trace, or a fetch's DataSpec (which holds the address). A contract
    // read's message (read.Message, source.Message) is not a failure's, and the sign-in check's one classification of
    // Google's refusal into a fixed word (GoogleRefusals.Of) is never written, so those two are let be.
    private static bool IsAddressFree(string code) =>
        !Regex.IsMatch(
            Regex.Replace(code, @"\b(?:read|source)\.Message\b|GoogleRefusals\.Of\(failure\.Message\)", string.Empty),
            @"\.(?:Message|LocalizedMessage|StackTrace|JavaStackTrace|DataSpec)\b|GetStackTraceString|PrintStackTrace");

    [Theory]
    [InlineData("HeadLog.Info(Tag, $\"Handed {raw}\")")]
    [InlineData("HeadLog.Info(Tag, raw)")]
    [InlineData("HeadLog.Warn(Tag, KeyLogLines.Sent(path), e)")]
    [InlineData("HeadLog.Quiet(Tag, $\"Stopped on {token}\", e)")]
    [InlineData("HeadLog.Info(Tag, \"Handed \" + raw)")]
    [InlineData("Android.Util.Log.Warn(Tag, \"A token stopped\")")]
    [InlineData("HeadLog.Info(Tag, source.File)")]
    [InlineData("HeadLog.Warn(Tag, \"No art for \" + picture)")]
    [InlineData("HeadLog.Info(Tag, $\"Started {plan.MediaIds.Count} at {mediaId}\")")]
    public void TheScoreRuleSeesAPayload(string call)
    {
        Assert.False(IsScoreLine(call));
    }

    [Theory]
    [InlineData("HeadLog.Info(Tag, KeyLogLines.Receipt(path, read, KeyEnd.Phone))")]
    [InlineData("HeadLog.Warn(Tag, WaveLogLines.Outcome(path, WaveOutcome.Unreached, missed))")]
    [InlineData("HeadLog.Quiet(Tag, \"KEYS a token for the wrist wouldn’t fetch\", e)")]
    public void TheScoreRuleLeavesItsLinesAlone(string call)
    {
        Assert.True(IsScoreLine(call));
    }

    [Theory]
    [InlineData("WaveLog.Info($\"Issued {raw}\")")]
    [InlineData("WaveLog.Info(account.Name)")]
    [InlineData("WaveLog.Quiet(KeyLogLines.ProbeFailed(step, e), e)")]
    [InlineData("WaveLog.Write(\"A check stopped\")")]
    public void TheWaveWristRuleSeesAPayload(string call)
    {
        Assert.False(IsWaveWristLine(call));
    }

    [Theory]
    [InlineData("WaveLog.Info(WaveLogLines.Sent(path), \"held\")")]
    [InlineData("WaveLog.Info(WaveLogLines.Sent(path), raw.Length > 0)")]
    public void TheWaveWristRuleSeesAPayloadBesideTheFlag(string call)
    {
        Assert.False(IsWaveWristLine(call));
    }

    [Theory]
    [InlineData("WaveLog.Info(WaveLogLines.Sent(path), held && !routine)")]
    [InlineData("WaveLog.Info(WaveLogLines.Receipt(path, read, WaveEnd.Wave), !WavePoll.Answers(message))")]
    [InlineData("WaveLog.Info(KeyLogLines.Probe(ProbeStep.Accounts, ProbeOutcome.Found, count))")]
    [InlineData("WaveLog.Warn(KeyLogLines.ProbeRefused(step, GoogleRefusals.Of(text)))")]
    [InlineData("WaveLog.Quiet(\"KEYS probe a step stopped\", failure)")]
    public void TheWaveWristRuleLeavesItsLinesAlone(string call)
    {
        Assert.True(IsWaveWristLine(call));
    }

    [Fact]
    public void TheWristsLinesArriveCheckedAgain()
    {
        // P14 C4, the owner's request: Score writes the wrist's relayed lines into its own log, under the source "Wave", only
        // through the intake, which refuses a newer or malformed batch and drops any line shaped like an address, a Drive id
        // or a token before it is written.
        var score = string.Join("\n", Sources(ScoreListener).Select(source => Code(source.Text)));
        var intake = Code(Read("FocusPhone/Codex.Infrastructure/Wave/WristLogIntake.cs"));

        Assert.Contains("WristLogIntake.Take(", score, StringComparison.Ordinal);
        Assert.Contains("LogSources.Wave", score, StringComparison.Ordinal);
        Assert.Contains("WatchIdentity.WaveLogPath", score, StringComparison.Ordinal);
        Assert.Contains("CarriesPayload(", intake, StringComparison.Ordinal);
        Assert.Contains("WristLogCodec.Decode(", intake, StringComparison.Ordinal);
        Assert.Contains("public const string Wave = \"Wave\";", Read("Storyworthtelling.Diagnostics/LogSources.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HeadLog.Info(LogSources.Wave, WristLogIntake.Line(line))")]
    [InlineData("HeadLog.Warn(LogSources.Wave, WristLogIntake.Lost(taken.DroppedOnWrist, taken.Refused))")]
    public void TheScoreRuleTakesTheIntakesLines(string call)
    {
        Assert.True(IsScoreLine(call));
    }

    // A Score line: HeadLog.Info or Warn with a KeyLogLines or WaveLogLines line or a plain literal, or HeadLog.Quiet with a
    // plain literal and the exception.
    private static bool IsScoreLine(string call)
    {
        var open = call.IndexOf('(');
        var name = Regex.Replace(call[..open], @"\s", string.Empty);
        var arguments = Arguments(call[(open + 1)..^1]);
        if (call.Contains("$\"", StringComparison.Ordinal) || arguments.Count < 2)
        {
            return false;
        }

        var message = arguments[1];
        // P14 C4: a line the wrist relayed is written through the intake, which refused anything shaped like a payload first.
        var line = message.StartsWith("KeyLogLines.", StringComparison.Ordinal) || message.StartsWith("WaveLogLines.", StringComparison.Ordinal)
            || message.StartsWith("WristLogIntake.", StringComparison.Ordinal) || PlainLiteral().IsMatch(message);
        return name switch
        {
            "HeadLog.Info" or "HeadLog.Warn" => arguments.Count == 2 && line,
            "HeadLog.Quiet" => arguments.Count == 3 && PlainLiteral().IsMatch(message),
            _ => false,
        };
    }

    // A wrist line: WaveLog.Info or Warn with a KeyLogLines or WaveLogLines line or a plain literal, or WaveLog.Quiet with a
    // plain literal and the exception.
    private static bool IsWaveWristLine(string call)
    {
        var open = call.IndexOf('(');
        var name = Regex.Replace(call[..open], @"\s", string.Empty);
        var arguments = Arguments(call[(open + 1)..^1]);
        if (call.Contains("$\"", StringComparison.Ordinal) || arguments.Count == 0)
        {
            return false;
        }

        var message = arguments[0];
        var line = message.StartsWith("KeyLogLines.", StringComparison.Ordinal) || message.StartsWith("WaveLogLines.", StringComparison.Ordinal)
            || PlainLiteral().IsMatch(message);
        // The release C fix round (finding 1): Info and Warn may say whether the ring keeps the line, a bool (WaveLog's own
        // signature, held above): words, negation and conjunction, no literal and no string.
        var flag = arguments.Count == 1 || (arguments.Count == 2 && HeldFlag().IsMatch(arguments[1]));
        return name switch
        {
            "WaveLog.Info" or "WaveLog.Warn" => flag && line,
            "WaveLog.Quiet" => arguments.Count == 2 && PlainLiteral().IsMatch(message),
            _ => false,
        };
    }

    // Whether the ring keeps a line: names, member reads and one call's parenthesised name, joined by !, && and ||.
    [GeneratedRegex(@"^!?[A-Za-z][\w.]*(?:\(\w+\))?(?:\s*(?:&&|\|\|)\s*!?[A-Za-z][\w.]*(?:\(\w+\))?)*$")]
    private static partial Regex HeldFlag();

    // A call to the Wave wrist's one log.
    [GeneratedRegex(@"\bWaveLog\s*\.\s*\w+\s*\(")]
    private static partial Regex WaveWristCall();
}
