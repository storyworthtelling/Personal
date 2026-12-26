using global::Android.App;
using global::Android.Content.PM;
using Foreword.Domain.Identity;

// Every cross-app contract Foreword takes part in, from either end (RepoGuards ContractPermissionsTests).
// Declared at signature level, so only an app signed with the suite's one keystore can hold it, and requested,
// because declaring a permission does not grant it to the declaring app: a broadcast sent under P reaches only a
// receiver whose app holds P, and a receiver guarded by P accepts only a sender holding it. Both apps of a contract
// declare it, so it exists whichever is installed first.

// What Post added to the calendars: Post sends, PostAddedReceiver receives for the next morning's page.
[assembly: Permission(Name = ForewordIdentity.PostAddedPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ForewordIdentity.PostAddedPermission)]

// What school mail and flyers ask for: Post sends, PostAsksReceiver keeps the list for the morning's look at what is coming up.
[assembly: Permission(Name = ForewordIdentity.PostAsksPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ForewordIdentity.PostAsksPermission)]

// Taking back what Post added: Foreword sends, Post's PostUndoReceiver receives.
[assembly: Permission(Name = PostUndoContract.Permission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = PostUndoContract.Permission)]

// Newsletters for the morning brief: Post sends, NewsletterReceiver keeps them and answers.
[assembly: Permission(Name = ForewordIdentity.NewsletterPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ForewordIdentity.NewsletterPermission)]

// A message Post turned into a task or a chore: Post sends, PostWorkReceiver keeps it and answers.
[assembly: Permission(Name = ForewordIdentity.PostWorkPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = ForewordIdentity.PostWorkPermission)]
