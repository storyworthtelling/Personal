using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Google now asks a Messages-for-Web sign-in to pass a security check (a BotGuard token)
/// before it will pair; without one, pairing is refused with 403 "The caller does not have
/// permission". libgm's own script makes the token on messages.google.com, inside Post's
/// sign-in page. Starting that script and reading its answer back are decided here.
/// </summary>
public class BotGuardMintTests
{
    private const string Script = "(async () => {\n  return { botguard_token: \"x\" }\n})()\n";

    [Fact]
    public void TheScriptRunsOnceAndLeavesItsAnswerWhereItCanBeRead()
    {
        var js = BotGuardMint.Start(Script);

        Assert.Contains("(async () => {", js);
        Assert.Contains(BotGuardMint.Slot, js);
        Assert.Contains("botguard_token", js);
        // A script handed over with its own trailing semicolon still reads as one expression.
        Assert.DoesNotContain(";)", BotGuardMint.Start(Script.TrimEnd() + ";\n"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("undefined")]
    [InlineData("\"\"")]
    public void NothingYetIsPending(string? evaluated)
    {
        Assert.Equal(BotGuardOutcome.Pending, BotGuardMint.Read(evaluated).Outcome);
    }

    // evaluateJavascript hands back a JSON value: here a string holding the token's JSON.
    [Fact]
    public void ATokenIsHandedOnAsTheJsonTheBridgeReads()
    {
        var read = BotGuardMint.Read("\"{\\\"token\\\":\\\"t\\\",\\\"salt\\\":\\\"s\\\",\\\"user_agent\\\":\\\"ua\\\"}\"");

        Assert.Equal(BotGuardOutcome.Made, read.Outcome);
        Assert.Equal("{\"token\":\"t\",\"salt\":\"s\",\"user_agent\":\"ua\"}", read.TokenJson);
    }

    // The script's own failures are sorted into a few words for the log; the script's text
    // never reaches it.
    [Theory]
    [InlineData("missing email or request key in config", BotGuardOutcome.NoConfig)]
    [InlineData("unexpected Waa/Create response (status 403)", BotGuardOutcome.ChallengeRefused)]
    [InlineData("failed to load BotGuard interpreter", BotGuardOutcome.InterpreterBlocked)]
    [InlineData("TypeError: Failed to fetch", BotGuardOutcome.ScriptFailed)]
    public void AFailureIsSortedButItsWordsStayBehind(string error, BotGuardOutcome expected)
    {
        var inner = System.Text.Json.JsonSerializer.Serialize(new { error });
        var read = BotGuardMint.Read(System.Text.Json.JsonSerializer.Serialize(inner));

        Assert.Equal(expected, read.Outcome);
        Assert.Equal(string.Empty, read.TokenJson);
    }

    [Theory]
    [InlineData("\"{\\\"token\\\":\\\"\\\",\\\"salt\\\":\\\"s\\\"}\"")]
    [InlineData("\"not json\"")]
    [InlineData("42")]
    public void AnAnswerWithNoTokenIsAFailedScript(string evaluated)
    {
        Assert.Equal(BotGuardOutcome.ScriptFailed, BotGuardMint.Read(evaluated).Outcome);
    }

    [Fact]
    public void TheMakingIsGivenTimeButNotForever()
    {
        Assert.InRange(BotGuardMint.Patience, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60));
        Assert.True(BotGuardMint.PollEvery < BotGuardMint.Patience);
    }

    [Theory]
    [InlineData(BotGuardOutcome.Made, "BOTGUARD made")]
    [InlineData(BotGuardOutcome.TimedOut, "BOTGUARD timed out")]
    [InlineData(BotGuardOutcome.NoConfig, "BOTGUARD failed: no config")]
    public void EachOutcomeIsOneLogLine(BotGuardOutcome outcome, string line)
    {
        Assert.Equal(line, BotGuardMint.Line(outcome));
    }
}
