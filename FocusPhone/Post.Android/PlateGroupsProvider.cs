using Android.Content;
using Android.Database;
using Codex.Domain.Plate;
using Codex.Domain.Post;
using Codex.Ui;

namespace Post;

/// <summary>
/// The groups Post knows, read-only, for Plate's group card (the Plate card's board 10): one row of
/// <see cref="PostSend.Columns"/> a group, the newest first. Only a holder of <see cref="PostSend.Permission"/>, declared at
/// signature level, may read it. Names and numbers stay on the phone: Plate shows them and hands the chosen group back
/// to <see cref="PlateSendActivity"/> by its conversation.
/// </summary>
[ContentProvider(
    [PostSend.GroupsAuthority],
    Name = "com.storyworthtelling.focusphone.communication.PlateGroupsProvider",
    Exported = true,
    ReadPermission = PostSend.Permission)]
public class PlateGroupsProvider : ContentProvider
{
    private const string Tag = "PlateGroups"; // not copy: a log source

    public override bool OnCreate() => true;

    public override ICursor? Query(Android.Net.Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        var context = Context!;
        var cursor = new MatrixCursor(PostSend.Columns.ToArray());
        try
        {
            var zone = TimeZoneInfo.Local;
            var groups = PostGroups.Newest(PlateGroups.From(
                KnownConversationStore.Load(context),
                GroupNameStore.Load(context),
                key => ContactNameResolver.DisplayName(context, key),
                zone));
            foreach (var group in groups)
            {
                cursor.AddRow(new Java.Lang.Object[]
                {
                    new Java.Lang.String(group.ConversationId),
                    new Java.Lang.String(group.Title),
                    new Java.Lang.String(PostSend.Join(group.Members)),
                    new Java.Lang.String(PostSend.Join(group.Numbers)),
                    new Java.Lang.Long(PlateGroups.Stamp(group.LastActive, zone)),
                });
            }
            HeadLog.Info(Tag, $"Plate read {groups.Count} groups"); // not copy: a log line
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, "Couldn’t list the groups for Plate", e); // not copy: a log line
        }
        return cursor;
    }

    public override string? GetType(Android.Net.Uri uri) => "vnd.android.cursor.dir/vnd.storyworthtelling.post.group"; // not copy: a MIME type

    public override Android.Net.Uri? Insert(Android.Net.Uri uri, ContentValues? values) =>
        throw new Java.Lang.UnsupportedOperationException("Post's group list is read-only."); // not copy: an exception

    public override int Delete(Android.Net.Uri uri, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException("Post's group list is read-only."); // not copy: an exception

    public override int Update(Android.Net.Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) =>
        throw new Java.Lang.UnsupportedOperationException("Post's group list is read-only."); // not copy: an exception
}
