using Android.Content;
using Android.Runtime;

namespace Plate;

/// <summary>
/// Hands Post the pictures of one send (the Plate card's boards 9 to 11): a provider URI grants Post read access to exactly
/// the copies named, for as long as its send screen lives, where a file path would be refused. Scoped by
/// <c>outbox_paths.xml</c> to the cache's <c>post-outbox</c> folder and the last
/// scanned book made (<c>made-books</c>), never the Darkroom.
/// </summary>
[ContentProvider(
    ["${applicationId}.outbox"],
    Name = Codex.Domain.Policy.PolicyContext.PlatePackage + ".OutboxProvider",
    Exported = false,
    GrantUriPermissions = true)]
[MetaData("android.support.FILE_PROVIDER_PATHS", Resource = "@xml/outbox_paths")]
public class OutboxProvider : AndroidX.Core.Content.FileProvider
{
    public const string Folder = "post-outbox"; // not copy: a folder name
    public const string BooksFolder = "made-books"; // not copy: a folder name

    public OutboxProvider()
    {
    }

    protected OutboxProvider(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer)
    {
    }

    public static string Authority(Context context) => context.PackageName + ".outbox"; // not copy: an authority
}
