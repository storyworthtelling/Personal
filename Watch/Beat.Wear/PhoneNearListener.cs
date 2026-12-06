using Android.App;
using Android.Gms.Wearable;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// Beat's ear for Constitution's phone coming within reach (P14 D3, A29): Play services wakes it when the capability
/// Constitution advertises changes, and if the phone is now reachable the held sessions are tried again, paced by
/// <see cref="HandBackPace"/>, and Beat's held log lines go too (<see cref="BeatLogRelay"/>). It hears nothing else.
/// </summary>
[Service(Name = WatchIdentity.BeatPhoneNearListenerName, Exported = true)]
[IntentFilter([CapabilityClient.ActionCapabilityChanged], DataScheme = "wear", DataHost = "*", DataPath = "/" + WatchIdentity.ConstitutionCapability)] // not copy: the Data Layer's scheme and any host
public sealed class PhoneNearListener : WearableListenerService
{
    public override void OnCapabilityChanged(ICapabilityInfo capabilityInfo)
    {
        if (!string.Equals(capabilityInfo.Name, WatchIdentity.ConstitutionCapability, StringComparison.Ordinal) || capabilityInfo.Nodes is not { Count: > 0 })
        {
            return;
        }
        var context = ApplicationContext ?? this;
        Task.Run(async () =>
        {
            await HandBack.RetryAsync(context, HandBackCue.PhoneNear);
            await BeatLogRelay.Paced(context);
        }).ContinueWith(
            static task => BeatLog.Quiet("BEAT a retry when the phone came near stopped", task.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }
}
