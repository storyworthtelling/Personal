using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Storyworthtelling.Things.Tests;

public class TuyaCloudTests
{
    private const string Id = "made-up-id";
    private const string Secret = "made-up-secret";
    private const string Token = """{"success":true,"result":{"access_token":"pass","expire_time":7200}}""";
    private static readonly string West = TuyaCloud.Centers[0];
    private static readonly string East = TuyaCloud.Centers[1];

    private readonly FakeTuyaCloud tuya = new();

    private Task<TuyaKeysAnswer> AskAsync(string center = "") =>
        new TuyaCloud(new HttpClient(tuya), Id, Secret, TimeProvider.System).AskAsync(center, CancellationToken.None);

    [Fact]
    public async Task EveryThingComesWithItsNameKindAndKey()
    {
        tuya.On(West, "token", Token);
        tuya.On(West, "devices", """
            {"success":true,"result":{"has_more":true,"last_row_key":"next one","devices":[
              {"id":"a","name":"Tree plug","category":"cz","local_key":"0123456789abcdef"},
              {"id":"b","name":"Porch left","category":"dj","local_key":"fedcba9876543210"}]}}
            """);
        tuya.On(West, "last_row_key", """
            {"success":true,"result":{"has_more":false,"devices":[
              {"id":"c","name":"Hall button","category":"wxkg","sub":true,"local_key":"0123456789abcdef"},
              {"id":"d","name":"Fan","category":"kg","local_key":"0123456789abcdef"}]}}
            """);

        var answer = await AskAsync();

        Assert.Equal((TuyaKeysOutcome.Got, West), (answer.Outcome, answer.Center));
        Assert.Equal(
            [("a", "Tree plug", ThingKind.Plug), ("b", "Porch left", ThingKind.Light), ("d", "Fan", ThingKind.Switch)],
            answer.Keys.Select(one => (one.Id, one.Name, one.Kind)));
        Assert.Equal(1, answer.LeftOut);
        Assert.DoesNotContain("0123", answer.Keys[0].ToString());
    }

    /// <summary>Tuya's rule, worked out here by hand: the id, the pass, the time, then what is asked for.</summary>
    [Fact]
    public async Task EachAskIsSignedAndTheSecretIsNeverSent()
    {
        tuya.On(West, "token", Token);
        tuya.On(West, "devices", """{"success":true,"result":{"has_more":true,"last_row_key":"next one","devices":[]}}""");
        tuya.On(West, "last_row_key", """{"success":true,"result":{"has_more":false,"devices":[]}}""");
        await AskAsync();

        var asked = tuya.Asked.First(one => one.RequestUri!.Query.Contains("last_row_key=next%20one", StringComparison.Ordinal));
        string Said(string name) => asked.Headers.GetValues(name).Single();
        var nothing = Convert.ToHexStringLower(SHA256.HashData([]));
        var words = $"{Id}pass{Said("t")}GET\n{nothing}\n\n{Uri.UnescapeDataString(asked.RequestUri!.PathAndQuery)}";
        Assert.Equal(Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(words))), Said("sign"));
        Assert.Equal("pass", Said("access_token"));
        Assert.All(tuya.Asked, one => Assert.DoesNotContain(Secret, one.ToString()));
    }

    [Fact]
    public async Task AProjectInAnotherDataCenterIsFoundAndRemembered()
    {
        tuya.On(West, "token", """{"success":false,"code":1004,"msg":"sign invalid"}""");
        tuya.On(East, "token", Token);
        tuya.On(East, "devices", """{"success":true,"result":{"devices":[{"id":"a","name":"Lamp","category":"dj","local_key":"0123456789abcdef"}]}}""");

        Assert.Equal(East, (await AskAsync()).Center);
        tuya.Asked.Clear();
        await AskAsync(East);
        Assert.All(tuya.Asked, one => Assert.Equal(East, one.RequestUri!.Host));
    }

    [Theory]
    [InlineData(1004, TuyaKeysOutcome.WrongCodes)]
    [InlineData(1005, TuyaKeysOutcome.WrongCodes)]
    [InlineData(28841002, TuyaKeysOutcome.TrialOver)]
    [InlineData(28841105, TuyaKeysOutcome.NotAllowed)]
    [InlineData(1106, TuyaKeysOutcome.NoAppLinked)]
    [InlineData(500, TuyaKeysOutcome.Failed)]
    public async Task ARefusalSaysWhichStepToGoBackTo(int code, TuyaKeysOutcome outcome)
    {
        tuya.On(West, "token", Token);
        tuya.On(West, "devices", $$"""{"success":false,"code":{{code}},"msg":"no"}""");

        var answer = await AskAsync();
        Assert.Equal((outcome, code), (answer.Outcome, answer.Code));
    }

    [Fact]
    public async Task NothingLinkedAnywhereIsNotAnEmptyHouse()
    {
        tuya.On(West, "token", Token);
        tuya.On(West, "devices", """{"success":true,"result":{"devices":[]}}""");
        Assert.Equal(TuyaKeysOutcome.NoAppLinked, (await AskAsync()).Outcome);
    }

    [Fact]
    public async Task NoNetworkAndAnswersThatAreNotTuyasAreSaidApart()
    {
        tuya.Down = true;
        Assert.Equal(TuyaKeysOutcome.Unreachable, (await AskAsync()).Outcome);
        tuya.Down = false;
        tuya.On(West, "token", "<html>");
        Assert.Equal(TuyaKeysOutcome.Failed, (await AskAsync()).Outcome);
    }

    private sealed class FakeTuyaCloud : HttpMessageHandler
    {
        private readonly List<(string Host, string Part, string Words)> answers = [];

        public List<HttpRequestMessage> Asked { get; } = [];

        public bool Down { get; set; }

        // The later answer wins, so a page's own words come before the list's.
        public void On(string host, string part, string words) => answers.Insert(0, (host, part, words));

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (Down)
            {
                throw new HttpRequestException("No route.");
            }

            Asked.Add(request);
            var words = answers.FirstOrDefault(one => one.Host == request.RequestUri!.Host && request.RequestUri.PathAndQuery.Contains(one.Part)).Words
                ?? """{"success":false,"code":1005,"msg":"client_id invalid"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(words) });
        }
    }
}
