using System.Security.Cryptography;
using System.Text;
using Android.Content;
using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Tells Foreword what school mail and flyers have asked for, so it can make tasks of them a week ahead. The whole standing list
/// each time, sent only when it differs from the last one sent; Foreword being absent is ordinary, and the next sync tries again.
/// Nothing in a log line but the outcome: the list is what the owner's mail says.
/// </summary>
internal static class PostAsksCourier
{
    private const string Contract = "post-asks";
    private const string Preferences = "postAsksSent";
    private const string FingerprintKey = "fingerprint";

    public static void Send(Context context)
    {
        try
        {
            var book = new PostChangeBookFile(PostEvents.BookPath(context)).Load(out var readable);
            if (!readable)
            {
                return;
            }

            var asks = PostAsks.From(book);
            var prefs = context.GetSharedPreferences(Preferences, FileCreationMode.Private)!;
            var sent = prefs.GetString(FingerprintKey, null);
            var list = PostAsks.Write(asks);
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(list)));
            if (sent == fingerprint || (sent is null && asks.Count == 0))
            {
                return;
            }

            var before = ContractCourier.Before(context, PostAsksContract.Package, PostAsksContract.Permission);
            if (before != ContractSendOutcome.Sent)
            {
                HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
                return;
            }

            var intent = new Intent(PostAsksContract.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(PostAsksContract.Package, PostAsksContract.Receiver));
            intent.PutExtra(PostAsksContract.AsksExtra, list);
            context.SendBroadcast(intent, PostAsksContract.Permission);
            prefs.Edit()!.PutString(FingerprintKey, fingerprint)!.Apply();
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }
}
