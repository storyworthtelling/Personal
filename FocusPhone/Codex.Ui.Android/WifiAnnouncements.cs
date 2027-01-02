using Android.Content;
using Android.Net.Nsd;

namespace Codex.Ui;

/// <summary>
/// Listens on the Wi-Fi for things of one kind announcing themselves, until it is stopped. Android does the listening, so this needs
/// no permission. What it finds is told on the main thread: what the thing says about itself, its address and its port.
/// </summary>
public sealed class WifiAnnouncements : Java.Lang.Object, NsdManager.IDiscoveryListener
{
    private readonly NsdManager network;
    private readonly Java.Util.Concurrent.IExecutor main;
    private readonly Action<IReadOnlyDictionary<string, string>, string, int> found;
    private readonly List<Answer> asked = [];
    private readonly Action<string> trouble;
    private volatile bool stopped;

    /// <param name="service">The kind, as the network names it: <c>_googlecast._tcp</c>.</param>
    /// <param name="trouble">Told Android's own word for it when the listening can't start.</param>
    public WifiAnnouncements(
        Context context, string service, Action<IReadOnlyDictionary<string, string>, string, int> found, Action<string> trouble)
    {
        this.found = found;
        this.trouble = trouble;
        network = (NsdManager)context.GetSystemService(Context.NsdService)!;
        main = context.MainExecutor!;
        network.DiscoverServices(service, NsdProtocol.DnsSd, this);
    }

    public void Stop()
    {
        if (stopped)
        {
            return;
        }

        stopped = true;
        main.Execute(new Java.Lang.Runnable(StopHere));
    }

    private void StopHere()
    {
        try
        {
            network.StopServiceDiscovery(this);
        }
        catch (Java.Lang.IllegalArgumentException)
        {
            // it never got going, which OnStartDiscoveryFailed has said
        }

        foreach (var answer in asked)
        {
            Forget(answer);
        }

        asked.Clear();
    }

    // On a thread of Android's own.
    public void OnServiceFound(NsdServiceInfo? service)
    {
        if (service is not null)
        {
            main.Execute(new Java.Lang.Runnable(() => Ask(service)));
        }
    }

    public void OnServiceLost(NsdServiceInfo? service)
    {
    }

    public void OnDiscoveryStarted(string? serviceType)
    {
    }

    public void OnDiscoveryStopped(string? serviceType)
    {
    }

    public void OnStartDiscoveryFailed(string? serviceType, NsdFailure errorCode) =>
        trouble(errorCode.ToString());

    public void OnStopDiscoveryFailed(string? serviceType, NsdFailure errorCode)
    {
    }

    private void Ask(NsdServiceInfo service)
    {
        if (stopped)
        {
            return;
        }

        var answer = new Answer(this);
        asked.Add(answer);
        network.RegisterServiceInfoCallback(service, main, answer);
    }

    private void Forget(Answer answer)
    {
        try
        {
            network.UnregisterServiceInfoCallback(answer);
        }
        catch (Java.Lang.IllegalArgumentException)
        {
            // refused when it was asked, so there is nothing to take back
        }
    }

    private void Read(NsdServiceInfo service)
    {
        var host = service.HostAddresses?.OrderBy(address => address is Java.Net.Inet6Address).FirstOrDefault()?.HostAddress;
        if (stopped || host is null)
        {
            return;
        }

        var said = (service.Attributes ?? new Dictionary<string, byte[]>())
            .ToDictionary(one => one.Key, one => one.Value is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : string.Empty);
        found(said, host, service.Port);
    }

    private sealed class Answer(WifiAnnouncements finder) : Java.Lang.Object, NsdManager.IServiceInfoCallback
    {
        public void OnServiceUpdated(NsdServiceInfo serviceInfo) => finder.Read(serviceInfo);

        public void OnServiceLost()
        {
        }

        public void OnServiceInfoCallbackRegistrationFailed(NsdFailure errorCode)
        {
        }

        public void OnServiceInfoCallbackUnregistered()
        {
        }
    }
}
