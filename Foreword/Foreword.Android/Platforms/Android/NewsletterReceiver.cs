using global::Android.App;
using global::Android.Content;
using Foreword.Domain.Brief;
using Foreword.Domain.Identity;
using Foreword.Infrastructure.Post;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android.Platforms.Android;

/// <summary>
/// Post's newsletters, kept for the next morning brief (Phase 2, release 1). Post's frozen contract
/// (<c>FocusPhone/Codex.Domain/Post/NewsletterHandoff.cs</c>): the names below are built from <see cref="ForewordIdentity"/>,
/// and RepoGuards reads both files to prove they agree. The broadcast is ordered: the answer is OK once the newsletter is on
/// the shelf, which is what lets Post file it. A newsletter's words are never logged; the lines name the contract only.
/// </summary>
[BroadcastReceiver(
    Name = ForewordIdentity.NewsletterReceiver,
    Exported = true,
    Enabled = true,
    Permission = ForewordIdentity.NewsletterPermission)]
[IntentFilter([ForewordIdentity.NewsletterAction])]
public class NewsletterReceiver : BroadcastReceiver
{
    // not copy: the wire names of Post's extras
    private const string IdExtra = "id";
    private const string TitleExtra = "title";
    private const string FromExtra = "from";
    private const string ReceivedExtra = "received";
    private const string BodyExtra = "body";
    private const string Contract = "newsletters";

    /// <summary>The one file the receiver writes and the morning reads.</summary>
    public const string FileName = "newsletters.json"; // not copy: a file on the phone

    public override void OnReceive(Context? context, Intent? intent)
    {
        ResultCode = Result.Canceled;
        if (context is null || intent?.Action != ForewordIdentity.NewsletterAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        Say(ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Post may mean something else; Post keeps the newsletter and offers it again
        }

        var id = intent.GetStringExtra(IdExtra);
        var title = intent.GetStringExtra(TitleExtra);
        var from = intent.GetStringExtra(FromExtra);
        var body = intent.GetStringExtra(BodyExtra);
        var received = intent.GetLongExtra(ReceivedExtra, 0);
        if (string.IsNullOrEmpty(id) || title is null || from is null || string.IsNullOrWhiteSpace(body) || received <= 0)
        {
            Say("newsletters: a newsletter missing a part was dropped");
            return;
        }

        try
        {
            var path = System.IO.Path.Combine(context.FilesDir!.AbsolutePath, FileName);
            new NewsletterFile(path, () => DateTimeOffset.UtcNow)
                .Accept(new Newsletter(id, title, from, DateTimeOffset.FromUnixTimeMilliseconds(received), body));
            ResultCode = Result.Ok;
        }
        catch (Exception e)
        {
            // Never throw out of a receiver; the type only, since a message can carry the newsletter's words.
            Say($"newsletters: the newsletter wasn’t kept ({e.GetType().Name})");
        }
    }

    private static void Say(string line) =>
        MauiLog.Current?.Write(LogSources.Contract(Contract), Microsoft.Extensions.Logging.LogLevel.Information, line, null);
}
