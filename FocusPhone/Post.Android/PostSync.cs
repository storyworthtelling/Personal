using Codex.Ui;
using Codex.Domain.Credentials;
using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Email;
using Codex.Infrastructure.Storage;
using Codex.Ui.Voice;

namespace Post;

/// <summary>
/// Drives a Gmail sync into the timeline cache. Two modes share one path so the
/// periodic worker and the Sync button behave identically:
///  • Incremental — fetch only messages newer than the last successful sync and
///    upsert them. Cheap; used by the 30-minute periodic worker.
///  • Reconcile — fetch the whole recent window and mirror it, so messages the
///    owner deleted (or archived out of the inbox) in Gmail drop out of the cache
///    instead of lingering and cluttering the list. Used by the Sync button and
///    right after the account is configured.
/// The gmbridge text stream is a push feed with no delete channel, so the most a
/// sync can do for texts is make sure the bridge is connected and draining.
/// </summary>
public static class PostSync
{
    private const string SyncPreferences = "emailSync";
    private const string LastSyncKey = "lastSyncUtc";

    // Gmail's history id after the last sync, so the next 30-minute run asks what was added since (efficiency §2).
    private const string HistoryIdKey = "gmailHistoryId";

    // How far back a reconcile mirrors. Matches the first-run fetch window;
    // messages older than this are outside the snapshot and left untouched.
    private static readonly TimeSpan ReconcileWindow = TimeSpan.FromDays(30);

    public static Task RunIncrementalAsync(Context context) => RunAsync(context, reconcile: false);

    public static Task RunReconcileAsync(Context context) => RunAsync(context, reconcile: true);

    // Requests found in messages are read after every run, whatever became of the mail: texts arrive without it, and a
    // person's mail is judged human only once the sort has run (board 10).
    private static async Task RunAsync(Context context, bool reconcile)
    {
        try
        {
            await RunSourcesAsync(context, reconcile);
        }
        finally
        {
            await FoundAskPass.RunAsync(context);
            // Where a voicemail's recording is: counted by road, once each (Release 2, "find out").
            VoicemailLook.AfterSync(context);
        }
    }

