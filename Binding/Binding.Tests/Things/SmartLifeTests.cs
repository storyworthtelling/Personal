using System.Net;
using Binding.Domain.Things;
using Binding.Infrastructure.Things;
using Storyworthtelling.Things;
using Storyworthtelling.Voice.Secrets;

namespace Binding.Tests.Things;

public sealed class SmartLifeTests : IDisposable
{
    private const string Key = "0123456789abcdef";
    private readonly string folder = Directory.CreateTempSubdirectory("binding-").FullName;
    private readonly FakeTuya tuya = new();
    private readonly FakeVault vault = new();
    private readonly FixedClock clock = new();
    private readonly List<string> log = [];

    private SmartLife Phone(string name = "one") => new(
        Path.Combine(folder, name), () => new SecretsVaultService(vault, () => "words"), new HttpClient(tuya), clock, (_, line) => log.Add(line));

    [Fact]
    public async Task TheKeysAreKeptOnThePhoneAndInTheVault()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        var phone = Phone();
        Assert.False(phone.SignedIn);
        Assert.Equal(TuyaKeysOutcome.Got, (await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None)).Outcome);

        var again = Phone();
        Assert.True(again.SignedIn);
        Assert.Equal(new TuyaKey("a", Key, "Tree plug", ThingKind.Plug), again.KeyFor("a"));
        Assert.Equal("made-up-secret", vault.Held.Binding.TuyaAccessSecret);
        Assert.Equal(Key, Assert.Single(vault.Held.Binding.TuyaThings).Key);
        Assert.Equal(["SMART LIFE keys: Got, 1 kept, 0 left out"], log);
    }

    [Fact]
    public async Task TheOtherPhoneTakesThemFromTheVaultWithoutAskingTuya()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        await Phone().AskAsync("made-up-id", "made-up-secret", CancellationToken.None);
        tuya.Asks = 0;

        var other = Phone("two");
        Assert.True(await other.LookForKeysAsync(CancellationToken.None));
        Assert.NotNull(other.KeyFor("a"));
        Assert.Equal(0, tuya.Asks);
    }

    [Fact]
    public async Task AnAskThatFailsLosesNothing()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        var phone = Phone();
        await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None);
        tuya.Refusal = 28841002;

        Assert.Equal(TuyaKeysOutcome.TrialOver, (await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None)).Outcome);
        Assert.NotNull(phone.KeyFor("a"));
        Assert.Single(vault.Held.Binding.TuyaThings);
    }

    [Fact]
    public async Task ACopyTheVaultMissedIsSentLater()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        vault.Down = true;
        var phone = Phone();
        await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None);
        Assert.Empty(vault.Held.Binding.TuyaThings);

        vault.Down = false;
        Assert.False(await phone.MeetVaultAsync(CancellationToken.None));
        Assert.Single(vault.Held.Binding.TuyaThings);
    }

    [Fact]
    public async Task TuyaIsNotAskedTwiceInARow()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        var phone = Phone();
        Assert.False(await phone.LookForKeysAsync(CancellationToken.None));
        Assert.Equal(0, tuya.Asks);

        await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None);
        Assert.False(await phone.LookForKeysAsync(CancellationToken.None));
        clock.Seconds += 300;
        Assert.True(await phone.LookForKeysAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AThingWithItsKeyIsNamedAndOpened()
    {
        tuya.Things = $$"""{"id":"a","name":"Tree plug","category":"cz","local_key":"{{Key}}"}""";
        var phone = Phone();
        await phone.AskAsync("made-up-id", "made-up-secret", CancellationToken.None);
        var roads = new WifiRoads(phone.KeyFor, (_, _, _) => Task.CompletedTask);
        var heard = new FoundThing("a", ThingRoad.Tuya, ThingKind.Other, "192.0.2.5", "product", "3.4");

        var known = roads.Known(heard);
        Assert.Equal((ThingKind.Plug, "Tree plug"), (known.Kind, known.Name));
        var entry = Assert.Single(ThingBook.Empty.Found(known).Entries);
        Assert.Equal("Tree plug", entry.Thing.Name);
        Assert.NotNull(roads.Open(entry.Thing));
        Assert.Null(roads.Open(entry.Thing with { Id = "b" }));
        Assert.Null(roads.Open(entry.Thing with { Version = "3.1" }));
        Assert.Equal(heard with { Id = "b" }, roads.Known(heard with { Id = "b" }));
    }

    [Fact]
    public void FindSaysWhatSmartLifeStillNeeds()
    {
        FoundThing[] heard = [new("a", ThingRoad.Tuya, ThingKind.Other, "192.0.2.5"), new("b", ThingRoad.Tuya, ThingKind.Plug, "192.0.2.6")];

        Assert.Equal("Sign in once, then direct", Assert.Single(FindWords.Makers([], signedIn: false)).Line);
        Assert.Equal(("1 thing on your Wi-Fi. Sign in once, then direct.", FindWords.SignIn),
            FindWords.Makers([heard[0]], signedIn: false).Select(one => (one.Line, one.Act)).Single());
        Assert.Equal("1 plug, on your Wi-Fi. Smart Life gave no key for 1 more.", Assert.Single(FindWords.Makers(heard, signedIn: true)).Line);
        Assert.Empty(FindWords.Makers([], signedIn: true));
    }

    [Fact]
    public void EveryFailureSaysWhatToDo()
    {
        foreach (var outcome in Enum.GetValues<TuyaKeysOutcome>())
        {
            Assert.Equal(outcome == TuyaKeysOutcome.Got, SmartLifeWords.Problem(outcome) is null);
        }
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class FakeTuya : HttpMessageHandler
    {
        public string Things { get; set; } = string.Empty;

        public int Refusal { get; set; }

        public int Asks { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asks++;
            var words = request.RequestUri!.AbsolutePath.EndsWith("token", StringComparison.Ordinal) ? """{"success":true,"result":{"access_token":"pass"}}"""
                : Refusal > 0 ? """{"success":false,"code":""" + Refusal + "}"
                : """{"success":true,"result":{"has_more":false,"devices":[""" + Things + "]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(words) });
        }
    }

    private sealed class FakeVault : ISecretsVaultStore
    {
        public SecretsVault Held { get; private set; } = SecretsVault.Empty;

        public bool Down { get; set; }

        public Task<SecretsVaultLoadResult> LoadAsync(string passphrase, CancellationToken cancellationToken) =>
            Down ? throw new IOException("No route.") : Task.FromResult(SecretsVaultLoadResult.Loaded(Held));

        public Task SaveAsync(SecretsVault vault, string passphrase, CancellationToken cancellationToken)
        {
            Held = vault;
            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : TimeProvider
    {
        public long Seconds { get; set; }

        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2030, 5, 4, 18, 0, 0, TimeSpan.Zero).AddSeconds(Seconds);

        public override long TimestampFrequency => 1;

        public override long GetTimestamp() => Seconds;
    }
}
