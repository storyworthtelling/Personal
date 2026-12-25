using Android.Content;
using Codex.Domain.Diagnostics;
using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Codex.Ui;

namespace Plate;

/// <summary>
/// Send asks where (the Plate card's approved boards 9 to 11): the camera roll as it always has, a group in Post, or
/// someone in Post. Post sends them the way a reply with a photo goes and answers how many went; the status line says where
/// they went, and what Post couldn't send goes back on the line with a dog-ear saying why and Try again.
/// </summary>
public partial class PlateActivity
{
    private const int PostSendRequest = 33;

    private const string SendPrefs = "post-send"; // not copy: a preferences file

    private const string KeepCopyKey = "keepCopy"; // not copy: a preference key

    private const string SendNoticeKey = "post-send"; // not copy: a notice key

    private PostSending? postSending;

    // A send Post couldn't finish, stated on every render (the render clears the page), until Try again or the next send.
    private DogEar.Notice? sendNotice;

    /// <summary>Where the last send through Post went, for the Darkroom's status line (board 11); null before one.</summary>
    public string? LastSent { get; private set; }

    // One send in flight: what went to Post in order, who to, and how to address it again for Try again.
    private sealed record PostSending(
        SendPlace Place, string To, bool KeepCopy, IReadOnlyList<DarkroomItem> Items, Action<Intent> Address);

    // The camera-roll copy is on until it is unticked, and stays as it was left.
    private bool KeepCopy
    {
        get => GetSharedPreferences(SendPrefs, FileCreationMode.Private)!.GetBoolean(KeepCopyKey, true);
        set => GetSharedPreferences(SendPrefs, FileCreationMode.Private)!.Edit()!.PutBoolean(KeepCopyKey, value)!.Apply();
    }

    // Board 9. The prints stay on the line behind the card; whichever way they go, they leave it then. A scan alone goes
    // on to where it was meant for.
    private void AskWhere(IReadOnlyList<DarkroomItem> items)
    {
        if (!SendWords.AsksWhere(items))
        {
            SendNow(items);
            return;
        }

        Room = Room.Restore(items);
        RenderContent();
        // Posted: from the editor this runs before OnResume, whose render would wipe a card shown now.
        content.Post(() => PostSendCards.AskWhere(this, content, items, place => Chose(place, items)));
    }

    private void Chose(SendPlace place, IReadOnlyList<DarkroomItem> items)
    {
        switch (place)
        {
            case SendPlace.CameraRoll:
                var (remaining, taken) = Room.Take(Ids(items));
                Room = remaining;
                SendNow(taken);
                RenderContent();
                break;
            case SendPlace.Group:
                ChooseGroup(items);
                break;
            case SendPlace.Person:
                ChoosePerson(items);
                break;
        }
    }

    // Board 10: Post's groups, read off the UI thread with their faces.
    private void ChooseGroup(IReadOnlyList<DarkroomItem> items) => Task.Run(() =>
    {
        var groups = ReadGroups();
        var photos = groups is null ? new Dictionary<string, Android.Graphics.Bitmap>() : PostSendCards.FacePhotos(groups, new Rolodex(this));
        RunOnUiThread(() =>
        {
            if (groups is null)
            {
                ShowSendNotice(new DogEar.Notice(SendWords.NotSent(SendWords.Sendable(items).Count, "a group"), SendWords.NoPost, PaperTheme.ProblemMark));
                return;
            }
            PostSendCards.ChooseGroup(this, content, groups, photos, KeepCopy, (group, keep) =>
            {
                KeepCopy = keep;
                Hand(items, SendPlace.Group, group.Title, keep,
                    intent => intent.PutExtra(PostSend.ConversationExtra, group.ConversationId));
            });
        });
    });

    // "Find them in the Rolodex": the address book's people, and their first number.
    private void ChoosePerson(IReadOnlyList<DarkroomItem> items)
    {
        var rolodex = new Rolodex(this);
        var people = rolodex.People().Select(person => new PickablePerson(person.Id, person.Name)).ToList();
        FaceNameChooser.Show(this, content, people, null, chosen =>
        {
            var numbers = rolodex.NumbersFor(chosen.ContactId);
            if (numbers.Count == 0)
            {
                ShowSendNotice(new DogEar.Notice(
                    SendWords.NotSent(SendWords.Sendable(items).Count, chosen.Name), $"{chosen.Name} {SendWords.NoNumber}", PaperTheme.ProblemMark));
                return;
            }
            Hand(items, SendPlace.Person, chosen.Name, KeepCopy, intent => intent.PutExtra(PostSend.ToExtra, numbers[0]));
        }, SendWords.PersonHeading);
    }

