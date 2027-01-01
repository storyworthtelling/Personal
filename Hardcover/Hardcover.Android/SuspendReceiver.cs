using Android.App;
using Android.App.Admin;
using Android.Content;
using Codex.Ui;
using Hardcover.Domain;
using Hardcover.Domain.Apps;
using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// Flyleaf's Unshelf card's Suspend too (H12) and its undo (H13), as an ordered broadcast whose result code is the
/// answer. What is allowed is <see cref="SuspendToo"/>; a kept suspend goes into the lockdown Hardcover holds (so it
/// reaches Drive and survives a reset) and the policy is applied at once. Logs carry the outcome, never the package.
/// </summary>
[BroadcastReceiver(
    Name = HardcoverIdentity.SuspendReceiverName,
    Permission = HardcoverContract.RequestSuspendPermission,
    Exported = true)]
[IntentFilter([HardcoverContract.SuspendAction])]
public class SuspendReceiver : BroadcastReceiver
{
    private const string Contract = "suspend";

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
            Answer(SuspendAnswer.Refused);
            return;
        }
        var app = context.ApplicationContext ?? context;
        var ask = new SuspendAsk(intent.GetStringExtra(HardcoverContract.PackageExtra) ?? string.Empty,
            intent.GetBooleanExtra(HardcoverContract.UndoExtra, false));
        var state = new HardcoverState(app);
        var now = DateTimeOffset.UtcNow;
        var answer = SuspendToo.Decide(ask, PolicyManager.IsDeviceOwner(app), state.SuspendAskedAt(ask.Package), now,
            // Flyleaf's fold and this window close together; a moment's grace covers the broadcast's way here.
            DogEar.UndoWindow(app) + TimeSpan.FromSeconds(2));
        HeadLog.Info(LogSources.Contract(Contract), $"SUSPEND {(ask.Undo ? "undo" : "ask")}: {answer.ToString().ToLowerInvariant()}");
        Answer(answer);
        if (answer != SuspendAnswer.Kept)
        {
            return;
        }

        // An undo spends the window: a second undo, or one after Admin suspends the app again, is Admin mode's.
        state.NoteSuspendAsked(ask.Package, ask.Undo ? DateTimeOffset.UnixEpoch.AddMilliseconds(1) : now);
        var pending = GoAsync();
        Task.Run(() =>
        {
            try
            {
                LockdownKeeper.Edit(app, snapshot => ask.Undo
                    ? LockdownEdits.Unsuspend(snapshot, ask.Package, now)
                    : LockdownEdits.Suspend(snapshot, ask.Package, now));
            }
            catch (Exception e)
            {
                HeadLog.Warn(LogSources.Contract(Contract), "The suspend was kept but the policy pass after it failed", e);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }

    private void Answer(SuspendAnswer answer)
    {
        if (IsOrderedBroadcast)
        {
            ResultCode = (Result)(answer switch
            {
                SuspendAnswer.Kept => HardcoverContract.SuspendKept,
                SuspendAnswer.NotOwner => HardcoverContract.SuspendNotOwner,
                _ => HardcoverContract.SuspendRefused,
            });
        }
    }
}
