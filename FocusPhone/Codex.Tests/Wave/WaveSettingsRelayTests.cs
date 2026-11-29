using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// The phone's playback settings on the wrist (A18, P14 C2): the default speed and skip-silence, each show set apart from
/// the default, and the equalizer curve in force, all within the wire's limits.
/// </summary>
public class WaveSettingsRelayTests
{
    private static PlaybackSettingsSnapshot Snapshot() =>
        new(new PlaybackSettings(1.2f, true), new Dictionary<string, PlaybackSettings>
        {
            [LongFieldFeed] = new(1.5f, false),
            [KitchenFeed] = new(1.2f, true),
        });

    [Fact]
    public void TheDefaultAndEachShowSetApartCross()
    {
        var settings = WaveSettingsRelay.From(Snapshot(), new EqualizerSettings(true, [300, 0, -150, 0, 450]));

        Assert.Equal((1200, true), (settings.Rate, settings.SkipSilence));
        Assert.Equal([new ShowSettings(WaveIds.Show(LongFieldFeed), 1500, false)], settings.Shows);
        Assert.True(settings.Equalizer);
        Assert.Equal([300, 0, -150, 0, 450], settings.Bands);
    }

    [Fact]
    public void NoCurveIsTheEqualizerOff()
    {
        var settings = WaveSettingsRelay.From(PlaybackSettingsSnapshot.Empty(), null);

        Assert.Equal((1000, false, false), (settings.Rate, settings.SkipSilence, settings.Equalizer));
        Assert.Empty(settings.Shows);
        Assert.Empty(settings.Bands);
    }

    [Theory]
    [InlineData(1.2f, 1200)]
    [InlineData(1.1f, 1100)]
    [InlineData(0.1f, 500)]
    [InlineData(9f, 3000)]
    public void ASpeedIsThousandthsWithinTheWire(float speed, int rate)
    {
        Assert.Equal(rate, WaveSettingsRelay.Rate(speed));
    }

    [Fact]
    public void BandsAreHeldToTheWire()
    {
        short[] gains = [.. Enumerable.Range(0, 20).Select(n => (short)(n % 2 == 0 ? 3500 : -3500))];

        var settings = WaveSettingsRelay.From(PlaybackSettingsSnapshot.Empty(), new EqualizerSettings(true, gains));

        Assert.Equal(WaveLimits.Bands, settings.Bands.Count);
        Assert.All(settings.Bands, band => Assert.InRange(band, -WaveLimits.BandGain, WaveLimits.BandGain));
    }

    [Fact]
    public void AtMostTheWiresShowsCrossInTheirFeedsOrder()
    {
        var perFeed = Enumerable.Range(0, 250).ToDictionary(n => $"https://feeds.example.com/show-{n:D3}.xml", feed => new PlaybackSettings(2.0f));

        var settings = WaveSettingsRelay.From(new PlaybackSettingsSnapshot(new PlaybackSettings(), perFeed), null);

        Assert.Equal(WaveLimits.Shows, settings.Shows.Count);
        Assert.Equal(WaveIds.Show("https://feeds.example.com/show-000.xml"), settings.Shows[0].Show);
    }

    [Fact]
    public void TheSettingsReadBackOnTheWire()
    {
        var settings = WaveSettingsRelay.From(Snapshot(), new EqualizerSettings(false, [100, -100]));

        Assert.True(WaveCodec.Decode(WatchIdentity.WaveSettingsPath, WaveCodec.Encode(settings)).Accepted);
    }
}
