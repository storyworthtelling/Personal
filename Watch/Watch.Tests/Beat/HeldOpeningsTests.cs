using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// Release D fix round: a held session is the only copy until Constitution says kept (A29), so it is let go only when it can
/// never open: the seal's tag doesn't match (the file damaged, or sealed under a key the keystore no longer has), the key was
/// permanently invalidated, or it opens and isn't a session. Any other failure (a keystore busy or not yet unlocked, a provider
/// that stumbled) keeps it for the next try.
/// </summary>
public class HeldOpeningsTests
{
    [Theory]
    [InlineData("AEADBadTagException")]
    [InlineData("KeyPermanentlyInvalidatedException")]
    public void ASealThatCanNeverOpenIsUnopenable(string failure)
    {
        Assert.Equal(HeldOpening.Unopenable, HeldOpenings.Failed(failure));
        Assert.True(HeldOpenings.LetGo(HeldOpenings.Failed(failure)));
    }

    [Theory]
    [InlineData("KeyStoreException")]
    [InlineData("ProviderException")]
    [InlineData("UserNotAuthenticatedException")]
    [InlineData("InvalidKeyException")]
    [InlineData("IllegalBlockSizeException")]
    [InlineData("")]
    public void AnythingElseIsTriedAgainLater(string failure)
    {
        Assert.Equal(HeldOpening.NotNow, HeldOpenings.Failed(failure));
        Assert.False(HeldOpenings.LetGo(HeldOpening.NotNow));
    }

    [Fact]
    public void OpenedButNotASessionIsUnopenable()
    {
        Assert.Equal(HeldOpening.Unopenable, HeldOpenings.Decoded(false));
        Assert.Equal(HeldOpening.Opened, HeldOpenings.Decoded(true));
        Assert.False(HeldOpenings.LetGo(HeldOpening.Opened));
    }

    [Fact]
    public void ATransientFailureIsSaidByItsOwnWord()
    {
        Assert.Equal("BEAT wrist: NotOpenedYet", BeatLogLines.Wrist(BeatWristEvent.NotOpenedYet));
    }
}
