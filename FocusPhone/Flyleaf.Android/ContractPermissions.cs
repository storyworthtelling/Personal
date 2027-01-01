using Android.App;
using Android.Content.PM;
using Codex.Domain.Apps;
using Codex.Domain.Calls;
using Storyworthtelling.Updates;

// Every cross-app contract Flyleaf takes part in, from either end (RepoGuards ContractPermissionsTests).
// Each is declared at signature level, so only an app signed with the suite's one keystore can hold it,
// and requested, because declaring a permission does not grant it to the declaring app: a broadcast sent
// under P reaches only a receiver whose app holds P, and a component guarded by P accepts only a caller
// holding it. Both apps of a contract declare it, so it exists whichever is installed first.

// Pulp's hidden apps: Pulp sends, HiddenAppsReceiver receives.
[assembly: Permission(Name = HiddenAppsHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HiddenAppsHandoff.Permission)]

// Pulp's locked hand-off: Pulp sends (ordered), LockedOpenReceiver answers.
[assembly: Permission(Name = LockedOpenHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = LockedOpenHandoff.Permission)]

// Playback sessions: PlaybackSessionWatcher sends, Pulp's SessionReceiver receives.
[assembly: Permission(Name = PlaybackSessionHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PlaybackSessionHandoff.Permission)]

// The answer screen's caller brief: CallerBriefCourier asks Post, CallerBriefReplyReceiver hears its answers.
[assembly: Permission(Name = CallerBriefContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = CallerBriefContract.Permission)]

// Hardcover's vault hand-over: HardcoverHandover sends (ordered), Hardcover's VaultHandoverReceiver answers.
[assembly: Permission(Name = HardcoverContract.VaultHandoverPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.VaultHandoverPermission)]

// Hardcover's state: Hardcover's HardcoverStateProvider answers; Flyleaf reads it from release 3.
[assembly: Permission(Name = HardcoverContract.ReadStatePermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.ReadStatePermission)]

// Hardcover's Admin screen: only a holder may open AdminActivity, and Flyleaf's Settings does (H30).
[assembly: Permission(Name = HardcoverContract.OpenAdminPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.OpenAdminPermission)]

// Release 3: what the home hears goes to Hardcover once it holds the lockdown (shelf news), the card's Suspend too, and
// the ring Hardcover starts with the device owner's exemption. Both ends declare each, so install order doesn't matter.
[assembly: Permission(Name = HardcoverContract.ShelfNewsPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.ShelfNewsPermission)]

[assembly: Permission(Name = HardcoverContract.RequestSuspendPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.RequestSuspendPermission)]

[assembly: Permission(Name = HardcoverContract.RelayRingPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = HardcoverContract.RelayRingPermission)]
