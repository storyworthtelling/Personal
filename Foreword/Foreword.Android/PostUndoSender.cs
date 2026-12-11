using global::Android.Content;
using global::Android.Content.PM;
using Foreword.Domain.Identity;
using Foreword.Domain.Interfaces;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android;

/// <summary>
/// Asks Post to take back changes the owner marked on the morning page: an explicit intent naming Post's receiver, under a
/// signature permission, with a version. No outbox: Post absent is the ordinary case and the page that was marked has been read
/// once and is gone. The log says the outcome only; the ids are change ids.
/// </summary>
public sealed class PostUndoSender : IPostUndoRequests
{
    private const string Contract = "post-undo";

    public void Request(IReadOnlyList<string> changeIds)
    {
        var context = global::Android.App.Application.Context;
        var installed = IsInstalled(context);
        var holds = context.CheckSelfPermission(PostUndoContract.Permission) == Permission.Granted;
        var before = ContractBroadcast.Before(installed, holds);
        if (before != ContractSendOutcome.Sent)
        {
            Say(ContractBroadcast.SendLine(Contract, before));
            return;
        }

        try
        {
            var intent = new Intent(PostUndoContract.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(PostUndoContract.Package, PostUndoContract.Receiver));
            intent.PutExtra(PostUndoContract.IdsExtra, changeIds.ToArray());
            context.SendBroadcast(intent, PostUndoContract.Permission);
            Say(ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            Say(ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }

    private static bool IsInstalled(Context context)
    {
        try
        {
            context.PackageManager!.GetPackageInfo(PostUndoContract.Package, (PackageInfoFlags)0);
            return true;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return false;
        }
    }

    private static void Say(string line) =>
        MauiLog.Current?.Write(LogSources.Contract(Contract), Microsoft.Extensions.Logging.LogLevel.Information, line, null);
}
