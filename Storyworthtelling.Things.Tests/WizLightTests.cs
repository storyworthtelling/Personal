using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Storyworthtelling.Things.Tests;

public class WizLightTests
{
    [Fact]
    public async Task ALightSaysWhatItIsDoing()
    {
        using var light = new FakeWiz(_ => """{"method":"getPilot","env":"pro","result":{"mac":"a8bb50000001","rssi":-61,"state":true,"temp":2700,"dimming":40}}""");

        var answer = await new WizLight(light.Address).ReadAsync(default);

        Assert.Equal(ThingOutcome.Answered, answer.Outcome);
        Assert.Equal(new ThingState(true, 40, 2700), answer.State);
    }

    [Fact]
    public async Task AMessageLostOnTheWayIsSentAgain()
    {
        var heard = 0;
        using var light = new FakeWiz(_ => ++heard < 3 ? null : """{"method":"setPilot","result":{"success":true}}""");

        var answer = await new WizLight(light.Address).SetAsync(new ThingChange(On: true), default);

        Assert.True(answer.Answered);
        Assert.Equal(3, heard);
        Assert.InRange(answer.Took, TimeSpan.FromMilliseconds(350), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task ALightThatNeverAnswersIsSilentNotAnError()
    {
        using var light = new FakeWiz(_ => null);
        Assert.Equal(ThingOutcome.Silent, (await new WizLight(light.Address).ReadAsync(default)).Outcome);
    }

    [Fact]
    public async Task AnAnswerToSomethingElseIsPassedOver()
    {
        using var light = new FakeWiz(
            _ => """{"method":"syncPilot","params":{"state":false}}""",
            _ => "not words at all",
            _ => """{"method":"getPilot","result":{"state":true}}""");

        Assert.Equal(new ThingState(true), (await new WizLight(light.Address).ReadAsync(default)).State);
    }

    [Fact]
    public async Task ALightThatRefusesSaysSo()
    {
        using var light = new FakeWiz(_ => """{"method":"setPilot","error":{"code":-32600,"message":"Invalid Request"}}""");
        Assert.Equal(ThingOutcome.Refused, (await new WizLight(light.Address).SetAsync(new ThingChange(On: false), default)).Outcome);
    }

    [Fact]
    public async Task AskingCanBeCalledOff()
    {
        using var light = new FakeWiz(_ => null);
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new WizLight(light.Address).ReadAsync(cancel.Token));
    }

    [Theory]
    [InlineData(false, 80, null, """{"state":false}""")]
    [InlineData(true, null, null, """{"state":true}""")]
    [InlineData(null, 3, null, """{"state":true,"dimming":10}""")]
    [InlineData(true, 60, 2700, """{"state":true,"temp":2700,"dimming":60}""")]
    public void AChangeIsSpelledTheWayWizDoes(bool? on, int? bright, int? kelvin, string spelled) =>
        Assert.Equal(spelled, WizLight.Pilot(new ThingChange(on, bright, kelvin)).ToJsonString());

    [Fact]
    public void AColorWinsOverAWhite() =>
        Assert.Equal("""{"state":true,"r":215,"g":38,"b":61}""",
            WizLight.Pilot(new ThingChange(Kelvin: 2700, Color: new LightColor(215, 38, 61))).ToJsonString());

    /// <summary>The checksum is over the message another project's own test expects (pywizlight), so this isn't checked against itself.</summary>
    [Fact]
    public void ASignedChangeMatchesAPublishedAnswer()
    {
        var key = Enumerable.Range(0, 16).Select(one => (byte)(one * 0x11)).ToArray();
        var message = WizLight.Message("setPilot", WizLight.Pilot(new ThingChange(On: true)), key, 1790441723);
        Assert.StartsWith("""{"method":"setPilot","env":"pro","params":{"state":true,"sigTs":1790441723},"hmac":""", message, StringComparison.Ordinal);
        Assert.Equal("8c87f610", TuyaWire.Checksum(Encoding.UTF8.GetBytes(message)).ToString("x8"));
    }

    [Fact]
    public async Task EveryLightThatAnswersIsFoundOnceWithWhatItIs()
    {
        using var light = new FakeWiz(asked => asked.Contains("registration", StringComparison.Ordinal)
            ? """{"method":"registration","env":"pro","result":{"mac":"a8bb50000002","success":true}}"""
            : """{"method":"getSystemConfig","env":"pro","result":{"mac":"a8bb50000002","moduleName":"ESP10_SOCKET_06","fwVersion":"1.25.0"}}""");
        var found = new List<FoundThing>();

        await WizFinder.FindAsync(found.Add, TimeSpan.FromSeconds(1.5), light.Address, default);

        var thing = Assert.Single(found);
        Assert.Equal(new FoundThing("a8bb50000002", ThingRoad.Wiz, ThingKind.Plug, "127.0.0.1", "ESP10_SOCKET_06"), thing);
        Assert.Equal("Plug over Wiz", thing.ToString());
    }

    [Theory]
    [InlineData("ESP01_SHRGB_03", ThingKind.Light)]
    [InlineData("ESP10_SOCKET_06", ThingKind.Plug)]
    [InlineData("ESP03_FANDIMS_31", ThingKind.Other)]
    public void AModuleSaysWhatItIs(string model, ThingKind kind) => Assert.Equal(kind, WizFinder.Kind(model));

    /// <summary>A light on this computer. Each answer it is given is one datagram; null is a message lost.</summary>
    private sealed class FakeWiz : IDisposable
    {
        private readonly UdpClient socket = new(new IPEndPoint(IPAddress.Loopback, 0));

        public FakeWiz(params Func<string, string?>[] answers)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var heard = await socket.ReceiveAsync();
                        foreach (var answer in answers)
                        {
                            if (answer(Encoding.UTF8.GetString(heard.Buffer)) is { } words)
                            {
                                await socket.SendAsync(Encoding.UTF8.GetBytes(words), heard.RemoteEndPoint);
                            }
                        }
                    }
                }
                catch (Exception over) when (over is ObjectDisposedException or SocketException)
                {
                    // the test is done
                }
            });
        }

        public IPEndPoint Address => (IPEndPoint)socket.Client.LocalEndPoint!;

        public void Dispose() => socket.Dispose();
    }
}
