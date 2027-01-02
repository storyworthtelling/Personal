using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things.Tests;

/// <summary>
/// Each expected checksum was taken over the whole message another project's packer (tinytuya 1.22.1) makes from the same
/// invented key and words, so the wire isn't checked against itself and nothing here is shaped like a key.
/// </summary>
public class TuyaTests
{
    private const string Key = "0123456789abcdef";
    private static readonly byte[] KeyBytes = Encoding.ASCII.GetBytes(Key);
    private static readonly byte[] Words = """{"dps":{"1":true}}"""u8.ToArray();
    private static readonly byte[] Nonce = "abcdefghijkl"u8.ToArray();

    private static string Sum(byte[] bytes) => TuyaWire.Checksum(bytes).ToString("x8");

    [Theory]
    [InlineData("3.3", 1, 7, "b7bb280b")]
    [InlineData("3.3", 2, 10, "6cc21e30")]
    [InlineData("3.4", 3, 13, "174d8fdf")]
    [InlineData("3.5", 4, 13, "b9f82369")]
    public void AMessageIsWrappedAsTheDeviceExpects(string version, uint sequence, uint command, string sum) =>
        Assert.Equal(sum, Sum(TuyaWire.Pack(version, KeyBytes, sequence, command, Words, Nonce)));

    [Fact]
    public void ANewDevicesAnswerIsOpened()
    {
        var bytes = TuyaWire.PackNew(KeyBytes, 5, 16, [0, 0, 0, 0, .. Words], Nonce);
        Assert.Equal("b038137b", Sum(bytes));
        Assert.Equal(bytes.Length, TuyaWire.Length(bytes));
        var opened = TuyaWire.Open("3.5", KeyBytes, bytes)!;
        Assert.Equal((16u, 0u), (opened.Command, opened.Code));
        Assert.Equal(Words, opened.Payload);
        Assert.Null(TuyaWire.Open("3.5", Encoding.ASCII.GetBytes("fedcba9876543210"), bytes));
    }

    [Theory]
    [InlineData("3.4", "623288b0")]
    [InlineData("3.5", "575940ff")]
    public void TheTwoHalvesMakeTheSameKey(string version, string sum) =>
        Assert.Equal(sum, Sum(TuyaWire.SessionKey(version, KeyBytes,
            Enumerable.Range(0, 16).Select(one => (byte)one).ToArray(), Enumerable.Range(100, 16).Select(one => (byte)one).ToArray())));

    [Theory]
    [InlineData("3.3", "39771778")]
    [InlineData("3.5", "c0950bcc")]
    public void ADeviceAnnouncingItselfIsRead(string version, string sum)
    {
        var words = Encoding.ASCII.GetBytes(
            $$"""{"ip":"192.0.2.10","gwId":"bf00000000000000abcd","active":2,"ability":0,"encrypt":true,"productKey":"keyabc","version":"{{version}}"}""");
        var bytes = version == "3.5"
            ? TuyaWire.PackNew(TuyaFinder.Everyones, 0, 35, [0, 0, 0, 0, .. words], Nonce)
            : FakeTuya.Answer(version, TuyaFinder.Everyones, 19, words, sequence: 0);

        Assert.Equal(sum, Sum(bytes));
        Assert.Equal(new FoundThing("bf00000000000000abcd", ThingRoad.Tuya, ThingKind.Other, "192.0.2.10", "keyabc", version), TuyaFinder.Read(bytes));
    }

    [Fact]
    public void NoiseIsNotADevice() =>
        Assert.All(
            new byte[][] { [], [0], [0, 0, 0x55, 0xAA, .. new byte[11], 8], Enumerable.Repeat((byte)0xFF, 22).ToArray() },
            noise => Assert.Null(TuyaFinder.Read(noise)));

    [Theory]
    [InlineData("3.3")]
    [InlineData("3.4")]
    [InlineData("3.5")]
    public async Task APlugIsReadAndSwitched(string version)
    {
        using var plug = new FakeTuya(version, KeyBytes, """{"1":false,"9":0}""");
        var thing = new TuyaThing(plug.Address, "bf00000000000000abcd", Key, version, ThingKind.Plug);

        Assert.Equal(new ThingState(false), (await thing.ReadAsync(default)).State);
        Assert.Equal(ThingOutcome.Answered, (await thing.SetAsync(new ThingChange(On: true), default)).Outcome);
        Assert.Equal(new ThingState(true), (await thing.ReadAsync(default)).State);
    }