    private static async Task RunSourcesAsync(Context context, bool reconcile)
    {
        // Every run makes sure the bridge is up and reads what it missed while it was down:
        // texts no longer come from the phone's own store once the bridge is paired, so this
        // and the notification doorbell are what bring a dropped connection back.
        var bridge = GmBridgeClient.Shared(context);
        if (bridge.IsConnected)
        {
            await bridge.SyncAsync();
        }
        else
        {
            bridge.ConnectIfPaired();
        }

        // Before the mail: a text with no mail account is still owed its retry.
        MmsStubSweep.Run(context);
        // Codes whose ten minutes are up, in case an alarm was lost to a reboot.
        AccessCodeSweep.Run(context);

        var account = new AccountStore(context);
        var route = MailRoute.Choose(VoiceGoogleAccount.IsSignedIn, account.IsConfigured);
        LogRouteIfChanged(context, route);
        if (route == MailTransport.None)
        {
            return;
        }

        var preferences = context.GetSharedPreferences(SyncPreferences, FileCreationMode.Private)!;
        var now = DateTimeOffset.UtcNow;
        var lastSync = DateTimeOffset.TryParse(preferences.GetString(LastSyncKey, null), out var parsed)
            ? parsed
            : (DateTimeOffset?)null;
        var since = EmailSyncWindow.Since(reconcile, lastSync, now, ReconcileWindow);

        using var database = TimelineDatabase.Open(context);
        var learned = new PendingGmailIds(database.GmailIds);

        // On the API only what this phone has not seen is fetched: the 30-minute run asks Gmail's history what was
        // added, and a reconcile lists the window's ids and names the known ones by id (efficiency audit §2).
        IReadOnlyList<TimelineItem> items;
        IReadOnlyCollection<string>? present = null;
        string? historyId = null;
        if (route == MailTransport.GmailApi)
        {
            var api = MailAccess.Api(context, account);
            var changes = !reconcile && preferences.GetString(HistoryIdKey, null) is { Length: > 0 } storedHistory
                ? await api.ChangesSinceAsync(storedHistory, learned)
                : null;
            if (changes is not null)
            {
                items = changes.Fetched;
                historyId = changes.HistoryId;
            }
            else
            {
                var mirror = await api.MirrorAsync(since, learned);
                items = mirror.Fetched;
                present = mirror.Present;
                historyId = mirror.HistoryId;
            }
        }
        else
        {
            items = await FetchWithAppPasswordAsync(account, since);
        }

        // The load-bearing line of the whole phase. Reconcile mirrors the source, and a
        // message the owner filed is still AT the source until its delete lands — so
        // without this it walks straight back into the Mailbox, over and over, and filing
        // looks broken.
        var tombstones = database.Filing.LoadTombstones();
        var visible = items.Where(item => !tombstones.IsFiled(item.SourceId)).ToList();

        if (reconcile)
        {
            var kept = (present ?? visible.Select(item => item.SourceId).ToList())
                .Where(sourceId => !tombstones.IsFiled(sourceId)).ToList();
            database.Cache.ReconcileWindow(TimelineItemKind.Email, since, visible, kept);
        }
        else
        {
            database.Cache.Upsert(visible);
        }

        // Only now that the messages are cached: an id remembered first would never be fetched again.
        learned.Commit();
        if (!string.IsNullOrEmpty(historyId))
        {
            preferences.Edit()!.PutString(HistoryIdKey, historyId)!.Apply();
        }

        await RetryOwedDeletesAsync(context, database, account, route, tombstones);

        // Sorting rides on the sync: the messages are already in hand and the phone is
        // already awake, so a second worker would only be a second thing to go wrong.
        var (mailReader, flyerReader) = await ReadingClientsAsync();
        await MailIntelligence.RunAsync(context, database, mailReader, now, flyerReader);

        // The archive is the one thing here that cannot be rebuilt from a source, so it is
        // the one thing worth carrying off the device. Merged both ways every sync, so a
        // restore that has not happened yet happens here; written only when it has changed,
        // and not even downloaded when neither the phone's archive nor Drive's copy has moved.
        if (VoiceGoogleAccount.IsSignedIn)
        {
            await new ArchiveBackup(context, MailAccess.Account().GetAccessToken, "Post").SyncAsync(context);
        }
        preferences.Edit()!.PutString(LastSyncKey, now.ToString("O"))!.Apply();
    }

    // The model half of classification, or null when there is no key. Null is a working
    // state rather than an error: rules-only Post still sorts every bill and most machine
    // mail, and asks nothing of the network.
    //
    // The key is in the Drive vault, and the options stay empty until RefreshAsync reads it.
    // This used to skip that call, so the sorter never had a key and the model half never ran
    // (VoiceKeyLoadedTests is the guard). A failed read is logged, not thrown: a sync that dies
    // on sorting stops mail arriving.
    internal static async Task<(MailReadingClient? Mail, FlyerReadingClient? Flyers)> ReadingClientsAsync()
    {
        try
        {
            var options = Codex.Ui.Voice.VoiceOptionsAccess.ForHead(
                MailAccess.Account().GetAccessToken, "Post");
            await options.RefreshAsync(CancellationToken.None);
            if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
            {
                return (null, null); // no key in the vault, or the vault is locked: rules only
            }
            // One line per sync, not per email: a refused key fails every message the same way (audit 08 §23).
            var said = false;
            void Say(string line)
            {
                if (!said)
                {
                    said = true;
                    HeadLog.Warn("MailSorting", line);
                }
            }

            return (new MailReadingClient(MailAccess.Shared, options, HeadCredentialHealth.Store(), Say),
                new FlyerReadingClient(MailAccess.Shared, options, HeadCredentialHealth.Store(), Say));
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Mail", "Could not read the Claude key for sorting; sorting by rules only", e);
            return (null, null);
        }
    }

