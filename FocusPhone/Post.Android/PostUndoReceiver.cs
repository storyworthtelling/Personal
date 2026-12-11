using Android.App;
using Android.Content;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Foreword's request to take back changes the owner marked on the morning page. The contract is Post's frozen
/// <see cref="PostUndoContract"/>; only a signed suite app can send it. The ids are Post's own change ids and a change no longer in
/// the book is simply not found, so a stale or forged id undoes nothing. The log says how many were taken back, never which.
/// </summary>
[BroadcastReceiver(
    Name = PostUndoContract.Receiver,
    Exported = true,
    Enabled = true,
    Permission = PostUndoContract.Permission)]
[IntentFilter([PostUndoContract.Action])]
public class PostUndoReceiver : BroadcastReceiver
{
    private const string Contract = "post-undo";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != PostUndoContract.Action)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Foreword may mean something else by its request
        }

        var ids = PostUndoRequest.Clean(intent.GetStringArrayExtra(PostUndoContract.IdsExtra) ?? []);
        if (ids.Count == 0)
        {
            return;
        }

        // GoAsync keeps the process alive until the calendar calls finish: a bare continuation would not outlive the broadcast.
        RunAsync(context.ApplicationContext!, ids, GoAsync());
    }

    private static async void RunAsync(Context context, IReadOnlyList<string> ids, PendingResult? pending)
    {
        try
        {
            var events = await PostEvents.OpenAsync(context);
            if (events is null)
            {
                HeadLog.Info(LogSources.Contract(Contract), "post-undo: the calendars could not be opened, so nothing was taken back");
                return;
            }

            var undone = await events.UndoAsync(ids);
            HeadLog.Info(LogSources.Contract(Contract), $"post-undo: {undone} of {ids.Count} taken back");

            // The list Foreword prints no longer carries what was taken back.
            PostAddedCourier.Send(context, DateTimeOffset.UtcNow);
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), $"post-undo: failed ({e.GetType().Name})");
        }
        finally
        {
            pending?.Finish();
        }
    }
}
