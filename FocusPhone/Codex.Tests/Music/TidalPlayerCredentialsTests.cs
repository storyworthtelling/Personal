using System.Text;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

// TIDAL's player plays a whole track only for credentials at the user's level, which it judges by the user id they
// carry. Score handed it a blank client id, no scopes, and a user id only when the refresh reply happened to carry
// a "user" object, so a refresh without one made Score a guest app that streams nothing whole.
public class TidalPlayerCredentialsTests
{
    private static string Jwt(string payloadJson)
    {
        static string Part(string json) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{Part("""{"alg":"none"}""")}.{Part(payloadJson)}.sig";
    }

    private static TidalTokenPollResult Poll(string? userId = null, string? access = "invented-access") =>
        new(TidalTokenPollStatus.Success, access, "invented-refresh", 3600, userId);

    [Fact]
    public void TheReplysOwnUserIdWins()
    {
        Assert.Equal("111", TidalPlayerCredentials.UserId(Poll("111"), storedUserId: "222"));
    }

    [Fact]
    public void WithNoneInTheReplyTheOneKeptAtSignInIsUsed()
    {
        Assert.Equal("222", TidalPlayerCredentials.UserId(Poll(), storedUserId: "222"));
    }

    [Fact]
    public void WithNeitherTheTokensOwnUidClaimIsRead()
    {
        var poll = Poll(access: Jwt("""{"uid":333,"scope":"playback"}"""));

        Assert.Equal("333", TidalPlayerCredentials.UserId(poll, storedUserId: null));
    }

    [Theory]
    [InlineData("opaque-token")]
    [InlineData("a.not-base64!.c")]
    [InlineData("")]
    public void ATokenThatIsNotAReadableJwtGivesNoUser(string access)
    {
        Assert.Null(TidalPlayerCredentials.UserId(Poll(access: access), storedUserId: " "));
    }

    [Fact]
    public void TheScopesAreTheOnesSignInAskedFor()
    {
        Assert.Equal(["user.read", "search.read", "playback"], TidalPlayerCredentials.Scopes);
    }

    // The player asks for credentials before every track; forcing a refresh each time opened the vault on Drive
    // and asked TIDAL again on every start. Only TIDAL saying the token was refused asks for a fresh one.
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("11003", true)]
    public void AFreshTokenIsAskedForOnlyAfterTidalRefusedOne(string? apiErrorSubStatus, bool fresh)
    {
        Assert.Equal(fresh, TidalPlayerCredentials.Fresh(apiErrorSubStatus));
    }

    [Fact]
    public void TheLogLineSaysTheLevelAndNothingElse()
    {
        Assert.Equal("TIDAL CREDENTIALS user level", TidalPlayerCredentials.Line("123456"));
        Assert.Equal("TIDAL CREDENTIALS client level: no user id", TidalPlayerCredentials.Line(null));
    }
}
