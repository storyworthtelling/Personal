using System.Text;
using System.Text.Json;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The sources contract (P14 C2, W-6.1.2): Wave asks where one owned track or one episode is fetched from, and Score answers
/// on the same path, as strictly as the library's codec. A file is a Drive file id's shape only, so a streaming service's
/// key cannot ride in its place; an address is an absolute web address. Invented ids and addresses throughout.
/// </summary>
public class SourceCodecTests
{
    // Invented: a Drive file id's shape, and an address on example.com.
    private const string File = "1AbCdEfGhIjKlMnOp-file_42";
    private const string Address = "https://feeds.example.com/the-long-field/episode-42.mp3";

    public static readonly Dictionary<string, SourceMessage> Messages = new(StringComparer.Ordinal)
    {
        ["track ask"] = new SourceAsk(FieldNotes),
        ["episode ask"] = new SourceAsk(Episode42),
        ["whole file"] = new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero),
        ["hidden track"] = new TrackSource(LowTide, File, TimeSpan.FromSeconds(301), TimeSpan.FromSeconds(95)),
        ["episode"] = new EpisodeSource(Episode42, Address),
        ["through the phone"] = new NoSource(HarborLights, SourceRefusal.Phone),
        ["unknown"] = new NoSource(Bread, SourceRefusal.Unknown),
    };

    public static IEnumerable<object[]> Names() => Messages.Keys.Select(name => new object[] { name });

    private static ContractRead<SourceMessage> Decode(string json) =>
        SourceCodec.Decode(WatchIdentity.WaveSourcePath, Encoding.UTF8.GetBytes(json));

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryMessageRoundTrips(string name)
    {
        var message = Messages[name];

        var read = SourceCodec.Decode(message.Path, SourceCodec.Encode(message));

        Assert.True(read.Accepted, name);
        Assert.Equal(SourceCodec.Version, read.Version);
        Assert.Equal(message, read.Message);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryMessageTravelsOnTheSourcePath(string name)
    {
        Assert.Equal(WatchIdentity.WaveSourcePath, Messages[name].Path);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void NoOtherPathReadsASource(string name)
    {
        var bytes = SourceCodec.Encode(Messages[name]);

        Assert.All(WatchIdentity.WavePaths.Append(WatchIdentity.GoogleKeysPath), path =>
            Assert.Equal(ContractRefusal.Unreadable, SourceCodec.Decode(path, bytes).Refusal));
    }

    [Theory]
    [InlineData("whole file")]
    [InlineData("hidden track")]
    [InlineData("episode")]
    [InlineData("through the phone")]
    public void TheLibrarysCodecReadsNoSource(string name)
    {
        // Apart from the pages: an answer sent on a Wave path is not one of its messages. (An ask has an art ask's shape,
        // which is why each is read only for the path it came on.)
        var bytes = SourceCodec.Encode(Messages[name]);

        Assert.All(WatchIdentity.WavePaths, path => Assert.False(WaveCodec.Decode(path, bytes).Accepted));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void AnUnknownFieldRefusesTheMessage(string name)
    {
        var json = Encoding.UTF8.GetString(SourceCodec.Encode(Messages[name]));

        Assert.Equal(ContractRefusal.Unreadable, Decode(json.Insert(1, "\"service\":\"x\",")).Refusal);
    }

    [Fact]
    public void ANewerVersionIsRefusedFirst()
    {
        var read = Decode("""{"v":2,"kind":"anything","whatever":true}""");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
    }

    [Fact]
    public void TheWireWordsAreFrozen()
    {
        Assert.Equal("""{"v":1,"kind":"ask","id":"t0123456789abcdef"}""", Encoding.UTF8.GetString(SourceCodec.Encode(Messages["track ask"])));
        Assert.Equal(
            """{"v":1,"kind":"track","id":"t1111111111111111","file":"1AbCdEfGhIjKlMnOp-file_42","start":301000,"length":95000}""",
            Encoding.UTF8.GetString(SourceCodec.Encode(Messages["hidden track"])));
        Assert.Equal(
            """{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"https://feeds.example.com/the-long-field/episode-42.mp3"}""",
            Encoding.UTF8.GetString(SourceCodec.Encode(Messages["episode"])));
        Assert.Equal("""{"v":1,"kind":"none","id":"t2222222222222222","why":"phone"}""", Encoding.UTF8.GetString(SourceCodec.Encode(Messages["through the phone"])));
        Assert.Equal("unknown", SourceCodec.Word(SourceRefusal.Unknown));
    }

    [Theory]
    [InlineData("""{"v":1,"kind":"ask","id":"l0123456789abcdef"}""")]
    [InlineData("""{"v":1,"kind":"ask","id":"s0123456789abcdef"}""")]
    [InlineData("""{"v":1,"kind":"ask"}""")]
    [InlineData("""{"v":1,"kind":"track","id":"p0123456789abcdef","file":"abc","start":0,"length":0}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"tidal:track:123","start":0,"length":0}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"","start":0,"length":0}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"a b","start":0,"length":0}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"abc","start":-1,"length":0}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"abc","start":0,"length":86400001}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"abc","start":86400000,"length":1}""")]
    [InlineData("""{"v":1,"kind":"track","id":"t0123456789abcdef","file":"abc","start":0}""")]
    [InlineData("""{"v":1,"kind":"episode","id":"t0123456789abcdef","address":"https://example.com/a.mp3"}""")]
    [InlineData("""{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"/a.mp3"}""")]
    [InlineData("""{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"ftp://example.com/a.mp3"}""")]
    [InlineData("""{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"file:///sdcard/a.mp3"}""")]
    [InlineData("""{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"https://example.com/a b.mp3"}""")]
    [InlineData("""{"v":1,"kind":"none","id":"t0123456789abcdef","why":"later"}""")]
    [InlineData("""{"v":1,"kind":"none","id":"t0123456789abcdef"}""")]
    [InlineData("""{"v":1,"kind":"none","id":"t0123456789abcdef","why":"phone","why":"phone"}""")]
    [InlineData("""{"v":1,"kind":"source","id":"t0123456789abcdef"}""")]
    [InlineData("""{"v":"1","kind":"ask","id":"t0123456789abcdef"}""")]
    [InlineData("""[1]""")]
    [InlineData("""not json""")]
    public void AMalformedMessageIsUnreadable(string json)
    {
        Assert.Equal(ContractRefusal.Unreadable, Decode(json).Refusal);
    }

    [Fact]
    public void NothingIsUnreadable()
    {
        Assert.Equal(ContractRefusal.Unreadable, SourceCodec.Decode(WatchIdentity.WaveSourcePath, null).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, SourceCodec.Decode(WatchIdentity.WaveSourcePath, []).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, SourceCodec.Decode(null, SourceCodec.Encode(Messages["track ask"])).Refusal);
    }

    [Fact]
    public void TooLargeIsUnreadable()
    {
        var address = "https://feeds.example.com/" + new string('a', SourceCodec.MaxBytes);

        Assert.Equal(ContractRefusal.Unreadable, Decode($$"""{"v":1,"kind":"episode","id":"p0123456789abcdef","address":"{{address}}"}""").Refusal);
    }

    [Fact]
    public void TheLongestFitsTheBudget()
    {
        var file = new string('a', SourceCodec.FileLength);
        var address = "https://feeds.example.com/" + new string('a', SourceCodec.AddressLength - "https://feeds.example.com/".Length);

        Assert.True(SourceCodec.IsFile(file));
        Assert.False(SourceCodec.IsFile(file + "a"));
        Assert.True(SourceCodec.IsAddress(address));
        Assert.False(SourceCodec.IsAddress(address + "a"));
        Assert.InRange(SourceCodec.Encode(new TrackSource(FieldNotes, file, WaveLimits.Length, TimeSpan.Zero)).Length, 1, SourceCodec.MaxBytes);
        Assert.InRange(SourceCodec.Encode(new EpisodeSource(Episode42, address)).Length, 1, SourceCodec.MaxBytes);
    }

    [Theory]
    [InlineData("1AbCdEfGhIjKlMnOp-file_42", true)]
    [InlineData("tidal:track:123456", false)]
    [InlineData("drive://1AbCdEfGh", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("a/b", false)]
    public void AFileIsADriveIdsShapeAlone(string? file, bool expected)
    {
        Assert.Equal(expected, SourceCodec.IsFile(file));
    }

    [Theory]
    [InlineData("https://feeds.example.com/a.mp3", true)]
    [InlineData("http://feeds.example.com/a.mp3?token=1", true)]
    [InlineData("HTTPS://feeds.example.com/a.mp3", true)]
    [InlineData("content://media/a.mp3", false)]
    [InlineData("tidal:track:1", false)]
    [InlineData("https://example.com/a\nb", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnAddressIsAWebAddressAlone(string? address, bool expected)
    {
        Assert.Equal(expected, SourceCodec.IsAddress(address));
    }

    [Fact]
    public void ASourceNeverSaysWhereItLivesAsText()
    {
        // A source interpolated by accident writes nothing of where the item lives.
        Assert.DoesNotContain(File, Messages["whole file"].ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", Messages["episode"].ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(File, $"{Messages["hidden track"]}", StringComparison.Ordinal);
    }

    [Fact]
    public void ANumberIsWholeMilliseconds()
    {
        using var json = JsonDocument.Parse(SourceCodec.Encode(new TrackSource(FieldNotes, File, TimeSpan.FromMilliseconds(1500.7), TimeSpan.FromSeconds(1))));

        Assert.Equal(1500, json.RootElement.GetProperty("start").GetInt64());
        Assert.Equal(1000, json.RootElement.GetProperty("length").GetInt64());
    }
}
