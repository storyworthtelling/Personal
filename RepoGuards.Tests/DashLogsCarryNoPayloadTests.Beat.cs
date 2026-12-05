namespace RepoGuards.Tests;

/// <summary>
/// Beat (P14 D1) is held to Dash's rule, and more is at stake: <c>beat/session</c> carries Body values (heart rates, cadence,
/// distance) by design, and the log never does (plan §2.5, §5; the suite's Body rule). <c>BeatLogLines</c> takes no message
/// and fills its lines from a path, a version, a word, a count and an exception's type name; the codec and the rules in
/// <c>Watch.Domain/Beat</c> log nothing at all (<see cref="TheCodecAndTheRelayNeverLog"/>).
/// </summary>
public partial class DashLogsCarryNoPayloadTests
{
    private const string BeatLines = "Watch/Watch.Domain/Beat/BeatLogLines.cs";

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
}
