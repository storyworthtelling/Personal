using Android.App;
using Android.Content.PM;
using Codex.Domain.Calls;
using Codex.Domain.Plate;
using Codex.Domain.Post;

// Every cross-app contract Post takes part in, from either end (RepoGuards ContractPermissionsTests).
// Each is declared at signature level, so only an app signed with the suite's one keystore can hold it,
// and requested, because declaring a permission does not grant it to the declaring app: a broadcast sent
// under P reaches only a receiver whose app holds P, and a component guarded by P accepts only a caller
// holding it. Both apps of a contract declare it, so it exists whichever is installed first.

// Post's balance hand-off: Post sends, Index's BalanceReceiver receives.
[assembly: Permission(Name = IndexHandoff.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = IndexHandoff.Permission)]

// The card read: the Rolodex starts Plate's PaperReadActivity, which only a holder may start.
[assembly: Permission(Name = ReadRequest.PaperPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ReadRequest.PaperPermission)]

// What Post added to the calendars: Post sends, Foreword's PostAddedReceiver receives for the next morning's page.
[assembly: Permission(Name = PostAddedContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostAddedContract.Permission)]

// What school mail and flyers ask for: Post sends, Foreword's PostAsksReceiver receives to make tasks of.
[assembly: Permission(Name = PostAsksContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostAsksContract.Permission)]

// Taking back what Post added: Foreword sends, Post's PostUndoReceiver receives.
[assembly: Permission(Name = PostUndoContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostUndoContract.Permission)]

// A picture sent to Plate's darkroom: the viewer starts Plate's DarkroomIntakeActivity, which only a holder may start.
[assembly: Permission(Name = DarkroomIntake.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = DarkroomIntake.Permission)]

// Newsletters for the morning brief: Post sends, Foreword's NewsletterReceiver keeps them and answers.
[assembly: Permission(Name = NewsletterContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = NewsletterContract.Permission)]

// The answer screen's caller brief: Flyleaf asks Post's CallerBriefReceiver, Post answers Flyleaf's CallerBriefReplyReceiver.
[assembly: Permission(Name = CallerBriefContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = CallerBriefContract.Permission)]

// A message turned into a task or a chore: Post sends, Foreword's PostWorkReceiver keeps it and answers.
[assembly: Permission(Name = MessageWorkContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = MessageWorkContract.Permission)]

// Plate's Darkroom sending to a group or a person: Plate reads PlateGroupsProvider and starts PlateSendActivity, both guarded by it.
[assembly: Permission(Name = PostSend.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostSend.Permission)]