    // A filing is not finished until the source agrees. Every sync retries what is still
    // owed; a delete that lands drops its tombstone, and one that keeps failing eventually
    // earns a fold — but the item stays filed either way, because the owner's intent stands
    // whatever the server does.
    private static async Task RetryOwedDeletesAsync(
        Context context, TimelineDatabase database, AccountStore account,
        MailTransport route, Tombstones tombstones)
    {
        var owed = tombstones.Outstanding();
        if (owed.Count == 0)
        {
            return;
        }

        var archive = database.Filing.LoadArchive();
        var byId = archive.All.ToDictionary(ghost => ghost.Item.SourceId, ghost => ghost.Item);

        foreach (var sourceId in owed)
        {
            if (!byId.TryGetValue(sourceId, out var item))
            {
                // Nothing left to delete with — the ghost is gone, so nothing is owed.
                tombstones.SourceConfirmed(sourceId);
                continue;
            }

            try
            {
                if (await DeleteAtSourceAsync(context, account, route, item) is { } failure)
                {
                    tombstones.AttemptFailed(sourceId, DateTimeOffset.UtcNow);
                    LogIfStillFailing(tombstones, sourceId, failure);
                }
                else
                {
                    tombstones.SourceConfirmed(sourceId);
                }
            }
            catch (Exception e)
            {
                tombstones.AttemptFailed(sourceId, DateTimeOffset.UtcNow);
                Android.Util.Log.Warn("Post", $"Owed delete of {sourceId} failed: {e}");
                PostDiagnostics.LogWarning("Filing", $"Owed delete of {sourceId} failed", e);
                LogIfStillFailing(tombstones, sourceId, SourceDeleteFailure.Threw);
            }
        }

        database.Filing.SaveTombstones(tombstones);
    }

    // A filing delete that keeps failing (LOG-LOOP-PLAN.md §4.5), at the fold's own threshold and then
    // every tenth try, so the half-hourly retry does not bury the log.
    private static void LogIfStillFailing(Tombstones tombstones, string sourceId, SourceDeleteFailure reason)
    {
        if (PostLogLines.OwedDeleteFailing(tombstones.FailedAttempts(sourceId), reason) is { } line)
        {
            PostDiagnostics.LogWarning("Filing", $"{line} ({sourceId})");
        }
    }

    // The route mail takes (LOG-LOOP-PLAN.md §4.5), logged when it changes rather than on every sync.
    private static void LogRouteIfChanged(Context context, MailTransport route)
    {
        var preferences = context.GetSharedPreferences(SyncPreferences, FileCreationMode.Private)!;
        var last = preferences.GetString(LoggedRouteKey, null);
        if (last == route.ToString())
        {
            return;
        }
        preferences.Edit()!.PutString(LoggedRouteKey, route.ToString())!.Apply();
        PostDiagnostics.LogInfo("Mail", PostLogLines.MailRoute(route));
    }

    private const string LoggedRouteKey = "loggedMailRoute";

    // Null once the source agrees the item is gone; otherwise why it is not, for the throttled line.
    private static async Task<SourceDeleteFailure?> DeleteAtSourceAsync(
        Context context, AccountStore account, MailTransport route, TimelineItem item)
    {
        // Texts, calls and voicemail are local — the provider and the call log do not need a
        // round trip — but they were never actually deleted here despite the comment above once
        // claiming they were: Filing.File only ever suppressed them locally (Hidden.Hide), so the
        // row sat untouched in the provider/call log and a re-sync or an un-file could bring it
        // straight back. This is that missing delete, run from the retry loop rather than
        // synchronously at file-time so a missing permission or a disconnected bridge is retried
        // instead of silently dropped.
        if (item.Kind == TimelineItemKind.Call)
        {
            return DeleteCallAtSource(context, item);
        }
        if (item.Kind is TimelineItemKind.Message or TimelineItemKind.Voicemail)
        {
            return DeleteMessageAtSource(context, item);
        }
        if (item.MessageId is null)
        {
            return null; // nothing to address the delete to
        }

        return route switch
        {
            MailTransport.GmailApi => await MailAccess.Api(context, account).TrashAsync(item.MessageId)
                ? null
                : SourceDeleteFailure.StillAtSource,
            MailTransport.AppPassword => await DeleteWithAppPasswordAsync(account, item.MessageId),
            _ => SourceDeleteFailure.NotConnected,
        };
    }

