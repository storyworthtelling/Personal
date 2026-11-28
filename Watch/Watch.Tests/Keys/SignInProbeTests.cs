using System.Text.RegularExpressions;
using Watch.Domain.Keys;
using static Watch.Tests.Keys.KeyFixtures;

namespace Watch.Tests.Keys;

/// <summary>
/// The sign-in check's pure half (A83, P14 C1): which of a few fixed refusals an auth error's text names, and log lines
/// that say the step and what it found, by fixed words and a count, never a token, an account or the error's own text.
/// </summary>
public class SignInProbeTests
{
    private static readonly Regex Shape = new(@"^KEYS probe [A-Za-z]+: [A-Za-z]+( \d+| [A-Za-z][A-Za-z0-9]*)?$");

    [Theory]
    [InlineData("UNREGISTERED_ON_API_CONSOLE", GoogleRefusal.Unregistered)]
    [InlineData("com.google.android.gms.auth.GoogleAuthException: UNREGISTERED_ON_API_CONSOLE", GoogleRefusal.Unregistered)]
    [InlineData("NeedPermission", GoogleRefusal.NeedsPermission)]
    [InlineData("BadAuthentication", GoogleRefusal.BadAuthentication)]
    [InlineData("ServiceDisabled", GoogleRefusal.ServiceDisabled)]
    [InlineData("INVALID_SCOPE", GoogleRefusal.InvalidScope)]
    [InlineData("invalid_scope", GoogleRefusal.InvalidScope)]
    [InlineData("NetworkError", GoogleRefusal.Network)]
    [InlineData("Unknown", GoogleRefusal.Other)]
    [InlineData("", GoogleRefusal.Other)]
    [InlineData(null, GoogleRefusal.Other)]
    [InlineData("a token " + Sentinel + " came back", GoogleRefusal.Other)]
    public void ARefusalIsNamedByItsWord(string? text, GoogleRefusal refusal)
    {
        Assert.Equal(refusal, GoogleRefusals.Of(text));
    }

    [Fact]
    public void TheProbeLinesSayTheStepAndWhatItFound()
    {
        Assert.Equal("KEYS probe Accounts: Found 2", KeyLogLines.Probe(ProbeStep.Accounts, ProbeOutcome.Found, 2));
        Assert.Equal("KEYS probe AccountManager: Issued", KeyLogLines.Probe(ProbeStep.AccountManager, ProbeOutcome.Issued));
        Assert.Equal("KEYS probe GoogleAuth: Refused Unregistered", KeyLogLines.ProbeRefused(ProbeStep.GoogleAuth, GoogleRefusal.Unregistered));
        Assert.Equal("KEYS probe Consent: Failed IOException", KeyLogLines.ProbeFailed(ProbeStep.Consent, new IOException("an " + Sentinel)));
    }

    [Fact]
    public void NoProbeLineCarriesAToken()
    {
        var lines = Enum.GetValues<ProbeStep>().SelectMany(step =>
            Enum.GetValues<ProbeOutcome>().Select(outcome => KeyLogLines.Probe(step, outcome, 3))
                .Concat(Enum.GetValues<GoogleRefusal>().Select(refusal => KeyLogLines.ProbeRefused(step, refusal)))
                .Append(KeyLogLines.ProbeFailed(step, new InvalidOperationException(Token.BearerHeader()))))
            .ToList();

        Assert.All(lines, line =>
        {
            Assert.DoesNotContain(Sentinel, line, StringComparison.Ordinal);
            Assert.DoesNotContain("Bearer", line, StringComparison.Ordinal);
            Assert.Matches(Shape, line);
        });
    }
}
