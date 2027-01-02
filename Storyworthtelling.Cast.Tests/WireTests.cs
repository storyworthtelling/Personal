using System.Text.Json.Nodes;

namespace Storyworthtelling.Cast.Tests;

public class WireTests
{
    [Fact]
    public async Task AMessageComesBackAsItWent()
    {
        var sent = new CastEnvelope("sender-0", "receiver-0", "urn:x", $"{{\"name\":\"{new string('é', 200)}\"}}"); // a length past one byte
        using var stream = new MemoryStream(sent.Write());

        Assert.Equal(sent, await CastEnvelope.ReadAsync(stream, CancellationToken.None));
        Assert.Null(await CastEnvelope.ReadAsync(stream, CancellationToken.None));
    }

    // Worked out by hand from cast_channel.proto.
    [Fact]
    public void AMessageIsWrittenAsTheProtocolSays() => Assert.Equal(
        [
            0, 0, 0, 17,
            0x08, 0x00,
            0x12, 1, (byte)'a',
            0x1A, 1, (byte)'b',
            0x22, 1, (byte)'c',
            0x28, 0x00,
            0x32, 2, (byte)'{', (byte)'}',
        ], new CastEnvelope("a", "b", "c", "{}").Write());

    [Theory]
    [InlineData("12FF01")]
    [InlineData("0A")]
    [InlineData("0D00000000")]
    public void ABrokenMessageIsRefused(string hex) =>
        Assert.Throws<InvalidDataException>(() => CastEnvelope.Parse(Convert.FromHexString(hex)));

    [Fact]
    public async Task AnImpossibleLengthIsntWaitedFor() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => CastEnvelope.ReadAsync(new MemoryStream([0x7F, 0, 0, 0]), CancellationToken.None));

    [Theory]
    [InlineData("Nest Mini", "199172", 8009, SpeakerKind.Speaker)]
    [InlineData("Google Nest Hub", "231941", 8009, SpeakerKind.Display)]
    [InlineData("Chromecast", "465413", 8009, SpeakerKind.Television)]
    [InlineData("Google Cast Group", "199204", 8009, SpeakerKind.Group)]
    [InlineData("Google Cast Group", "", 32145, SpeakerKind.Group)]
    public void AnAnnouncementSaysWhatItIs(string model, string can, int port, SpeakerKind kind)
    {
        var read = Speaker.Read(new Dictionary<string, string> { ["id"] = "AB-12", ["fn"] = " Kitchen ", ["md"] = model, ["ca"] = can }, "192.0.2.5", port);

        Assert.Equal(new Speaker("ab12", "Kitchen", kind, "192.0.2.5", port), read);
    }

    [Fact]
    public void OneThatDoesntSayWhoItIsIsPassedOver() =>
        Assert.Null(Speaker.Read(new Dictionary<string, string> { ["md"] = "Nest Mini" }, "192.0.2.5", 8009));

    [Fact]
    public void AStatusFillsItsGapsFromTheLast()
    {
        var now = DateTimeOffset.UnixEpoch;
        var first = CastStatus.Read(Said("""{"mediaSessionId":3,"playerState":"PLAYING","currentTime":10,"media":{"contentId":"a","duration":200}}"""), CastStatus.Nothing, now)!;
        var second = CastStatus.Read(Said("""{"mediaSessionId":3,"playerState":"PAUSED","currentTime":14}"""), first, now.AddSeconds(4))!;

        Assert.Equal(("a", CastState.Paused, 14, 200), (second.Address!, second.State, second.Position.TotalSeconds, second.Duration!.Value.TotalSeconds));
        var other = CastStatus.Read(Said("""{"mediaSessionId":4,"playerState":"BUFFERING"}"""), second, now)!;
        Assert.Null(other.Address);
        Assert.Equal(TimeSpan.Zero, other.Position);
        Assert.Null(CastStatus.Read(new JsonObject { ["status"] = new JsonArray() }, second, now));
    }

    private static JsonObject Said(string status) => new() { ["status"] = new JsonArray(JsonNode.Parse(status)) };
}
