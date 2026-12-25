using Android.App;
using Android.Content;
using Android.OS;
using Codex.Domain.Plate;
using Codex.Domain.Post;
using Codex.Ui;

namespace Post;

/// <summary>
/// Pictures and videos from Plate's Darkroom, sent to a group or a person (the Plate card's approved boards 9 to 11). Behind
/// its own door: only a holder of <see cref="PostSend.Permission"/>, declared at signature level, may start it, by its
/// registered name <see cref="PostSend.Activity"/>. It draws nothing. Each picture goes the way a reply with a photo goes
/// (<see cref="TextCourier.DeliverMedia"/>: into the group's Messages conversation, else one MMS), in order, stopping at the
/// first that doesn't; the answer says how many went and, if not all, why.
/// </summary>
[Activity(
    Name = PostSend.Activity,
    Label = "Post",
    Exported = true,
    NoHistory = true,
    Permission = PostSend.Permission,
    Theme = "@android:style/Theme.Translucent.NoTitleBar")]
public class PlateSendActivity : Activity
{
    private const string Tag = "PlateSend"; // not copy: a log source

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        var version = Intent?.GetIntExtra(PostSend.VersionExtra, 0) ?? 0;
        var streams = Streams(Intent);
        if (!PostSend.Reads(version) || streams.Count == 0)
        {
            HeadLog.Warn(Tag, $"Refused a send from Plate: version {version}, {streams.Count} streams"); // not copy: a log line
            Answer(0, "Post couldn’t read what Plate sent.");
            return;
        }

        if (Target(Intent) is not { } target)
        {
            HeadLog.Warn(Tag, "Refused a send from Plate: no group or number Post knows"); // not copy: a log line
            Answer(0, "Post doesn’t know that group any more. Open Post once, then try again.");
            return;
        }

        Task.Run(() =>
        {
            var sent = 0;
            string? problem = null;
            foreach (var (stream, index) in streams.Select((stream, index) => (stream, index)))
            {
                TextDelivery delivery;
                try
                {
                    var mime = ContentResolver!.GetType(stream) ?? Intent?.Type ?? "image/jpeg"; // not copy: a MIME type
                    using var input = ContentResolver.OpenInputStream(stream)
                        ?? throw new InvalidOperationException("Plate's picture couldn't be opened."); // not copy: an exception
                    using var bytes = new MemoryStream();
                    input.CopyTo(bytes);
                    var part = new MmsOutboundPart(FileName(index, mime), mime, bytes.ToArray());
                    delivery = TextCourier.DeliverMedia(this, target.Recipients, target.ConversationId, part, TextSending.FromTapGroup);
                }
                catch (Exception e)
                {
                    HeadLog.Quiet(Tag, "A picture from Plate didn't go", e); // not copy: a log line
                    delivery = new TextDelivery(TextSendPath.GroupMms, BridgeTried: false, e);
                }

                if (TextDeliveryNotice.Problem(delivery) is { } notice)
                {
                    problem = notice.Detail;
                    break;
                }
                sent++;
            }

            HeadLog.Info(Tag, $"From Plate: {sent} of {streams.Count} sent{(problem is null ? string.Empty : ", then stopped")}"); // not copy: a log line
            RunOnUiThread(() =>
            {
                if (sent > 0)
                {
                    Syncs.After(this, PostAction.Sent);
                }
                Answer(sent, problem);
            });
        });
    }

    // The group's conversation as Post knows it, or a person's number.
    private ForwardTarget? Target(Intent? intent)
    {
        var conversation = intent?.GetStringExtra(PostSend.ConversationExtra);
        if (!string.IsNullOrEmpty(conversation))
        {
            return KnownConversationStore.Load(this).Find(conversation) is { } group && BridgeMessageMapper.IsGroup(group)
                ? MediaForward.ToGroup(group)
                : null;
        }
        var to = intent?.GetStringExtra(PostSend.ToExtra)?.Trim();
        return string.IsNullOrEmpty(to) ? null : MediaForward.ToPerson([to]);
    }

    private static List<Android.Net.Uri> Streams(Intent? intent)
    {
        var streams = new List<Android.Net.Uri>();
        if (intent?.ClipData is { } clip)
        {
            for (var i = 0; i < clip.ItemCount; i++)
            {
                if (clip.GetItemAt(i)?.Uri is { } uri)
                {
                    streams.Add(uri);
                }
            }
        }
        return streams;
    }

    private static string FileName(int index, string mime) =>
        $"plate_{index + 1}.{(mime.StartsWith("video/", StringComparison.Ordinal) ? DarkroomIntake.VideoExtension(mime) : "jpg")}"; // not copy: a file name

    private void Answer(int sent, string? problem)
    {
        var answer = new Intent().PutExtra(PostSend.SentExtra, sent);
        if (problem is not null)
        {
            answer.PutExtra(PostSend.ProblemExtra, problem);
        }
        SetResult(problem is null ? Result.Ok : Result.Canceled, answer);
        Finish();
    }
}
