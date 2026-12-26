using System.Text.Json;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>What Score and its Apple Music page say to each other.</summary>
public class AppleMusicWireTests
{
    [Fact]
    public void WordOfASongCarriesItsLoad()
    {
        Assert.Equal(new AppleMusicEvent.Moved(4, StreamEngineState.Playing, 12.5, 214, "2"),
            AppleMusicWire.Read("""{"say":"moved","load":4,"state":2,"position":12.5,"length":214}"""));
        Assert.Equal(new AppleMusicEvent.Ended(4), AppleMusicWire.Read("""{"say":"ended","load":4}"""));
        Assert.Equal(new AppleMusicEvent.Preview(4), AppleMusicWire.Read("""{"say":"preview","load":4}"""));
        Assert.IsType<AppleMusicEvent.Ready>(AppleMusicWire.Read("""{"say":"ready"}"""));
    }

    [Theory]
    [InlineData(2, StreamEngineState.Playing)]
    [InlineData(3, StreamEngineState.Paused)]
    [InlineData(0, StreamEngineState.Loading)]
    [InlineData(1, StreamEngineState.Loading)]
    [InlineData(8, StreamEngineState.Loading)]
    [InlineData(9, StreamEngineState.Loading)]
    public void OnlyPlayingAndPausedAreNotLoading(int state, StreamEngineState expected) =>
        Assert.Equal(expected, Assert.IsType<AppleMusicEvent.Moved>(
            AppleMusicWire.Read($$"""{"say":"moved","load":1,"state":{{state}}}""")).State);

    [Fact]
    public void ALengthNotYetKnownIsNone() =>
        Assert.Null(Assert.IsType<AppleMusicEvent.Moved>(
            AppleMusicWire.Read("""{"say":"moved","load":1,"state":1,"position":0,"length":0}""")).Length);

    [Theory]
    [InlineData("AUTHORIZATION_ERROR", StreamFailure.NotSignedIn)]
    [InlineData("UNAUTHORIZED_ERROR", StreamFailure.KeyRefused)]
    [InlineData("SUBSCRIPTION_ERROR", StreamFailure.NotInPlan)]
    [InlineData("CONTENT_UNAVAILABLE", StreamFailure.NotInRegion)]
    [InlineData("DEVICE_LIMIT", StreamFailure.AnotherDevice)]
    [InlineData("SCRIPT_UNREACHABLE", StreamFailure.Network)]
    [InlineData("MEDIA_KEY", StreamFailure.NotAllowed)]
    [InlineData("SOMETHING_NEW", StreamFailure.Unexpected)]
    public void EachMusicKitErrorHasItsFailure(string code, StreamFailure failure) =>
        Assert.Equal(new AppleMusicEvent.Failed(2, failure, code),
            AppleMusicWire.Read($$"""{"say":"failed","load":2,"code":"{{code}}"}"""));

    // An error's own words could name a song, and the code goes to the log.
    [Fact]
    public void ACodeThatIsntMusicKitsShapeIsntRepeated() =>
        Assert.Equal("UNNAMED", Assert.IsType<AppleMusicEvent.Failed>(
            AppleMusicWire.Read("""{"say":"failed","load":2,"code":"Harbour Light can’t play"}""")).Code);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("score")]
    [InlineData("[]")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("""{"say":7}""")]
    [InlineData("""{"say":"signed-in"}""")]
    public void AnythingElseIsPassedOver(string? message) => Assert.Null(AppleMusicWire.Read(message));

    [Fact]
    public void APersonsTokenIsReadAndNeverPrinted()
    {
        var signedIn = Assert.IsType<AppleMusicEvent.SignedIn>(AppleMusicWire.Read("""{"say":"signed-in","token":"person"}"""));

        Assert.Equal("person", signedIn.UserToken);
        Assert.DoesNotContain("person", $"{signedIn}");
    }

    [Theory]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"authorize","params":["person","0","cid"]}""", "person")]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"close"}""", null)]
    [InlineData("""{"jsonrpc":"2.0","id":1,"method":"authorize","params":[]}""", null)]
    [InlineData("hello", null)]
    public void ASignInWindowThatLostItsPageStillHandsTheTokenOver(string posted, string? token) =>
        Assert.Equal(token, AppleMusicWire.AuthorizedToken(posted));

    [Fact]
    public void WhatScoreSaysIsJsonThePageCanRead()
    {
        using var load = JsonDocument.Parse(AppleMusicWire.Load(3, "10\"1"));
        Assert.Equal("load", load.RootElement.GetProperty("say").GetString());
        Assert.Equal(3, load.RootElement.GetProperty("load").GetInt32());
        Assert.Equal("10\"1", load.RootElement.GetProperty("song").GetString());
        using var configure = JsonDocument.Parse(AppleMusicWire.Configure("developer", null));
        Assert.Equal(string.Empty, configure.RootElement.GetProperty("userToken").GetString());
    }
}
