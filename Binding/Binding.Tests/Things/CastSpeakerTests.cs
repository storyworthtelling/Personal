using System.Net;
using System.Net.Sockets;
using Binding.Domain.Things;
using Binding.Infrastructure.Things;
using Storyworthtelling.Cast;
using Storyworthtelling.Things;

namespace Binding.Tests.Things;

public sealed class CastSpeakerTests
{
    private static readonly Speaker Mini = new("a1", "Kitchen speaker", SpeakerKind.Speaker, "192.0.2.9", Speaker.SinglePort);

    [Fact]
    public async Task ASpeakerIsFoundOnceUnderGooglesNameAndAGroupIsNot()
    {
        var roads = new WifiRoads(_ => null, (heard, _, _) =>
        {
            heard(Mini);
            heard(Mini);
            heard(Mini with { Id = "b2", Name = "Downstairs", Kind = SpeakerKind.Group, Port = 32000 });
            heard(Mini with { Id = "c3", Name = "Hall screen", Kind = SpeakerKind.Display });
            return Task.CompletedTask;
        });
        var found = new List<FoundThing>();
        await roads.FindAsync(one => { lock (found) { found.Add(one); } }, TimeSpan.FromMilliseconds(50), CancellationToken.None);

        var ours = found.Where(one => one.Road == ThingRoad.Cast).ToList();
        Assert.Equal(["Kitchen speaker", "Hall screen"], ours.Select(one => one.Name));
        Assert.Equal([ThingKind.Speaker, ThingKind.Display], ours.Select(one => one.Kind));

        var thing = Assert.Single(ThingBook.Empty.Found(ours[0]).Entries).Thing;
        Assert.IsType<CastSpeaker>(roads.Open(thing));
        Assert.False(thing.Switches);
    }

    [Fact]
    public async Task OneThatIsGoneIsSilentAndLeavingThePageIsNotASilence()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var gone = new CastSpeaker(Mini with { Host = "127.0.0.1", Port = port });

        Assert.Equal(ThingOutcome.Silent, (await gone.ReadAsync(CancellationToken.None)).Outcome);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gone.ReadAsync(new CancellationToken(canceled: true)));
    }
}
