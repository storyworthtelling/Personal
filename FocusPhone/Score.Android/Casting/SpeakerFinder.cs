using Android.Content;
using Android.Net.Nsd;
using Codex.Ui;
using Storyworthtelling.Cast;

namespace Score;

/// <summary>
/// Listens on the Wi-Fi for the speakers and screens announcing themselves, while somebody is choosing one. Android does the
/// listening, so this needs no permission. What it finds is told on the main thread.
/// </summary>
internal sealed class SpeakerFinder : Java.Lang.Object, NsdManager.IDiscoveryListener
{
    private const string Announced = "_googlecast._tcp"; // not copy: a network name
    private const string Tag = "Speakers";               // not copy: a log tag

    private readonly NsdManager network;
    private readonly Java.Util.Concurrent.IExecutor main;
    private readonly Action<Speaker> found;
    private readonly List<Answer> asked = [];
    private bool stopped;

    public SpeakerFinder(Context context, Action<Speaker> found)
    {
        this.found = found;
        network = (NsdManager)context.GetSystemService(Context.NsdService)!;
        main = context.MainExecutor!;
        network.DiscoverServices(Announced, NsdProtocol.DnsSd, this);
    }

    public void Stop()
    {
        if (stopped)
        {
            return;
        }

        stopped = true;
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
        HeadLog.Warn(Tag, $"SPEAKERS can’t be looked for: {errorCode}");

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
        if (Speaker.Read(said, host, service.Port) is { } speaker)
        {
            found(speaker);
        }
    }

    private sealed class Answer(SpeakerFinder finder) : Java.Lang.Object, NsdManager.IServiceInfoCallback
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
