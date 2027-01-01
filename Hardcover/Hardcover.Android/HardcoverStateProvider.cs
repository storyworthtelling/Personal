using Android.App.Admin;
using Android.Content;
using Android.Database;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// Hardcover's state, read-only, for the heads holding <see cref="HardcoverContract.ReadStatePermission"/> (plan §3):
/// one row of <see cref="HardcoverContract.StateColumns"/>. Flyleaf's transfer waits for <c>release</c>, <c>vault_kept</c>
/// and <c>file_read</c>; Flyleaf's screens read the rest once Hardcover is the owner. No paths and no ids beyond package names.
/// </summary>
[ContentProvider(
    [HardcoverContract.StateAuthority],
    Name = HardcoverIdentity.StateProviderName,
    Exported = true,
    ReadPermission = HardcoverContract.ReadStatePermission)]
public class HardcoverStateProvider : ContentProvider
{
    public override bool OnCreate() => true;

    public override ICursor? Query(Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        var context = Context!;
        var state = new HardcoverState(context);
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        var owner = dpm.IsDeviceOwnerApp(context.PackageName);
        var suspended = string.Join(",", state.LockdownCopy?.SuspendedApps ?? []);
        var machine = new UnlockStore(context).LoadMachine(new SystemClockAdapter(), LockdownKeeper.Current(context).UnlockDelay).Export();
        var adminActive = owner && machine.StoredState == Hardcover.Domain.Unlock.UnlockState.AdminActive
            && machine.AdminExpiresAtUtc is { } expires && expires > DateTimeOffset.UtcNow;
        // The hotspot row's words; empty while it is available. Before the transfer the hotspot is Flyleaf's.
        var hotspot = owner ? HotspotWatch.Words(context) ?? string.Empty : "Closed until Hardcover holds the lockdown.";

        var cursor = new MatrixCursor(HardcoverContract.StateColumns.ToArray());
        cursor.AddRow(new Java.Lang.Object[]
        {
            owner ? 1 : 0,
            adminActive ? 1 : 0,
            adminActive ? machine.AdminExpiresAtUtc!.Value.ToUnixTimeMilliseconds() : 0L,
            state.VaultKept && VaultPassphraseStore.IsSet ? 1 : 0,
            state.FileRead ? 1 : 0,
            new Java.Lang.String(suspended),
            new Java.Lang.String(hotspot),
            state.PolicyRefusals,
            HardcoverContract.Release,
        });
        return cursor;
    }

    public override string? GetType(Android.Net.Uri uri) => "vnd.android.cursor.item/vnd.storyworthtelling.hardcover.state";

    public override Android.Net.Uri? Insert(Android.Net.Uri uri, ContentValues? values) =>
        throw new Java.Lang.UnsupportedOperationException("Hardcover's state is read-only.");

    public override int Delete(Android.Net.Uri uri, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException("Hardcover's state is read-only.");

    public override int Update(Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException("Hardcover's state is read-only.");
}
