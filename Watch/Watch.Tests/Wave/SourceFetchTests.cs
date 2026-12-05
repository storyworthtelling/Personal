using Watch.Domain.Keys;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using Watch.Tests.Keys;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Streaming on the watch (W-6.1.2, A17, A83): an owned track from Drive's media address with the read-only token as a bearer
/// header, a hidden-track part clipped to its range, an episode from its own address with no token; the player names each item
/// by an address of Wave's own, never where it lives; a refused token is let go and the fetch tried once more.
/// </summary>
public class SourceFetchTests
{
    // Invented: a Drive file id's shape, and an address on example.com.
    private const string File = "1AbCdEfGhIjKlMnOp-file_42";
    private const string Address = "https://feeds.example.com/the-long-field/episode-42.mp3";

    [Fact]
    public void AnOwnedTrackIsDrivesMediaWithTheToken()
    {
        var request = SourceFetch.For(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero));

        Assert.Equal(new SourceRequest($"https://www.googleapis.com/drive/v3/files/{File}?alt=media", true, TimeSpan.Zero, TimeSpan.Zero), request);
    }

    [Fact]
    public void ScoresOwnAddressIsTheOne()
    {
        // The same media address Score's DriveMediaResolver and DriveSeekableStream fetch.
        Assert.Equal("https://www.googleapis.com/drive/v3/files/{0}?alt=media", SourceFetch.DriveMedia);
    }

    [Fact]
    public void AHiddenTrackIsClippedToItsPart()
    {
        var request = SourceFetch.For(new TrackSource(LowTide, File, TimeSpan.FromSeconds(301), TimeSpan.FromSeconds(95)));

        Assert.Equal(TimeSpan.FromSeconds(301), request!.Start);
        Assert.Equal(TimeSpan.FromSeconds(95), request.Length);
    }

    [Fact]
    public void AnEpisodeIsItsAddressWithNoToken()
    {
        Assert.Equal(new SourceRequest(Address, false, TimeSpan.Zero, TimeSpan.Zero), SourceFetch.For(new EpisodeSource(Episode42, Address)));
    }

    [Fact]
    public void ARefusalIsNoRequest()
    {
        Assert.Null(SourceFetch.For(new NoSource(HarborLights, SourceRefusal.Phone)));
        Assert.Null(SourceFetch.For(new NoSource(Bread, SourceRefusal.Unknown)));
        Assert.Null(SourceFetch.For(null));
        Assert.Null(SourceFetch.For(new SourceAsk(FieldNotes)));
    }

    [Fact]
    public void ARequestNeverSaysWhereItGoesAsText()
    {
        var request = SourceFetch.For(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero))!;

        Assert.DoesNotContain(File, request.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("googleapis", $"{request}", StringComparison.Ordinal);
    }

    // ---- the player's own address ----

    [Theory]
    [InlineData(FieldNotes)]
    [InlineData(Episode42)]
    public void AnItemsAddressNamesItAlone(string id)
    {
        var address = SourceFetch.ItemAddress(id);

        Assert.Equal($"wave://{id}", address);
        Assert.Equal(id, SourceFetch.IdOf(address));
        Assert.Equal("wave", SourceFetch.Scheme);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://www.googleapis.com/drive/v3/files/x?alt=media")]
    [InlineData("wave://")]
    [InlineData("wave://l0123456789abcdef")]
    [InlineData("wave://t0123456789abcdef/more")]
    [InlineData("drive://t0123456789abcdef")]
    [InlineData("wave://T0123456789ABCDEF")]
    public void AnythingElseNamesNothing(string? address)
    {
        Assert.Null(SourceFetch.IdOf(address));
    }

    [Fact]
    public void OnlyAnItemHasAnAddress()
    {
        Assert.Throws<ArgumentException>(() => SourceFetch.ItemAddress("l0123456789abcdef"));
        Assert.Throws<ArgumentException>(() => SourceFetch.ItemAddress(File));
    }

    // ---- turned away ----

    [Theory]
    [InlineData(401, SourceTrouble.Refused)]
    [InlineData(403, SourceTrouble.Gone)]
    [InlineData(404, SourceTrouble.Gone)]
    [InlineData(410, SourceTrouble.Gone)]
    [InlineData(500, SourceTrouble.Failed)]
    [InlineData(429, SourceTrouble.Failed)]
    [InlineData(0, SourceTrouble.Failed)]
    public void ATurningAwayIsRead(int status, SourceTrouble trouble) => Assert.Equal(trouble, SourceFetch.TroubleOf(status));

    [Fact]
    public void ARefusedTokenIsTriedOnceMore()
    {
        Assert.True(SourceFetch.Again(SourceTrouble.Refused, already: false));
        Assert.False(SourceFetch.Again(SourceTrouble.Refused, already: true));
        Assert.False(SourceFetch.Again(SourceTrouble.Gone, already: false));
        Assert.False(SourceFetch.Again(SourceTrouble.Failed, already: false));
    }
}

