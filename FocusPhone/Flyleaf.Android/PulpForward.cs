using Android.App;
using Android.Content;
using Codex.Domain.Apps;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Flyleaf;

/// <summary>Which of Pulp's hand-offs is passed on: each names its own permission where it is sent.</summary>
internal enum PulpHandoff
{
    LockedOpen,
    TimedRelease,
    HiddenApps,
}

/// <summary>
/// Pulp still sends its hand-offs to Flyleaf (ruling H52): once Hardcover holds the lockdown, Flyleaf passes each on
/// to Hardcover's receiver under the same action and permission, and an ordered one's answer comes back as it is.
/// Pulp's version extra rides along as it came. Release 4 points Pulp at Hardcover and removes this.
/// </summary>
internal static class PulpForward
{
    /// <summary>Forwards <paramref name="intent"/> to Hardcover; true when it went, false to let Flyleaf's own path run.</summary>
    public static bool Forward(BroadcastReceiver from, Context context, Intent intent, PulpHandoff handoff)
    {
        if (!HardcoverLink.HoldsTheLockdown(context))
        {
            return false;
        }
        var app = context.ApplicationContext ?? context;
        var (contract, receiver, permission) = handoff switch
        {
            PulpHandoff.LockedOpen => ("locked-open", HardcoverContract.LockedOpenReceiver, LockedOpenHandoff.Permission),
            PulpHandoff.TimedRelease => ("timed-release", HardcoverContract.TimedReleaseReceiver, LockedOpenHandoff.Permission),
            _ => ("hidden-apps", HardcoverContract.HiddenAppsReceiver, HiddenAppsHandoff.Permission),
        };
        var before = ContractCourier.Before(app, HardcoverContract.Package, permission);
        if (before != ContractSendOutcome.Sent)
        {
            // Hardcover holds the lockdown but can't take it: say so, and let Flyleaf's own path try.
            HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, before));
            return false;
        }
        var forwarded = new Intent(intent);
        forwarded.SetComponent(new ComponentName(HardcoverContract.Package, receiver));
        if (!forwarded.HasExtra(ContractBroadcast.VersionExtra))
        {
            forwarded.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
        }

        var pending = from.IsOrderedBroadcast ? from.GoAsync() : null;
        var answer = pending is null ? null : new Answer(pending, contract);
        if (handoff == PulpHandoff.HiddenApps)
        {
            app.SendBroadcast(forwarded, HiddenAppsHandoff.Permission);
        }
        else if (answer is not null)
        {
            // Pulp waits for the ordered answer: the broadcast is held open until Hardcover's comes back.
            app.SendOrderedBroadcast(forwarded, LockedOpenHandoff.Permission, answer, null, Result.Canceled, null, null);
        }
        else
        {
            app.SendBroadcast(forwarded, LockedOpenHandoff.Permission);
        }
        HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, ContractSendOutcome.Sent));
        return true;
    }

    private sealed class Answer(BroadcastReceiver.PendingResult pending, string contract) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            var code = ResultCode;
            HeadLog.Info(LogSources.Contract(contract), $"{contract} answered by Hardcover: {(code == Result.Ok ? "ok" : "refused")}");
            pending.ResultCode = code;
            pending.Finish();
        }
    }
}