    [Theory]
    [InlineData("3.3")]
    [InlineData("3.4")]
    [InlineData("3.5")]
    public async Task ALightIsDimmedAndWarmed(string version)
    {
        using var light = new FakeTuya(version, KeyBytes, """{"20":false,"21":"white","22":1000,"23":0}""");
        var thing = new TuyaThing(light.Address, "bf00000000000000abcd", Key, version, ThingKind.Light);

        Assert.True((await thing.SetAsync(new ThingChange(Brightness: 35, Kelvin: 2700), default)).Answered);
        Assert.Equal(new ThingState(true, 35, 2700), (await thing.ReadAsync(default)).State);
    }

    [Theory]
    [InlineData("3.3")]
    [InlineData("3.4")]
    [InlineData("3.5")]
    public async Task AWrongKeyIsNeverTakenForAnAnswer(string version)
    {
        using var plug = new FakeTuya(version, KeyBytes, """{"1":false}""");
        var answer = await new TuyaThing(plug.Address, "x", "fedcba9876543210", version, ThingKind.Plug).ReadAsync(default);
        Assert.NotEqual(ThingOutcome.Answered, answer.Outcome);
    }

    [Fact]
    public async Task ADeviceThatHangsUpOnceIsCalledAgain()
    {
        using var plug = new FakeTuya("3.3", KeyBytes, """{"1":true}""", hangUps: 2);
        Assert.Equal(new ThingState(true), (await new TuyaThing(plug.Address, "x", Key, "3.3", ThingKind.Plug).ReadAsync(default)).State);
    }

    [Fact]
    public async Task NothingAtTheAddressIsSilent()
    {
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        var address = (IPEndPoint)free.LocalEndpoint;
        free.Stop();
        Assert.Equal(ThingOutcome.Silent, (await new TuyaThing(address, "x", Key, "3.3", ThingKind.Plug).ReadAsync(default)).Outcome);
    }

    [Fact]
    public async Task AKeyOfTheWrongLengthIsNeverTried() =>
        Assert.Equal(ThingOutcome.Refused,
            (await new TuyaThing(new IPEndPoint(IPAddress.Loopback, 1), "x", "short", "3.3", ThingKind.Plug).ReadAsync(default)).Outcome);

    [Theory]
    [InlineData(255, 0, 0, "000003e803e8")]
    [InlineData(0, 0, 255, "00f003e803e8")]
    [InlineData(255, 255, 255, "0000000003e8")]
    public void AColorGoesAcrossAndComesBack(byte red, byte green, byte blue, string spelled)
    {
        var points = TuyaPoints.Change(new ThingChange(Color: new LightColor(red, green, blue)), ThingKind.Light);
        Assert.Equal(spelled, (string?)points["24"]);
        Assert.Equal(new LightColor(red, green, blue), TuyaPoints.State(points)!.Color);
    }

    [Fact]
    public void AnOlderLightIsDimmedInItsOwnNumbers()
    {
        var points = TuyaPoints.Change(new ThingChange(On: true, Brightness: 100), ThingKind.Light, older: true);
        Assert.Equal("""{"1":true,"3":255}""", points.ToJsonString());
        Assert.Equal(ThingKind.Light, TuyaPoints.Kind(new JsonObject { ["1"] = true, ["2"] = "white", ["3"] = 255 }));
        Assert.Equal(ThingKind.Plug, TuyaPoints.Kind(new JsonObject { ["1"] = true, ["9"] = 0 }));
    }

    /// <summary>A device on this computer that keeps its points and answers as a real one of its version does.</summary>
    private sealed class FakeTuya : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly JsonObject points;
        private int hangUps;