/// <summary>
/// Whether the watch plays an item itself (W-6.1.2, A62, A83): with where to fetch it and, for an owned track, a token; else
/// the near phone plays it; else one plain sentence.
/// </summary>
public class WristStartTests
{
    private const string File = "1AbCdEfGhIjKlMnOp-file_42";
    private const string Address = "https://feeds.example.com/the-long-field/episode-42.mp3";

    private static readonly TrackSource Track = new(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero);
    private static readonly EpisodeSource Show = new(Episode42, Address);
    private static readonly WatchTokenAnswer Token = new(KeyFixtures.Token, TokenFrom.Watch, TokenTrouble.None);

    private static WatchTokenAnswer NoToken(TokenTrouble trouble) => new(null, TokenFrom.None, trouble);

    [Fact]
    public void AnOwnedTrackWithATokenPlaysHere() =>
        Assert.Equal(new StartDecision(StartStep.Play, null), WristStart.Decide(Track, Token, phoneNear: false, phoneReachable: false));

    [Fact]
    public void ThePhonesHandedTokenPlaysToo() =>
        Assert.Equal(StartStep.Play, WristStart.Decide(Track, new WatchTokenAnswer(KeyFixtures.Token, TokenFrom.Phone, TokenTrouble.ConsentOnWatch), true, true).Step);

    [Fact]
    public void AnEpisodeNeedsNoToken()
    {
        Assert.False(WristStart.NeedsToken(Show));
        Assert.True(WristStart.NeedsToken(Track));
        Assert.Equal(StartStep.Play, WristStart.Decide(Show, NoToken(TokenTrouble.NoPhone), false, false).Step);
        Assert.Equal(StartStep.Play, WristStart.Decide(Show, null, false, false).Step);
    }

    [Fact]
    public void WithNoTokenTheNearPhonePlaysIt() =>
        Assert.Equal(new StartDecision(StartStep.OnPhone, null), WristStart.Decide(Track, NoToken(TokenTrouble.NoAccountOnWatch), phoneNear: true, phoneReachable: true));

    [Theory]
    [InlineData(TokenTrouble.ConsentOnWatch)]
    [InlineData(TokenTrouble.NoAccountOnWatch)]
    [InlineData(TokenTrouble.NoPhone)]
    [InlineData(TokenTrouble.Unreachable)]
    public void WithNoTokenAndNoPhoneItSaysWhyPlainly(TokenTrouble trouble)
    {
        var decision = WristStart.Decide(Track, NoToken(trouble), phoneNear: false, phoneReachable: false);

        Assert.Equal(new StartDecision(StartStep.Say, WaveWords.For(trouble)), decision);
    }

    [Fact]
    public void NoTokenAnswerAtAllIsUnreachable() =>
        Assert.Equal(WaveWords.For(TokenTrouble.Unreachable), WristStart.Decide(Track, null, false, false).Sentence);

    [Fact]
    public void AStreamedTrackPlaysOnTheNearPhone() =>
        Assert.Equal(StartStep.OnPhone, WristStart.Decide(new NoSource(HarborLights, SourceRefusal.Phone), Token, true, true).Step);

    [Fact]
    public void AStreamedTrackWithThePhoneAwayNeedsIt() =>
        Assert.Equal(new StartDecision(StartStep.Say, WaveWords.NeedsPhone), WristStart.Decide(new NoSource(HarborLights, SourceRefusal.Phone), Token, false, false));

    [Fact]
    public void AnUnknownItemCantPlay() =>
        Assert.Equal(new StartDecision(StartStep.Say, WaveWords.CantPlay), WristStart.Decide(new NoSource(Bread, SourceRefusal.Unknown), Token, true, true));

    [Fact]
    public void NowhereToFetchFromAndThePhoneNearPlaysThere() =>
        Assert.Equal(StartStep.OnPhone, WristStart.Decide(null, Token, true, true).Step);

    [Fact]
    public void NowhereToFetchFromAndNoPhoneNeedsIt() =>
        Assert.Equal(new StartDecision(StartStep.Say, WaveWords.NeedsPhone), WristStart.Decide(null, Token, false, false));

    [Fact]
    public void APhoneNearButUnreachableCantTakeIt() =>
        Assert.Equal(StartStep.Say, WristStart.Decide(Track, NoToken(TokenTrouble.NoPhone), phoneNear: true, phoneReachable: false).Step);
}
