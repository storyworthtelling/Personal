using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// What the pairing screen says at each step. The words are fixed here so the screen only
/// draws them, and so a failure always says what to do next.
/// </summary>
public class MessagesPairingTests
{
    [Fact]
    public void EveryFailureSaysWhatHappenedAndWhatToDo()
    {
        foreach (var failure in Enum.GetValues<PairingFailure>())
        {
            var sentence = MessagesPairing.Describe(failure);
            Assert.False(string.IsNullOrWhiteSpace(sentence));
            Assert.EndsWith(".", sentence);
        }
    }

    // A wrong pick and a timeout are worth one more try; the screen offers it.
    [Theory]
    [InlineData(PairingFailure.WrongEmoji, true)]
    [InlineData(PairingFailure.TimedOut, true)]
    [InlineData(PairingFailure.PhoneNotResponding, true)]
    [InlineData(PairingFailure.Cancelled, true)]
    [InlineData(PairingFailure.Other, true)]
    [InlineData(PairingFailure.SignedOut, true)]
    [InlineData(PairingFailure.NoPhone, false)]
    [InlineData(PairingFailure.AttestationRequired, true)]
    [InlineData(PairingFailure.PhoneInactive, true)]
    [InlineData(PairingFailure.NotPermitted, false)]
    public void ARetryIsOfferedWhereItCanHelp(PairingFailure failure, bool retry)
    {
        Assert.Equal(retry, MessagesPairing.WorthRetrying(failure));
    }

    // Google's 403 "The caller does not have permission" used to read as "Other", which told
    // the owner nothing. Each of its two forms now says what to do instead.
    [Fact]
    public void GooglesPermissionRefusalSaysWhatToDo()
    {
        var notPermitted = MessagesPairing.Describe(PairingFailure.NotPermitted);
        Assert.Contains("personal Google account", notPermitted);
        Assert.NotEqual(MessagesPairing.Describe(PairingFailure.Other), notPermitted);

        var check = MessagesPairing.Describe(PairingFailure.AttestationRequired);
        Assert.Contains("security check", check);
        Assert.Contains("Google Messages", check);
    }

    // The bridge prefixes a start failure with its reason code; the screen reads it back.
    [Theory]
    [InlineData("notPermitted: starting Google-account pairing: HTTP 403: 7: The caller does not have permission", PairingFailure.NotPermitted)]
    [InlineData("attestationRequired: starting Google-account pairing: HTTP 403", PairingFailure.AttestationRequired)]
    [InlineData("noDevices: starting Google-account pairing: no devices found", PairingFailure.NoPhone)]
    [InlineData("fetching the Messages config before pairing: offline", PairingFailure.Other)]
    [InlineData(null, PairingFailure.Other)]
    public void AStartFailureIsReadByItsReasonCode(string? message, PairingFailure expected)
    {
        Assert.Equal(expected, MessagesPairing.ReasonOf(message));
    }

    // The emoji is the one thing on the screen that has to match the phone, so it is shown
    // as Messages gave it, with the instruction beside it.
    [Fact]
    public void TheEmojiStepNamesTheEmoji()
    {
        Assert.Contains("🦊", MessagesPairing.PickEmoji("🦊"));
    }

    [Fact]
    public void AnIncompleteSignInNamesWhatIsMissingButNoValue()
    {
        var sentence = MessagesPairing.SignInIncomplete(["OSID", "SAPISID"]);

        Assert.Contains("OSID", sentence);
        Assert.Contains("SAPISID", sentence);
    }

    [Fact]
    public void SettingsSaysWhereTextingStands()
    {
        Assert.Contains("aren’t connected", TextsSetting.Describe(paired: false, connected: false));
        Assert.Contains("RCS", TextsSetting.Describe(paired: true, connected: true));
        Assert.Contains("reconnects", TextsSetting.Describe(paired: true, connected: false));
    }
}