    private static SourceDeleteFailure? DeleteCallAtSource(Context context, TimelineItem item)
    {
        if (!item.SourceId.All(char.IsAsciiDigit))
        {
            return null; // not a live call-log row; nothing to delete
        }
        try
        {
            var uri = Android.Provider.CallLog.Calls.ContentUri!;
            var deleted = context.ContentResolver!.Delete(uri, "_id = ?", [item.SourceId]);
            return ProviderDeleteOutcome.Settled(deleted, () => RowExists(context, uri, item.SourceId))
                ? null
                : SourceDeleteFailure.StillAtSource;
        }
        catch (Java.Lang.SecurityException)
        {
            return SourceDeleteFailure.NotPermitted; // WRITE_CALL_LOG not granted yet; retried on the next sync
        }
    }

    // The same routing MailboxArea's per-message delete (of the open correspondence) uses,
    // so filing and an outright delete agree on where a text actually lives.
    private static SourceDeleteFailure? DeleteMessageAtSource(Context context, TimelineItem item)
    {
        var holdsSmsRole = HoldsSmsRole(context);
        switch (TextDelete.Choose(item.SourceId, holdsSmsRole))
        {
            case TextDeletePath.SmsProvider:
                return DeleteProviderRow(context, Android.Provider.Telephony.Sms.ContentUri!, item, "sms:");
            case TextDeletePath.MmsProvider:
                return DeleteProviderRow(context, Android.Provider.Telephony.Mms.ContentUri!, item, "mms:");
            case TextDeletePath.Bridge:
                // Filing hid it (Hidden) and owed it to Messages (MessagesDeleteBook), which carries the
                // delete across every connect; this filing's own retry has nothing more to do. A tombstone
                // raised before the book existed is owed here.
                return MessagesDeleteBook.Owe(context, item.SourceId) ? null : SourceDeleteFailure.Unaddressable;
            default:
                // Already suppressed locally by Filing.File's Hidden.Hide; nothing more owed.
                return null;
        }
    }

    private static SourceDeleteFailure? DeleteProviderRow(Context context, Android.Net.Uri contentUri, TimelineItem item, string prefix)
    {
        try
        {
            var rowId = item.SourceId[prefix.Length..];
            var deleted = context.ContentResolver!.Delete(contentUri, "_id = ?", [rowId]);
            return ProviderDeleteOutcome.Settled(deleted, () => RowExists(context, contentUri, rowId))
                ? null
                : SourceDeleteFailure.StillAtSource;
        }
        catch (Java.Lang.SecurityException)
        {
            return SourceDeleteFailure.NotPermitted;
        }
    }

    private static bool RowExists(Context context, Android.Net.Uri contentUri, string rowId)
    {
        using var cursor = context.ContentResolver!.Query(contentUri, ["_id"], "_id = ?", [rowId], null);
        return cursor is not null && cursor.MoveToFirst();
    }

    private static bool HoldsSmsRole(Context context)
    {
        var roles = (Android.App.Roles.RoleManager?)context.GetSystemService(Context.RoleService);
        return roles is not null && roles.IsRoleAvailable(Android.App.Roles.RoleManager.RoleSms!)
            && roles.IsRoleHeld(Android.App.Roles.RoleManager.RoleSms!);
    }

    private static async Task<SourceDeleteFailure?> DeleteWithAppPasswordAsync(AccountStore account, string messageId)
    {
        await new GmailClient(account.GmailAddress!, account.GmailAppPassword!).DeleteAsync(messageId);
        return null;
    }

    // The path Post is leaving. It stays only until the API is proven on a device: an
    // owner who has not yet registered Post as an OAuth client has no other way to reach
    // their mail, and shipping API-only would leave email dead in that window.
    private static async Task<IReadOnlyList<TimelineItem>> FetchWithAppPasswordAsync(
        AccountStore account, DateTimeOffset since)
    {
        var client = new GmailClient(account.GmailAddress!, account.GmailAppPassword!);
        var health = HeadCredentialHealth.Store();
        try
        {
            var items = await client.FetchRecentAsync(since);
            // A completed authenticated fetch clears any prior app-password failure.
            health.MarkOk(CredentialIds.GmailAppPassword);
            return items;
        }
        catch (MailKit.Security.AuthenticationException ex)
        {
            // Only an auth rejection flags the app password; connect/network failures are transient.
            health.MarkFailing(CredentialIds.GmailAppPassword, ex.Message);
            throw;
        }
    }
}
