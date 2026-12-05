using System.Reflection;
using Watch.Domain.Keys;
using static Watch.Tests.Keys.KeyFixtures;

namespace Watch.Tests.Keys;

/// <summary>
/// Wave's read-only Drive token (A83, P14 C1): the watch's own Google account first, so Drive music plays with the phone
/// off, and the phone's handover (B3) second. Tokens are held in memory only, a refused one is let go wherever it is held,
/// and when neither can answer the source says why.
/// </summary>
public class WatchTokenSourceTests
{
    private const string WatchSentinel = "invented.watch-account-token_for-the-tests";

    private static AccessToken WatchToken => AccessToken.From(WatchSentinel)!;

    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; } = T0;
    }

    private sealed class FakeAccount : IWatchAccount
    {
        private readonly Queue<WatchAccountAnswer> answers = new();

        public int Asks { get; private set; }

        public List<AccessToken> Invalidated { get; } = [];

        public TaskCompletionSource? Hold { get; set; }

        public FakeAccount Answers(params WatchAccountAnswer[] said)
        {
            foreach (var answer in said)
            {
                answers.Enqueue(answer);
            }
            return this;
        }

        public async Task<WatchAccountAnswer> TokenAsync(CancellationToken cancel)
        {
            Asks++;
            if (Hold is { } hold)
            {
                await hold.Task;
            }
            return answers.Count > 0 ? answers.Dequeue() : new AccountMissing(AccountTrouble.Failed);
        }

        public void Invalidate(AccessToken refused) => Invalidated.Add(refused);
    }

    private sealed class FakePhone : IPhoneKeys
    {
        private readonly Queue<KeyMessage?> answers = new();

        public int Asks { get; private set; }

        public FakePhone Answers(params KeyMessage?[] said)
        {
            foreach (var answer in said)
            {
                answers.Enqueue(answer);
            }
            return this;
        }

        public Task<KeyMessage?> AskAsync(TokenAsk ask, CancellationToken cancel)
        {
            Asks++;
            Assert.Equal(TokenScope.DriveReadOnly, ask.Scope);
            return Task.FromResult(answers.Count > 0 ? answers.Dequeue() : null);
        }
    }

    private static (WatchTokenSource Source, FakeAccount Account, FakePhone Phone, Clock Clock) Make(FakeAccount? account = null, FakePhone? phone = null)
    {
        var clock = new Clock();
        account ??= new FakeAccount();
        phone ??= new FakePhone();
        return (new WatchTokenSource(account, phone, () => clock.Now), account, phone, clock);
    }

    private static TokenHandoff Handed(TimeSpan? life = null) => new(TokenScope.DriveReadOnly, Token, life ?? TimeSpan.FromMinutes(40));

    [Fact]
    public void TheWatchsOwnAccountComesFirst()
    {
        var (source, account, phone, _) = Make(new FakeAccount().Answers(new AccountToken(WatchToken)));

        var answer = source.TokenAsync(CancellationToken.None).Result;

        Assert.Equal(new WatchTokenAnswer(WatchToken, TokenFrom.Watch, TokenTrouble.None), answer);
        Assert.Equal(1, account.Asks);
        Assert.Equal(0, phone.Asks);
    }

    [Fact]
    public void TheWatchsTokenIsHeldForTheLongestHold()
    {
        var (source, account, _, clock) = Make(new FakeAccount().Answers(new AccountToken(WatchToken), new AccountToken(OtherToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0 + KeyLimits.LongestHold - TimeSpan.FromSeconds(1);
        Assert.Equal(WatchToken, source.TokenAsync(CancellationToken.None).Result.Token);
        clock.Now = T0 + KeyLimits.LongestHold;
        Assert.Equal(OtherToken, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Equal(2, account.Asks);
    }

    [Fact]
    public void WithNoAccountThePhoneHandsOneOver()
    {
        var (source, _, phone, _) = Make(new FakeAccount().Answers(new AccountMissing(AccountTrouble.NoAccount)), new FakePhone().Answers(Handed()));

        var answer = source.TokenAsync(CancellationToken.None).Result;

        Assert.Equal(new WatchTokenAnswer(Token, TokenFrom.Phone, TokenTrouble.NoAccountOnWatch), answer);
        Assert.Equal(1, phone.Asks);
    }

    [Fact]
    public void AHandedTokenIsHeldForItsLife()
    {
        var (source, _, phone, clock) = Make(phone: new FakePhone().Answers(Handed(TimeSpan.FromMinutes(30))));

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0.AddMinutes(20);

        Assert.Equal(Token, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Equal(1, phone.Asks);
    }

    [Fact]
    public void AConsentOnTheWatchIsSaid()
    {
        var (source, _, _, _) = Make(new FakeAccount().Answers(new AccountConsent()));

        var answer = source.TokenAsync(CancellationToken.None).Result;

        Assert.Equal(new WatchTokenAnswer(null, TokenFrom.None, TokenTrouble.ConsentOnWatch), answer);
    }

    [Fact]
    public void WhileTheWatchWantsConsentThePhonesTokenPlays()
    {
        var (source, _, _, _) = Make(new FakeAccount().Answers(new AccountConsent()), new FakePhone().Answers(Handed()));

        var answer = source.TokenAsync(CancellationToken.None).Result;

        Assert.Equal(new WatchTokenAnswer(Token, TokenFrom.Phone, TokenTrouble.ConsentOnWatch), answer);
    }

    [Fact]
    public void ConsentIsNotAskedForAgainUntilGiven()
    {
        var (source, account, _, clock) = Make(new FakeAccount().Answers(new AccountConsent(), new AccountToken(WatchToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0.AddHours(2);
        Assert.Equal(TokenTrouble.ConsentOnWatch, source.TokenAsync(CancellationToken.None).Result.Trouble);
        Assert.Equal(1, account.Asks);

        source.Consented();
        Assert.Equal(new WatchTokenAnswer(WatchToken, TokenFrom.Watch, TokenTrouble.None), source.TokenAsync(CancellationToken.None).Result);
        Assert.Equal(2, account.Asks);
    }

    [Fact]
    public void AFailedAccountIsAskedAgainAfterItsSpacing()
    {
        var (source, account, _, clock) = Make(new FakeAccount().Answers(new AccountMissing(AccountTrouble.Failed), new AccountToken(WatchToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0 + WatchTokenSource.AccountSpacing - TimeSpan.FromSeconds(1);
        source.TokenAsync(CancellationToken.None).Wait();
        Assert.Equal(1, account.Asks);

        clock.Now = T0 + WatchTokenSource.AccountSpacing;
        Assert.Equal(WatchToken, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Equal(2, account.Asks);
    }

    [Theory]
    [InlineData(AccountTrouble.NoAccount)]
    [InlineData(AccountTrouble.Refused)]
    public void AnAccountWithNoneIsCheckedAgainLater(AccountTrouble why)
    {
        var (source, account, _, clock) = Make(new FakeAccount().Answers(new AccountMissing(why), new AccountToken(WatchToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0 + WatchTokenSource.AccountRecheck - TimeSpan.FromSeconds(1);
        source.TokenAsync(CancellationToken.None).Wait();
        Assert.Equal(1, account.Asks);

        clock.Now = T0 + WatchTokenSource.AccountRecheck;
        source.TokenAsync(CancellationToken.None).Wait();
        Assert.Equal(2, account.Asks);
    }

    [Fact]
    public void TheSpacingsAreTheDecidedOnes()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), WatchTokenSource.AccountSpacing);
        Assert.Equal(TimeSpan.FromMinutes(15), WatchTokenSource.AccountRecheck);
    }

    [Fact]
    public void ThePhoneIsAskedAtMostOnceAMinute()
    {
        var (source, _, phone, clock) = Make();

        source.TokenAsync(CancellationToken.None).Wait();
        clock.Now = T0.AddSeconds(59);
        source.TokenAsync(CancellationToken.None).Wait();
        Assert.Equal(1, phone.Asks);

        clock.Now = T0.AddMinutes(1);
        source.TokenAsync(CancellationToken.None).Wait();
        Assert.Equal(2, phone.Asks);
    }

    [Theory]
    [InlineData(AccountTrouble.Failed, null, TokenTrouble.NoPhone)]
    [InlineData(AccountTrouble.Failed, TokenRefusal.SignIn, TokenTrouble.SignInOnPhone)]
    [InlineData(AccountTrouble.Failed, TokenRefusal.Failed, TokenTrouble.Unreachable)]
    [InlineData(AccountTrouble.Refused, null, TokenTrouble.NoPhone)]
    [InlineData(AccountTrouble.NoAccount, null, TokenTrouble.NoAccountOnWatch)]
    [InlineData(AccountTrouble.NoAccount, TokenRefusal.SignIn, TokenTrouble.NoAccountOnWatch)]
    public void NeitherAnsweringSaysWhy(AccountTrouble account, TokenRefusal? phone, TokenTrouble trouble)
    {
        KeyMessage? said = phone is { } why ? new TokenNone(TokenScope.DriveReadOnly, why) : null;
        var (source, _, _, _) = Make(new FakeAccount().Answers(new AccountMissing(account)), new FakePhone().Answers(said));

        Assert.Equal(new WatchTokenAnswer(null, TokenFrom.None, trouble), source.TokenAsync(CancellationToken.None).Result);
    }

    [Fact]
    public void ThePhoneSayingNoneLetsGoWhatItHanded()
    {
        var (source, _, _, clock) = Make(phone: new FakePhone().Answers(Handed(TimeSpan.FromMinutes(4)), new TokenNone(TokenScope.DriveReadOnly, TokenRefusal.SignIn)));

        Assert.Equal(Token, source.TokenAsync(CancellationToken.None).Result.Token);
        clock.Now = T0.AddMinutes(2);

        // Nearly done, so the phone is asked again, and its "none" lets the old token go.
        Assert.Equal(new WatchTokenAnswer(null, TokenFrom.None, TokenTrouble.SignInOnPhone), source.TokenAsync(CancellationToken.None).Result);
    }

    [Fact]
    public void ARefusedTokenIsForgottenAndTheWatchTold()
    {
        var (source, account, _, _) = Make(new FakeAccount().Answers(new AccountToken(WatchToken), new AccountToken(OtherToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        source.Refused(WatchToken);

        Assert.Equal(OtherToken, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Equal([WatchToken], account.Invalidated);
        Assert.Equal(2, account.Asks);
    }

    [Fact]
    public void ARefusedHandedTokenIsForgotten()
    {
        var (source, account, phone, clock) = Make(phone: new FakePhone().Answers(Handed(), new TokenHandoff(TokenScope.DriveReadOnly, OtherToken, TimeSpan.FromMinutes(40))));

        source.TokenAsync(CancellationToken.None).Wait();
        source.Refused(Token);
        clock.Now = T0.AddMinutes(1);

        Assert.Equal(OtherToken, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Equal(2, phone.Asks);
        Assert.Empty(account.Invalidated);
    }

    [Fact]
    public void ATokenRefusedAfterAnotherCameIsNotForgotten()
    {
        var (source, account, _, _) = Make(new FakeAccount().Answers(new AccountToken(WatchToken)));

        source.TokenAsync(CancellationToken.None).Wait();
        source.Refused(OtherToken);

        Assert.Equal(WatchToken, source.TokenAsync(CancellationToken.None).Result.Token);
        Assert.Empty(account.Invalidated);
        Assert.Equal(1, account.Asks);
    }

    [Fact]
    public void OneAskAtATime()
    {
        var account = new FakeAccount { Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) }.Answers(new AccountToken(WatchToken));
        var (source, _, _, _) = Make(account);

        var first = source.TokenAsync(CancellationToken.None);
        var second = source.TokenAsync(CancellationToken.None);
        account.Hold.SetResult();

        Assert.Equal(WatchToken, first.Result.Token);
        Assert.Equal(WatchToken, second.Result.Token);
        Assert.Equal(1, account.Asks);
    }

    [Fact]
    public void TheSourceKeepsNothingButMemory()
    {
        // No property, and no member that hands out a token as text, bytes or a stream: nothing to write down.
        var type = typeof(WatchTokenSource);
        Assert.Empty(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static));
        var handing = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.ReturnType == typeof(string) || method.ReturnType == typeof(byte[]) || typeof(Stream).IsAssignableFrom(method.ReturnType))
            .Where(method => method.Name != nameof(ToString))
            .ToList();
        Assert.Empty(handing);
        Assert.DoesNotContain(type.GetFields(BindingFlags.NonPublic | BindingFlags.Instance), field => field.FieldType == typeof(string));
    }

    [Fact]
    public void TheAnswerNeverSaysTheToken()
    {
        var (source, _, _, _) = Make(new FakeAccount().Answers(new AccountToken(WatchToken)));

        var answer = source.TokenAsync(CancellationToken.None).Result;

        Assert.DoesNotContain(WatchSentinel, answer.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(WatchSentinel, source.ToString()!, StringComparison.Ordinal);
    }
}
