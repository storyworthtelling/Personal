using System.Reflection;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// What the watch keeps of the sources Score hands it (P14 C2): memory only, for the session, one queue's worth at most, the
/// least recently asked for let go first; a refusal is not held; nothing hands a source out as text to write down.
/// </summary>
public class HeldSourcesTests
{
    private const string File = "1AbCdEfGhIjKlMnOp-file_42";

    private static string Track(int n) => "t" + n.ToString("x16");

    [Fact]
    public void ASourceIsHeldByItsId()
    {
        var held = new HeldSources();
        var track = new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero);
        var episode = new EpisodeSource(Episode42, "https://feeds.example.com/a.mp3");

        held.Hold(track);
        held.Hold(episode);

        Assert.Equal(track, held.For(FieldNotes));
        Assert.Equal(episode, held.For(Episode42));
        Assert.Null(held.For(LowTide));
        Assert.Equal(2, held.Count);
    }

    [Fact]
    public void ARefusalIsNotHeld()
    {
        var held = new HeldSources();

        held.Hold(new NoSource(HarborLights, SourceRefusal.Phone));
        held.Hold(new SourceAsk(FieldNotes));

        Assert.Equal(0, held.Count);
        Assert.Null(held.For(HarborLights));
    }

    [Fact]
    public void ANewerAnswerReplacesTheOld()
    {
        var held = new HeldSources();
        held.Hold(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero));

        held.Hold(new TrackSource(FieldNotes, "2NewFileId", TimeSpan.Zero, TimeSpan.Zero));

        Assert.Equal("2NewFileId", Assert.IsType<TrackSource>(held.For(FieldNotes)).File);
        Assert.Equal(1, held.Count);
    }

    [Fact]
    public void ARefusalLetsTheOldOneGo()
    {
        // The phone says it no longer has it: the watch stops fetching it.
        var held = new HeldSources();
        held.Hold(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero));

        held.Hold(new NoSource(FieldNotes, SourceRefusal.Unknown));

        Assert.Null(held.For(FieldNotes));
    }

    [Fact]
    public void OneCanBeForgotten()
    {
        var held = new HeldSources();
        held.Hold(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero));

        held.Forget(FieldNotes);

        Assert.Null(held.For(FieldNotes));
        Assert.Equal(0, held.Count);
    }

    [Fact]
    public void AtMostOneQueuesWorthIsHeld()
    {
        var held = new HeldSources();
        for (var n = 0; n < HeldSources.Most + 10; n++)
        {
            held.Hold(new TrackSource(Track(n), File, TimeSpan.Zero, TimeSpan.Zero));
        }

        Assert.Equal(WaveLimits.QueueItems, HeldSources.Most);
        Assert.Equal(HeldSources.Most, held.Count);
        Assert.Null(held.For(Track(0)));
        Assert.NotNull(held.For(Track(HeldSources.Most + 9)));
    }

    [Fact]
    public void TheOneLeastRecentlyAskedForGoesFirst()
    {
        var held = new HeldSources();
        for (var n = 0; n < HeldSources.Most; n++)
        {
            held.Hold(new TrackSource(Track(n), File, TimeSpan.Zero, TimeSpan.Zero));
        }

        Assert.NotNull(held.For(Track(0)));
        held.Hold(new TrackSource(Track(HeldSources.Most), File, TimeSpan.Zero, TimeSpan.Zero));

        Assert.NotNull(held.For(Track(0)));
        Assert.Null(held.For(Track(1)));
    }

    [Fact]
    public void TheSourcesKeepNothingButMemory()
    {
        // No member hands a source out as text, bytes or a stream to write down, and the hold says nothing of what it holds.
        var type = typeof(HeldSources);
        var handing = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.ReturnType == typeof(string) || method.ReturnType == typeof(byte[]) || typeof(Stream).IsAssignableFrom(method.ReturnType))
            .Where(method => method.Name != nameof(ToString))
            .ToList();
        Assert.Empty(handing);

        var held = new HeldSources();
        held.Hold(new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero));
        Assert.DoesNotContain(File, held.ToString(), StringComparison.Ordinal);
    }
}
