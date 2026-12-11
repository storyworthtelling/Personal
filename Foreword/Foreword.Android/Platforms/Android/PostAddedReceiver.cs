using global::Android.App;
using global::Android.Content;
using Foreword.Domain.Identity;
using Foreword.Domain.Post;
using Foreword.Infrastructure.Post;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android.Platforms.Android;

/// <summary>
/// Post's list of what it added or changed, kept for the next morning's page. Post's frozen contract
/// (<c>FocusPhone/Codex.Domain/Post/PostAdded.cs</c>): the names below are built from <see cref="ForewordIdentity"/>, and
/// RepoGuards reads both files to prove they agree. The lines are event titles, so nothing here logs them: the receipt line
/// names the contract and its version only.
/// </summary>
[BroadcastReceiver(
    Name = ForewordIdentity.PostAddedReceiver,
    Exported = true,
    Enabled = true,
    Permission = ForewordIdentity.PostAddedPermission)]
[IntentFilter([ForewordIdentity.PostAddedAction])]
public class PostAddedReceiver : BroadcastReceiver
{
    // not copy: the wire names of Post's two parallel string-array extras
    private const string IdsExtra = "ids";
    private const string TextsExtra = "texts";
    private const string SourceExtra = "source"; // absent from Post, which sent first
    private const string Contract = "post-added";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != ForewordIdentity.PostAddedAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        Say(ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Post may mean something else by its lists; reading it as v1 would be a guess
        }

        var source = intent.GetStringExtra(SourceExtra) ?? PostAddedSources.Post;
        if (!PostAddedSources.Known(source))
        {
            Say("post-added: a list from an unknown sender was dropped");
            return;
        }

        var ids = intent.GetStringArrayExtra(IdsExtra) ?? [];
        var texts = intent.GetStringArrayExtra(TextsExtra) ?? [];
        if (ids.Length != texts.Length)
        {
            Say("post-added: the two lists differ in length, so it was dropped");
            return;
        }

        try
        {
            var path = System.IO.Path.Combine(context.FilesDir!.AbsolutePath, FileName);
            new PostAddedFile(path, () => DateTimeOffset.UtcNow).Accept(source, [.. ids.Zip(texts, (id, text) => new PostAddedLine(id, text))]);
        }
        catch (Exception e)
        {
            // Never throw out of a receiver; the type only, since a message can carry a title.
            Say($"post-added: the list wasn’t kept ({e.GetType().Name})");
        }
    }

    /// <summary>The one file the receiver writes and the morning reads. Private to the app, in the same folder either way.</summary>
    public const string FileName = "post-added.json"; // not copy: a file on the phone

    private static void Say(string line) =>
        MauiLog.Current?.Write(LogSources.Contract(Contract), Microsoft.Extensions.Logging.LogLevel.Information, line, null);
}
