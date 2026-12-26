using global::Android.App;
using global::Android.Content;
using Foreword.Domain.ComingUp;
using Foreword.Domain.Identity;
using Foreword.Infrastructure.ComingUp;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android.Platforms.Android;

/// <summary>
/// Post's list of slips to sign and things to bring, kept for the morning's look at what is coming up. Post's frozen contract
/// (<c>FocusPhone/Codex.Domain/Post/PostAsks.cs</c>), which RepoGuards reads beside <see cref="ForewordIdentity"/>. The lines are
/// what the owner's mail says, so nothing here logs them.
/// </summary>
[BroadcastReceiver(
    Name = ForewordIdentity.PostAsksReceiver,
    Exported = true,
    Enabled = true,
    Permission = ForewordIdentity.PostAsksPermission)]
[IntentFilter([ForewordIdentity.PostAsksAction])]
public class PostAsksReceiver : BroadcastReceiver
{
    private const string Contract = "post-asks"; // not copy: the contract's name in the log

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != ForewordIdentity.PostAsksAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        Say(ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return;
        }

        try
        {
            if (PostAsks.Read(intent.GetStringExtra(ForewordIdentity.PostAsksExtra)) is not { } asks)
            {
                Say("post-asks: the list wouldn’t read, so the last one stands");
                return;
            }

            new PostAsksFile(System.IO.Path.Combine(context.FilesDir!.AbsolutePath, PostAsksFile.FileName)).Replace(asks);
        }
        catch (Exception e)
        {
            // Never throw out of a receiver; the type only, since a message can carry a line.
            Say($"post-asks: the list wasn’t kept ({e.GetType().Name})");
        }
    }

    private static void Say(string line) =>
        MauiLog.Current?.Write(LogSources.Contract(Contract), Microsoft.Extensions.Logging.LogLevel.Information, line, null);
}
