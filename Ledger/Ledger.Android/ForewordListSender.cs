using Storyworthtelling.Diagnostics;
using global::Android.Content;
using global::Android.Content.PM;
using Index.Domain.Handoff;
using Index.Domain.Model;
using Microsoft.Extensions.Logging;

namespace Index.Android;

/// <summary>
/// Tells Foreword which balances a statement set lately, so the next morning's page lists them beside what Post added. The last
/// two days' receipts go whole each time, as an explicit, permission-guarded broadcast; Foreword absent is the ordinary case and
/// the next receipt sends the list again. Nothing is logged but the outcome: the lines carry account names and figures.
/// </summary>
public static class ForewordListSender
{
    private const string Contract = "post-added";
    private const string StoredKey = "foreword-statement-receipts";

    public static void Record(BalanceReceipt receipt, ILogger? logger)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            var book = StatementReceiptsCodec.Decode(Preferences.Get(StoredKey, string.Empty))
                .Add(Guid.NewGuid().ToString("N"), StatementLines.Line(receipt), now);
            var recent = new StatementReceipts(book.Recent(now));
            Preferences.Set(StoredKey, StatementReceiptsCodec.Encode(recent));
            Send(Platform.AppContext, recent.Entries, logger);
        }
        catch (Exception ex)
        {
            // A courtesy list must never fail the balance that was just applied.
            logger?.LogInformation("{Line}", ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, ex.GetType().Name));
        }
    }

    private static void Send(Context context, IReadOnlyList<StatementReceipt> entries, ILogger? logger)
    {
        var installed = IsInstalled(context);
        var holds = context.CheckSelfPermission(ForewordListContract.Permission) == Permission.Granted;
        var before = ContractBroadcast.Before(installed, holds);
        if (before != ContractSendOutcome.Sent)
        {
            logger?.LogInformation("{Line}", ContractBroadcast.SendLine(Contract, before));
            return;
        }

        var intent = new Intent(ForewordListContract.Action);
        intent.SetComponent(new ComponentName(ForewordListContract.Package, ForewordListContract.Receiver));
        intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
        intent.PutExtra(ForewordListContract.SourceExtra, ForewordListContract.SourceValue);
        intent.PutExtra(ForewordListContract.IdsExtra, entries.Select(entry => entry.Id).ToArray());
        intent.PutExtra(ForewordListContract.TextsExtra, entries.Select(entry => entry.Text).ToArray());
        context.SendBroadcast(intent, ForewordListContract.Permission);
        logger?.LogInformation("{Line}", ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
    }

    private static bool IsInstalled(Context context)
    {
        try
        {
            context.PackageManager!.GetPackageInfo(ForewordListContract.Package, (PackageInfoFlags)0);
            return true;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return false;
        }
    }
}
