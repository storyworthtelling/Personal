using Android.Content;
using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Tells Foreword what Post has put on the calendars lately, so the next morning's page lists it. An explicit intent naming
/// Foreword's receiver under a signature permission, with a version. The list replaces the one before it, and is sent only when
/// it differs from the last one sent. No outbox: Foreword being absent is ordinary, and the next sync sends the list again.
/// Nothing in a log line but the outcome: the lines are event titles.
/// </summary>
internal static class PostAddedCourier
{
    private const string Contract = "post-added";
    private const string Preferences = "postAddedSent";
    private const string FingerprintKey = "fingerprint";

    public static void Send(Context context, DateTimeOffset now)
    {
        var book = new PostChangeBookFile(PostEvents.BookPath(context)).Load(out var readable);
        if (!readable)
        {
            return;
        }

        var lines = PostAddedDigest.From(book, now);
        var prefs = context.GetSharedPreferences(Preferences, FileCreationMode.Private)!;
        var fingerprint = PostAddedDigest.Fingerprint(lines);
        if (prefs.GetString(FingerprintKey, null) == fingerprint)
        {
            return;
        }

        var before = ContractCourier.Before(context, PostAddedContract.Package, PostAddedContract.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return;
        }

        try
        {
            var intent = new Intent(PostAddedContract.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(PostAddedContract.Package, PostAddedContract.Receiver));
            intent.PutExtra(PostAddedContract.IdsExtra, lines.Select(line => line.Id).ToArray());
            intent.PutExtra(PostAddedContract.TextsExtra, lines.Select(line => line.Text).ToArray());
            context.SendBroadcast(intent, PostAddedContract.Permission);
            prefs.Edit()!.PutString(FingerprintKey, fingerprint)!.Apply();
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }
}
