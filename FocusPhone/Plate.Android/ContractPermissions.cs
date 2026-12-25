using Android.App;
using Android.Content.PM;
using Codex.Domain.Plate;

// Every cross-app contract Plate takes part in, from either end (RepoGuards ContractPermissionsTests).
// Each is declared at signature level, so only an app signed with the suite's one keystore can hold it,
// and requested, because declaring a permission does not grant it to the declaring app: a broadcast sent
// under P reaches only a receiver whose app holds P, and a component guarded by P accepts only a caller
// holding it. Both apps of a contract declare it, so it exists whichever is installed first.


// The card and statement reads: Post and Index start PaperReadActivity, which only a holder may start.
[assembly: Permission(Name = ReadRequest.PaperPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ReadRequest.PaperPermission)]

// A picture from a text: Post starts DarkroomIntakeActivity, which only a holder may start (Phase 2, release 1).
[assembly: Permission(Name = DarkroomIntake.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = DarkroomIntake.Permission)]

// Sending straight to Post (the Plate card's boards 9 to 11): Plate reads Post's PlateGroupsProvider and starts its
// PlateSendActivity, both of which only a holder may reach.
[assembly: Permission(Name = PostSend.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostSend.Permission)]
