using Watch.Domain.Keys;
using static Watch.Tests.Keys.KeyFixtures;

namespace Watch.Tests.Keys;

/// <summary>
/// The sign-in observed in use, with no adb (P14 C4, the owner's request): every time Wave's token source is asked, which
/// route answered (the watch's own account or the phone's handover), whether a consent screen stood in the way, whether
/// neither answered and why, and each token Drive refused and the source let go. Each outcome is said the first time, then at
/// 10, 100, 1000 … so the log isn't flooded; never a token or an account.
/// </summary>
public class TokenRoutesTests
{
    private sealed class Heard
    {
        public List<TokenRouteSeen> Routes { get; } = [];

        public List<TokenLetGo> LetGo { get; } = [];

        public TokenRoutes Routing() => new(Routes.Add, LetGo.Add);
    }

    [Fact]
    public void TheFirstOfEachRouteIsSaid()
    {
        var heard = new Heard();
        var routes = heard.Routing();

        routes.Answered(new WatchTokenAnswer(Token, TokenFrom.Watch, TokenTrouble.None));
        routes.Answered(new WatchTokenAnswer(Token, TokenFrom.Phone, TokenTrouble.ConsentOnWatch));
        routes.Answered(new WatchTokenAnswer(null, TokenFrom.None, TokenTrouble.NoPhone));

        Assert.Equal(
            [
                new TokenRouteSeen(TokenFrom.Watch, TokenTrouble.None, 1),
                new TokenRouteSeen(TokenFrom.Phone, TokenTrouble.ConsentOnWatch, 1),
                new TokenRouteSeen(TokenFrom.None, TokenTrouble.NoPhone, 1),
            ],
            heard.Routes);
    }

    [Fact]
    public void ARepeatIsCountedNotSaid()
    {
        var heard = new Heard();
        var routes = heard.Routing();

        for (var ask = 0; ask < 100; ask++)
        {
            routes.Answered(new WatchTokenAnswer(Token, TokenFrom.Watch, TokenTrouble.None));
        }

        Assert.Equal([1, 10, 100], heard.Routes.Select(seen => seen.Count));
    }

    [Fact]
    public void ALetGoIsSaidByWhereItWasHeld()
    {
        var heard = new Heard();
        var routes = heard.Routing();

        routes.Refused(TokenFrom.Watch);
        routes.Refused(TokenFrom.Watch);
        routes.Refused(TokenFrom.Phone);

        Assert.Equal([new TokenLetGo(TokenFrom.Watch, 1), new TokenLetGo(TokenFrom.Phone, 1)], heard.LetGo);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(10, true)]
    [InlineData(99, false)]
    [InlineData(1000, true)]
    public void ItSpeaksAtPowersOfTen(int count, bool said)
    {
        Assert.Equal(said, TokenRoutes.Worth(count));
    }

    [Fact]
    public void TheSourceTellsTheRoutesEachAsk()
    {
        var heard = new Heard();
        var source = new WatchTokenSource(new OneAccount(), new NoPhone(), () => T0, heard.Routing());

        source.TokenAsync(CancellationToken.None).Wait();
        source.TokenAsync(CancellationToken.None).Wait();

        Assert.Equal([new TokenRouteSeen(TokenFrom.Watch, TokenTrouble.None, 1)], heard.Routes);
    }

    [Fact]
    public void TheSourceTellsTheRoutesOfALetGo()
    {
        var heard = new Heard();
        var source = new WatchTokenSource(new OneAccount(), new NoPhone(), () => T0, heard.Routing());
        var token = source.TokenAsync(CancellationToken.None).Result.Token!;

        source.Refused(token);
        source.Refused(OtherToken);

        Assert.Equal([new TokenLetGo(TokenFrom.Watch, 1)], heard.LetGo);
    }

    [Fact]
    public void TheLinesNameTheRouteAndNothingElse()
    {
        var route = KeyLogLines.Route(new TokenRouteSeen(TokenFrom.Phone, TokenTrouble.ConsentOnWatch, 10));
        var letGo = KeyLogLines.LetGo(new TokenLetGo(TokenFrom.Watch, 1));

        Assert.Equal("KEYS route Phone: ConsentOnWatch (seen 10)", route);
        Assert.Equal("KEYS route Watch: a token Drive refused was let go (seen 1)", letGo);
        Assert.All(new[] { route, letGo }, line => Assert.DoesNotContain(Sentinel, line, StringComparison.Ordinal));
    }

    private sealed class OneAccount : IWatchAccount
    {
        public Task<WatchAccountAnswer> TokenAsync(CancellationToken cancel) => Task.FromResult<WatchAccountAnswer>(new AccountToken(Token));

        public void Invalidate(AccessToken refused)
        {
            // Nothing held to forget in the test's account.
        }
    }

    private sealed class NoPhone : IPhoneKeys
    {
        public Task<KeyMessage?> AskAsync(TokenAsk ask, CancellationToken cancel) => Task.FromResult<KeyMessage?>(null);
    }
}
