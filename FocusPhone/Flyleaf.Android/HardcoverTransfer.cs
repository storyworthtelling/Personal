using Android.App.Admin;
using Android.Content;
using Android.OS;
using Codex.Domain.Apps;
using Codex.Domain.Unlock;
using Codex.Ui;
using Storyworthtelling.Updates;

namespace Flyleaf;

/// <summary>
/// Release 3, plan §6.1: after each policy pass while Flyleaf is the device owner, ownership goes to Hardcover as soon
/// as <see cref="OwnershipTransfer"/> says it can hold it (owner's ruling: automatic). A refusal is one log line
/// with its reason word and is asked again on the next pass; a throw is logged by its type and Flyleaf stays owner.
/// The line is said once per reason per process, so a Hardcover not yet installed doesn't fill the log.
/// </summary>
public static class HardcoverTransfer
{
    private const string Tag = "FlyleafPolicy";
    private static readonly object Gate = new();
    private static TransferVerdict? lastSaid;

    public static void AfterPolicyPass(Context context)
    {
        var app = context.ApplicationContext ?? context;
        lock (Gate)
        {
            var view = HardcoverLink.Read(app);
            var facts = new TransferFacts(
                FlyleafIsOwner: PolicyManager.IsDeviceOwner(app),
                HardcoverRelease: view?.Release,
                VaultKept: view?.VaultKept ?? false,
                FileRead: view?.FileRead ?? false,
                AdminSessionOpen: new UnlockStore(app).LoadMachine(new SystemClockAdapter()).CurrentState == UnlockState.AdminActive,
                LockedSessionOpen: new LockedSessionStore(app).Load() is not null);
            var verdict = OwnershipTransfer.Decide(facts);
            if (verdict != TransferVerdict.Transfer)
            {
                if (lastSaid != verdict)
                {
                    lastSaid = verdict;
                    HeadLog.Info(Tag, OwnershipTransfer.Line(verdict));
                }
                return;
            }

            try
            {
                var dpm = (DevicePolicyManager)app.GetSystemService(Context.DevicePolicyService)!;
                var bundle = new PersistableBundle();
                foreach (var (key, value) in OwnershipTransfer.Bundle(DateTimeOffset.UtcNow))
                {
                    bundle.PutLong(key, value);
                }
                var hardcover = new ComponentName(HardcoverContract.Package, HardcoverContract.AdminReceiver);
                dpm.TransferOwnership(PolicyManager.AdminComponent(app), hardcover, bundle);
                HeadLog.Info(Tag, OwnershipTransfer.Line(TransferVerdict.Transfer));
                // What only Flyleaf knows goes across at once: the shelf's hidden-for-now list.
                HiddenForNowWatch.TellHardcoverNow(app);
            }
            catch (Exception e) when (e is Java.Lang.SecurityException or Java.Lang.IllegalArgumentException or Java.Lang.IllegalStateException)
            {
                // By type only; Flyleaf stays the owner and the next pass asks again (R3's manual fallback is the test plan's).
                HeadLog.Warn(Tag, $"TRANSFER failed: {e.GetType().Name}");
            }
        }
    }
}
