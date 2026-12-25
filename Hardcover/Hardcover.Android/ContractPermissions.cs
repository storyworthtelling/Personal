using Android.App;
using Android.Content.PM;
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