    // The groups Post lists; null when Post isn't there to ask or refuses.
    private IReadOnlyList<PostGroup>? ReadGroups()
    {
        try
        {
            using var cursor = ContentResolver!.Query(Android.Net.Uri.Parse(PostSend.GroupsUri)!, null, null, null, null);
            if (cursor is null)
            {
                return null;
            }
            var zone = TimeZoneInfo.Local;
            var groups = new List<PostGroup>();
            while (cursor.MoveToNext())
            {
                groups.Add(Codex.Domain.Post.PlateGroups.Read(
                    cursor.GetString(cursor.GetColumnIndexOrThrow(PostSend.ConversationColumn)) ?? string.Empty,
                    cursor.GetString(cursor.GetColumnIndexOrThrow(PostSend.TitleColumn)) ?? string.Empty,
                    cursor.GetString(cursor.GetColumnIndexOrThrow(PostSend.MembersColumn)),
                    cursor.GetString(cursor.GetColumnIndexOrThrow(PostSend.NumbersColumn)),
                    cursor.GetLong(cursor.GetColumnIndexOrThrow(PostSend.LastActiveColumn)),
                    zone));
            }
            return PostGroups.Newest(groups.Where(group => group.ConversationId.Length > 0));
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "Couldn’t read Post’s groups", e); // not copy: a log line
            return null;
        }
    }

    // Takes the prints off the line, copies them to the outbox Post may read, and starts Post's send.
    private void Hand(IReadOnlyList<DarkroomItem> items, SendPlace place, string to, bool keepCopy, Action<Intent> address)
    {
        var (remaining, taken) = Room.Take(Ids(items));
        Room = remaining;
        foreach (var scan in taken.Where(item => item.Kind == DarkroomKind.Scan))
        {
            RetryScan(scan);
        }

        var sendable = SendWords.Sendable(taken);
        if (sendable.Count == 0)
        {
            RenderContent();
            return;
        }

        LastSent = SendWords.Sending(sendable.Count, to);
        RenderContent();
        ClearSendNotice();

        Task.Run(() =>
        {
            List<Android.Net.Uri> streams;
            try
            {
                streams = Outbox(sendable);
            }
            catch (Exception e)
            {
                HeadLog.Quiet("Plate", "Couldn’t make the copies for Post", e); // not copy: a log line
                RunOnUiThread(() => Returned(new PostSending(place, to, keepCopy, sendable, address), 0, "Plate couldn’t make the copies to hand over."));
                return;
            }

            RunOnUiThread(() =>
            {
                var send = new PostSending(place, to, keepCopy, sendable, address);
                var intent = new Intent(Intent.ActionSendMultiple);
                intent.SetClassName(PolicyContext.CommunicationPackage, PostSend.Activity);
                intent.SetType(sendable.All(item => item.Kind != DarkroomKind.Video) ? "image/*" : "*/*"); // not copy: MIME types
                var clip = ClipData.NewUri(ContentResolver, "Plate", streams[0])!; // not copy: a clip label
                foreach (var stream in streams.Skip(1))
                {
                    clip.AddItem(new ClipData.Item(stream));
                }
                intent.ClipData = clip;
                intent.AddFlags(ActivityFlags.GrantReadUriPermission);
                intent.PutExtra(PostSend.VersionExtra, PostSend.Version);
                address(intent);

                postSending = send;
                try
                {
                    StartActivityForResult(intent, PostSendRequest);
                }
                catch (ActivityNotFoundException)
                {
                    postSending = null;
                    Returned(send, 0, SendWords.NoPost);
                }
                catch (Java.Lang.SecurityException)
                {
                    postSending = null;
                    Returned(send, 0, SendWords.NoPost);
                }
            });
        });
    }

    // One send's copies, in the cache folder the outbox provider shares; the last send's are cleared first.
    private List<Android.Net.Uri> Outbox(IReadOnlyList<DarkroomItem> items)
    {
        var folder = new Java.IO.File(CacheDir, OutboxProvider.Folder);
        if (folder.Exists())
        {
            foreach (var old in folder.ListFiles() ?? [])
            {
                old.Delete();
            }
        }
        folder.Mkdirs();

        var streams = new List<Android.Net.Uri>();
        foreach (var item in items)
        {
            var copy = new Java.IO.File(folder, item.Id);
            System.IO.File.Copy(DarkroomFiles.FileFor(item).AbsolutePath!, copy.AbsolutePath!, overwrite: true);
            streams.Add(AndroidX.Core.Content.FileProvider.GetUriForFile(this, OutboxProvider.Authority(this), copy)!);
        }
        return streams;
    }

    private void PostSendReturned(Android.App.Result resultCode, Intent? data)
    {
        if (postSending is not { } send)
        {
            return;
        }
        postSending = null;
        var sent = Math.Clamp(data?.GetIntExtra(PostSend.SentExtra, 0) ?? 0, 0, send.Items.Count);
        var problem = resultCode == Android.App.Result.Ok && sent == send.Items.Count ? null : SendWords.Why(data?.GetStringExtra(PostSend.ProblemExtra));
        Returned(send, sent, problem);
    }

    // What went is copied to the camera roll if the tick was on, else let go; what didn't goes back on the line.
    private void Returned(PostSending send, int sent, string? problem)
    {
        var went = send.Items.Take(sent).ToList();
        var left = send.Items.Skip(sent).ToList();
        if (went.Count > 0)
        {
            if (send.KeepCopy)
            {
                SendNow(went);
            }
            else
            {
                Forget(went);
            }
        }
        HeadLog.Info("Plate", PlateLogLines.ToPost(send.Place, went.Count, send.Items.Count, send.KeepCopy && went.Count > 0));

        LastSent = went.Count > 0 ? SendWords.Sent(went.Count, send.To) : null;
        if (left.Count > 0)
        {
            Room = Room.Restore(left);
        }
        RenderContent();

        if (left.Count == 0)
        {
            return;
        }
        var retry = send with { Items = left };
        ShowSendNotice(new DogEar.Notice(
            SendWords.NotSent(left.Count, send.To), SendWords.Why(problem), PaperTheme.ProblemMark, "Try again",
            () =>
            {
                ClearSendNotice();
                Hand(retry.Items, retry.Place, retry.To, retry.KeepCopy, retry.Address);
            }));
    }

    // Posted, as the delete's undo is: a result lands before OnResume's render, which would wipe it.
    private void ShowSendNotice(DogEar.Notice notice)
    {
        sendNotice = notice;
        content.Post(StateSendNotice);
    }

    private void ClearSendNotice()
    {
        sendNotice = null;
        StateSendNotice();
    }

    private void StateSendNotice() => DogEar.SetNotice(this, content, SendNoticeKey, sendNotice);

    private static HashSet<string> Ids(IReadOnlyList<DarkroomItem> items) =>
        items.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
}
