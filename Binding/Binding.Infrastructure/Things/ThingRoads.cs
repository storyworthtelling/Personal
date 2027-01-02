using System.Net;
using System.Net.Sockets;
using Binding.Domain.Things;
using Storyworthtelling.Things;

namespace Binding.Infrastructure.Things;

/// <summary>The ways to the house's things: finding them, and opening one to ask it.</summary>
public interface IThingRoads
{
    /// <summary>Null for a thing Binding can't ask yet.</summary>
    IThing? Open(HouseThing thing);

    Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel);
}

/// <summary>
/// The house's own Wi-Fi. WiZ is asked and switched; Smart Life's things are heard, and can't be asked until Binding has each
/// one's key.
/// </summary>
public sealed class WifiRoads(Action<string>? warn = null) : IThingRoads
{
    public IThing? Open(HouseThing thing) =>
        thing.Road == ThingRoad.Wiz && IPAddress.TryParse(thing.Host, out var address)
            ? new WizLight(new IPEndPoint(address, WizLight.Port))
            : null;

    public Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel) => Task.WhenAll(
        LookAsync(ThingRoad.Wiz, WizFinder.FindAsync(found, time, cancel)),
        LookAsync(ThingRoad.Tuya, TuyaFinder.FindAsync(found, time, cancel)));

    // One maker's way being shut (another app holding its port, say) leaves the others looking.
    private async Task LookAsync(ThingRoad road, Task looking)
    {
        try
        {
            await looking;
        }
        catch (SocketException shut)
        {
            warn?.Invoke($"FIND {road} stopped: {shut.SocketErrorCode}");
        }
    }
}
