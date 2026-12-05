using Android.Content.PM;
using Android.App;
using Watch.Domain;

// Wave's cross-app contracts on the watch (P14 D4; CLAUDE.md, "Cross-app contracts"): every permission it takes part in, declared
// at signature level and requested here, from either end, so install order does not matter. A broadcast sent under P reaches only
// a receiver whose app holds P; declaring P does not grant it to the declaring app. Watch.Tests' BeatTempoContractTests holds it.

// beat/tempo: Beat tells Wave the beat a minute (PC3); Wave's BeatTempoReceiver is guarded by it.
[assembly: Permission(Name = WatchIdentity.BeatTempoPermission, ProtectionLevel = Protection.Signature)]
[assembly: UsesPermission(Name = WatchIdentity.BeatTempoPermission)]
