namespace Hardcover.Domain.Policy;

/// <summary>What the phone can see right now about Wi-Fi and its own hotspot.</summary>
/// <param name="WifiOn">The Wi-Fi switch is on.</param>
/// <param name="WifiConnected">The phone is connected to a Wi-Fi network (only saved ones are ever joined).</param>
/// <param name="HotspotRunning">The phone is hosting a hotspot (starting or running).</param>
/// <param name="Sight">Whether a saved (trusted) network is in range, from the phone's own Wi-Fi scan.</param>
public readonly record struct HotspotFacts(bool WifiOn, bool WifiConnected, bool HotspotRunning, SavedNetworkSight Sight);

/// <summary>
/// What the latest scan says about the owner's saved networks. <see cref="Unknown"/> is any look that could not
/// be trusted (no location permission, location off, no scan yet): an empty scan result cannot be told apart
/// from a refused one, so it never frees the hotspot.
/// </summary>
public enum SavedNetworkSight
{
    Unknown,
    None,
    Seen,
}

/// <summary>
/// The hotspot gate's memory between looks. <see cref="Open"/> is the verdict; the two times are what the
/// decision needs remembered, since a single look cannot say how long the phone has been searching.
/// </summary>
public sealed record HotspotState(bool Open, DateTimeOffset? UnconnectedSince, DateTimeOffset? ClosingSince)
{
    public static readonly HotspotState Closed = new(false, null, null);
}

/// <summary>
/// The owner's rule (Dec 2026): the hotspot may be used only while the Wi-Fi switch is on and the phone is
/// finding no safe network to join. A saved network in range joins by itself within seconds of Wi-Fi coming
/// on, so the hotspot opens only when the phone is also connected to nothing and a scan sees none of the saved
/// networks in range. A look that cannot be trusted counts as "might be one in range" and keeps it closed.
///
/// Pure and clock-free: the head passes the time in. <see cref="Observe"/> is called on every change the head
/// hears of and on every policy pass; it is idempotent for one instant.
/// </summary>
public static class HotspotGate
{
    /// <summary>
    /// How long Wi-Fi must have been on and connected to nothing before the hotspot opens, so a phone that
    /// has only just switched Wi-Fi on (or walked into range of home) gets to join its saved network first.
    /// Switching Wi-Fi off and on again restarts it.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How long an open gate holds after its reason has gone. Starting a hotspot can switch the Wi-Fi client off
    /// in the same moment the hotspot's own state is announced, and the restriction would stop the hotspot it was
    /// meant to allow; the grace covers the order the two arrive in.
    /// </summary>
    public static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(20);

    public static HotspotState Observe(HotspotState previous, HotspotFacts facts, DateTimeOffset now)
    {
        var looking = facts.WifiOn && !facts.WifiConnected && facts.Sight == SavedNetworkSight.None;
        DateTimeOffset? unconnectedSince = looking ? previous.UnconnectedSince ?? now : null;
        var settled = unconnectedSince is { } since && now - since >= SettleTime;

        // A running hotspot is never cut off by what happens to Wi-Fi afterwards (it often switches the client
        // off); the gate is looked at again once the hotspot has stopped.
        if (facts.HotspotRunning || settled)
        {
            return new HotspotState(true, unconnectedSince, null);
        }

        if (!previous.Open)
        {
            return new HotspotState(false, unconnectedSince, null);
        }

        var closingSince = previous.ClosingSince ?? now;
        return now - closingSince >= CloseGrace
            ? new HotspotState(false, unconnectedSince, null)
            : new HotspotState(true, unconnectedSince, closingSince);
    }

    /// <summary>When the head should look again for nothing but the passing of time to change the answer; null when
    /// only a change in Wi-Fi or the hotspot can.</summary>
    public static DateTimeOffset? NextCheck(HotspotState state)
    {
        if (state.Open)
        {
            return state.ClosingSince is { } closing ? closing + CloseGrace : null;
        }

        return state.UnconnectedSince is { } since ? since + SettleTime : null;
    }

    /// <summary>
    /// The line under the hotspot row in Settings: why it is unavailable, or null while it is available (a thing
    /// that needs no work is not mentioned).
    /// </summary>
    public static string? Words(HotspotState state, HotspotFacts facts)
    {
        if (state.Open)
        {
            return null;
        }

        if (!facts.WifiOn)
        {
            return "Turn Wi-Fi on first. The hotspot opens when it can’t find a saved network.";
        }

        if (facts.WifiConnected)
        {
            return "Off while Wi-Fi is connected.";
        }

        return facts.Sight switch
        {
            SavedNetworkSight.Seen => "Off while a saved network is in range.",
            SavedNetworkSight.Unknown => "Off because Flyleaf can’t check for saved networks right now.",
            _ => "Looking for a saved network. The hotspot opens if none turns up.",
        };
    }
}
