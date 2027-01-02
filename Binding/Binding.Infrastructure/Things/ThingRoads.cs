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
/// The house's own Wi-Fi. WiZ answers anyone in the house; Smart Life's things answer whoever holds their key, and one without is
/// heard and no more.
/// </summary>
public sealed class WifiRoads(Func<string, TuyaKey?> keys, Action<string>? warn = null) : IThingRoads
{
    public IThing? Open(HouseThing thing) => !IPAddress.TryParse(thing.Host, out var address) ? null : thing.Road switch
    {
        ThingRoad.Wiz => new WizLight(new IPEndPoint(address, WizLight.Port)),
        ThingRoad.Tuya when TuyaThing.Speaks(thing.Version) && keys(thing.Id) is { } key =>
            new TuyaThing(new IPEndPoint(address, TuyaThing.Port), thing.Id, key.Key, thing.Version, key.Kind),
        _ => null,
    };

    public Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel) => Task.WhenAll(
        LookAsync(ThingRoad.Wiz, WizFinder.FindAsync(found, time, cancel)),
        LookAsync(ThingRoad.Tuya, TuyaFinder.FindAsync(heard => found(Known(heard)), time, cancel)));

    /// <summary>A Smart Life thing says only its number; what it is and what it's called come with its key.</summary>
    internal FoundThing Known(FoundThing heard) =>
        TuyaThing.Speaks(heard.Version) && keys(heard.Id) is { } key ? heard with { Kind = key.Kind, Name = key.Name } : heard;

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
