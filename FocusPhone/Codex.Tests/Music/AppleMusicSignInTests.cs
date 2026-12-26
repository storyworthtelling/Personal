using System.Text.Json;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class AppleMusicSignInTests
{
    [Theory]
    [InlineData("https://authorize.music.apple.com/woa?a=1", true)]
    [InlineData("https://idmsa.apple.com/appleauth/auth/signin", true)]
    [InlineData("http://authorize.music.apple.com/woa", false)]
    [InlineData("https://apple.com.example.com/", false)]
    [InlineData("https://notapple.com/", false)]
    [InlineData("https://apple.com@example.com/", false)]
    [InlineData("https://www.apple.com:8443/", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("about:blank", false)]
    [InlineData(null, false)]
    public void TheWindowGoesToAppleAndNowhereElse(string? address, bool allowed) =>
        Assert.Equal(allowed, AppleMusicSignIn.Allows(address));

    [Fact]
    public void TheTokenIsPickedOutOfWhatAppleSaid()
    {
        var returned = JsonSerializer.Serialize(new[]
        {
            """{"jsonrpc":"2.0","method":"thirdPartyInfo","params":[]}""",
            """{"jsonrpc":"2.0","method":"authorize","params":["person"]}""",
        });

        Assert.Equal("person", AppleMusicSignIn.TokenHeard(returned));
        Assert.Null(AppleMusicSignIn.TokenHeard("[]"));
        Assert.Null(AppleMusicSignIn.TokenHeard("null"));
        Assert.Null(AppleMusicSignIn.TokenHeard("{"));
    }
}