        public FakeTuya(string version, byte[] key, string points, int hangUps = 0)
        {
            this.points = (JsonObject)JsonNode.Parse(points)!;
            this.hangUps = hangUps;
            listener.Start();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        using var caller = await listener.AcceptTcpClientAsync();
                        if (this.hangUps-- > 0)
                        {
                            continue;
                        }

                        try
                        {
                            await TalkAsync(caller.GetStream(), version, key);
                        }
                        catch (IOException)
                        {
                            // the caller rang off
                        }
                    }
                }
                catch (Exception over) when (over is ObjectDisposedException or SocketException)
                {
                    // the test is done
                }
            });
        }

        public IPEndPoint Address => (IPEndPoint)listener.LocalEndpoint;

        public void Dispose() => listener.Dispose();

        private async Task TalkAsync(NetworkStream stream, string version, byte[] key)
        {
            var buffer = new byte[4096];
            var held = Array.Empty<byte>();
            byte[] mine = new byte[16], theirs = [];
            RandomNumberGenerator.Fill(mine);
            while (true)
            {
                while (TuyaWire.Length(held) is not { } size || held.Length < size)
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                    {
                        return;
                    }

                    held = [.. held, .. buffer.AsSpan(0, read)];
                }

                var length = TuyaWire.Length(held)!.Value;
                var (command, words) = Opened(version, key, held[..length]);
                held = held[length..];
                switch (command)
                {
                    case 3 when words is not null:
                        theirs = words;
                        await stream.WriteAsync(Answer(version, key, 4, [.. mine, .. HMACSHA256.HashData(key, theirs)]));
                        break;
                    case 5:
                        key = TuyaWire.SessionKey(version, key, theirs, mine);
                        break;
                    case 10 or 16:
                        // A device that can't read a question answers with words of its own rather than staying quiet.
                        await stream.WriteAsync(Answer(version, key, command, words is null
                            ? "json obj data unvalid"u8.ToArray()
                            : Encoding.UTF8.GetBytes(new JsonObject { ["dps"] = points.DeepClone() }.ToJsonString())));
                        break;
                    case 7 or 13 when words is not null:
                        var said = (JsonObject)JsonNode.Parse(words)!;
                        foreach (var (name, value) in (JsonObject)(said["dps"] ?? said["data"]!["dps"])!)
                        {
                            points[name] = value!.DeepClone();
                        }

                        await stream.WriteAsync(Answer(version, key, command, []));
                        break;
                    default:
                        return;
                }
            }
        }

        // What is sent to a device has no code in front, which is the one way its frames differ from its answers.
        private static (uint Command, byte[]? Words) Opened(string version, byte[] key, byte[] bytes)
        {
            if (version == "3.5")
            {
                var opened = TuyaWire.Open(version, key, bytes);
                return (opened?.Command ?? 0, opened?.Payload);
            }

            var tail = version == "3.4" ? 36 : 8;
            var body = bytes[16..^tail];
            try
            {
                var words = version == "3.4" ? TuyaWire.Decrypt(key, body) : TuyaWire.Decrypt(key, body[0] == '3' && body.Length % 16 == 15 ? body[15..] : body);
                return (bytes[11], version == "3.4" && words.Length > 15 && words[0] == '3' && words[1] == '.' ? words[15..] : words);
            }
            catch (CryptographicException)
            {
                return (bytes[11], null);
            }
        }

        public static byte[] Answer(string version, byte[] key, uint command, byte[] words, byte sequence = 1)
        {
            if (version == "3.5")
            {
                return TuyaWire.PackNew(key, 1, command, [0, 0, 0, 0, .. words], RandomNumberGenerator.GetBytes(12));
            }

            var sealedWords = words.Length == 0 ? [] : TuyaWire.Encrypt(key, words);
            var tail = version == "3.4" ? 36 : 8;
            byte[] said = [0, 0, 0x55, 0xAA, 0, 0, 0, sequence, 0, 0, 0, (byte)command, 0, 0, 0, (byte)(4 + sealedWords.Length + tail), 0, 0, 0, 0, .. sealedWords];
            var check = version == "3.4" ? HMACSHA256.HashData(key, said) : Convert.FromHexString(TuyaWire.Checksum(said).ToString("x8"));
            return [.. said, .. check, 0, 0, 0xAA, 0x55];
        }
    }
}
