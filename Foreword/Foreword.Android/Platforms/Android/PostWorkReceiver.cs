using global::Android.App;
using global::Android.Content;
using Foreword.Domain.Identity;
using Foreword.Domain.Post;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android.Platforms.Android;

/// <summary>
/// A message Post turned into a task or a chore (Release 2, the owner's approved boards 8 and 9). Post's frozen contract
/// (<c>FocusPhone/Codex.Domain/Post/MessageWork.cs</c>): the names below are built from <see cref="ForewordIdentity"/>, and
/// RepoGuards reads both files to prove they agree. The broadcast is ordered: the answer is OK once the task is on this phone's
/// list or the chore on the shared one, which is what lets Post say it was added. A task already kept under the same id is
/// left as the owner may have changed it and answered OK. The words are never logged; the lines name the contract only.
/// </summary>
[BroadcastReceiver(
    Name = ForewordIdentity.PostWorkReceiver,
    Exported = true,
    Enabled = true,
    Permission = ForewordIdentity.PostWorkPermission)]
[IntentFilter([ForewordIdentity.PostWorkAction])]
public class PostWorkReceiver : BroadcastReceiver
{
    // not copy: the wire names of Post's extras
    private const string IdExtra = "id";
    private const string KindExtra = "kind";
    private const string TitleExtra = "title";
    private const string DayExtra = "day";
    private const string BandExtra = "band";
    private const string MinutesExtra = "minutes";
    private const string Contract = "post-work";

    // The chore file's own copy is on the phone; a save is a local write, well inside a receiver's ten seconds.
    private static readonly TimeSpan ChoreBudget = TimeSpan.FromSeconds(8);

    public override void OnReceive(Context? context, Intent? intent)
    {
        ResultCode = Result.Canceled;
        if (context is null || intent?.Action != ForewordIdentity.PostWorkAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        Say(ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return;
        }

        var minutes = intent.GetIntExtra(MinutesExtra, 0);
        var work = PostWork.Read(
            intent.GetStringExtra(IdExtra),
            intent.GetStringExtra(KindExtra),
            intent.GetStringExtra(TitleExtra),
            intent.GetStringExtra(DayExtra),
            intent.GetStringExtra(BandExtra),
            minutes > 0 ? minutes : null);
        if (work is null)
        {
            Say("post-work: a piece of work missing a part was dropped");
            return;
        }

        if (work.Kind == PostWorkKind.Task)
        {
            try
            {
                var store = new TaskStore();
                var task = PostWork.TaskFor(work);
                if (store.All().All(kept => kept.Id != task.Id))
                {
                    store.Save(task);
                }
                ResultCode = Result.Ok;
                Say("post-work: a task kept");
            }
            catch (Exception e)
            {
                Say($"post-work: the task wasn’t kept ({e.GetType().Name})");
            }
            return;
        }

        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                using var budget = new CancellationTokenSource(ChoreBudget);
                var file = ChoreAccess.File;
                var chore = PostWork.ChoreFor(work);
                var book = await file.ReadAsync(budget.Token);
                if (book.Chores.All(kept => kept.Id != chore.Id))
                {
                    await file.SaveAsync(chore, budget.Token);
                }
                pending!.ResultCode = Result.Ok;
                Say("post-work: a chore kept");
                _ = ChoreAccess.SyncAfterEditAsync();
            }
            catch (Exception e)
            {
                Say($"post-work: the chore wasn’t kept ({e.GetType().Name})");
            }
            finally
            {
                pending!.Finish();
            }
        });
    }

    private static void Say(string line) =>
        MauiLog.Current?.Write(LogSources.Contract(Contract), Microsoft.Extensions.Logging.LogLevel.Information, line, null);
}
