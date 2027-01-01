using Android.App;
using Android.Content;
using Codex.Ui;
using Hardcover.Domain;
using Hardcover.Domain.Apps;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// What Flyleaf tells Hardcover (release 3): Flyleaf is always running as the home and hears installs, Wi-Fi and the
/// screen, while Hardcover runs only when woken. A nudge applies the policy again; the hidden-for-now list replaces
/// the last one and applies it; Home and a media reading go to the locked session. Logs name the contract and the outcome, never a package.
/// </summary>
[BroadcastReceiver(
    Name = HardcoverIdentity.ShelfNewsReceiverName,
    Permission = HardcoverContract.ShelfNewsPermission,
    Exported = true)]
[IntentFilter([HardcoverContract.PolicyNudgeAction, HardcoverContract.HiddenForNowAction, HardcoverContract.HomeAction, HardcoverContract.ReadingAction])]
public class ShelfNewsReceiver : BroadcastReceiver
{
    private const string Contract = "shelf-news";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }
        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        if (!ContractBroadcast.Accepts(version))
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, version));
            return;
        }
        var app = context.ApplicationContext ?? context;
        if (intent.Action == HardcoverContract.HomeAction)
        {
            LockedSessionController.OnHome(app);
            return;
        }
        if (intent.Action == HardcoverContract.ReadingAction)
        {
            if (PlaybackSessionCodec.TryDecode(intent.GetStringExtra(HardcoverContract.ReadingExtra), out var reading))
            {
                LockedSessionController.OnReading(app, reading, closing => PulpSessions.Send(app, closing));
            }
            return;
        }
        if (intent.Action == HardcoverContract.HiddenForNowAction)
        {
            var list = HiddenForNowList.Read(
                intent.GetStringArrayExtra(HardcoverContract.PackagesExtra),
                intent.GetLongArrayExtra(HardcoverContract.UntilExtra));
            if (list is null)
            {
                HeadLog.Warn(LogSources.Contract(Contract), "HIDDEN FOR NOW refused: the list didn’t line up");
                return;
            }
            new HardcoverState(app).HiddenForNow = list;
            HeadLog.Info(LogSources.Contract(Contract), $"HIDDEN FOR NOW {list.ActiveAt(DateTimeOffset.UtcNow).Count} held");
        }

        // The pass reads the package manager and may resolve the DNS host, so it runs off the receiver's thread.
        var pending = GoAsync();
        Task.Run(() =>
        {
            try
            {
                PolicyManager.ApplyCurrentPolicy(app);
            }
            catch (Exception e)
            {
                HeadLog.Warn(LogSources.Contract(Contract), "The policy pass after Flyleaf’s news failed", e);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }
}
