using Android.App;
using Android.Content.PM;
using Hardcover.Domain.Apps;
using Storyworthtelling.Updates;

// Every cross-app contract Hardcover takes part in, from either end (RepoGuards ContractPermissionsTests). Each is
// declared at signature level, so only an app signed with the suite's one keystore can hold it, and requested,
// because declaring a permission does not grant it to the declaring app. Both apps of a contract declare it, so it
// exists whichever is installed first.

// The vault hand-over: Flyleaf sends (ordered), VaultHandoverReceiver answers.
[assembly: Permission(Name = HardcoverContract.VaultHandoverPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.VaultHandoverPermission)]

// Hardcover's state: HardcoverStateProvider answers; Flyleaf reads (Post and Plate from release 3).
[assembly: Permission(Name = HardcoverContract.ReadStatePermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.ReadStatePermission)]

// Admin mode's screen: only Flyleaf may open AdminActivity (H30).
[assembly: Permission(Name = HardcoverContract.OpenAdminPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.OpenAdminPermission)]

// Flyleaf's news (installs, Wi-Fi, the hidden-for-now list): Flyleaf sends, ShelfNewsReceiver hears (release 3).
[assembly: Permission(Name = HardcoverContract.ShelfNewsPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.ShelfNewsPermission)]

// Suspend too (H12): Flyleaf sends (ordered), SuspendReceiver answers.
[assembly: Permission(Name = HardcoverContract.RequestSuspendPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.RequestSuspendPermission)]

// The ring relay (H16): Flyleaf sends (ordered), RingReceiver starts the answer screen.
[assembly: Permission(Name = HardcoverContract.RelayRingPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.RelayRingPermission)]

// Pulp's hand-offs, forwarded by Flyleaf once Hardcover is the owner (H52): LockedOpenReceiver and TimedReleaseReceiver
// under the locked-open permission, HiddenAppsReceiver under the hidden-apps one. Same permissions as Flyleaf's.
[assembly: Permission(Name = LockedOpenHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = LockedOpenHandoff.Permission)]
[assembly: Permission(Name = HiddenAppsHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HiddenAppsHandoff.Permission)]

// Playback sessions: a locked session's closing reading goes to Pulp's SessionReceiver from Hardcover too (D288).
[assembly: Permission(Name = PlaybackSessionHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PlaybackSessionHandoff.Permission)]
