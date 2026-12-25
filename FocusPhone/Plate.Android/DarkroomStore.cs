using Android.Content;
using Codex.Domain.Plate;

namespace Plate;

/// <summary>
/// Where the Darkroom lives on the phone: an index in this head's own preferences, and the
/// pictures themselves in app-private storage.
///
/// <para><b>Private on purpose.</b> Nothing in the Darkroom has been backed up — it goes
/// when the owner sends it, and not before. Writing captures into MediaStore at the shutter
/// would put them straight into Google Photos and there would be nothing left to choose
/// between, which is the whole point of the room.</para>
///
/// <para>That means Plate holds the only copy until the owner acts. It is the cost they
/// accepted knowingly, and it is why the index is written on every change rather than at
/// some convenient later moment.</para>
/// </summary>
public sealed class DarkroomStore
{
    private const string PreferencesName = "darkroom";
    private const string RoomKey = "room";
    private const string Folder = "darkroom";

    private readonly Context context;
    private readonly ISharedPreferences preferences;

    public DarkroomStore(Context context)
    {
        this.context = context;
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
    }

    public Darkroom Load() => DarkroomCodec.Read(preferences.GetString(RoomKey, null));

    // Commit, not Apply: the room is the only record of which pictures are here, and an asynchronous write a
    // crash can cut short is how a photo ended up in the folder with nothing listing it (error-handling §18).
    public void Save(Darkroom room) =>
        preferences.Edit()!.PutString(RoomKey, DarkroomCodec.Write(room))!.Commit();

    /// <summary>
    /// The room, with any picture in the folder that it does not list put back (<see cref="DarkroomSweep"/>), and
    /// saved again when the sweep found one. Called once at startup.
    /// </summary>
    public Darkroom LoadSwept() => Sweep(Load());

    /// <summary>
    /// The room with any picture in the folder that it does not list put back, saved again when there was one: a
    /// crash's leftover, or a picture Post sent while Plate was running (Phase 2, release 1). The same room when the
    /// folder holds nothing new.
    /// </summary>
    public Darkroom Sweep(Darkroom room)
    {
        var files = Directory().ListFiles() ?? [];
        var swept = DarkroomSweep.Recover(room, files
            .Where(file => file.IsFile)
            .Select(file => new SweptFile(file.Name!, DateTimeOffset.FromUnixTimeMilliseconds(file.LastModified()).LocalDateTime)),
            Load());
        if (!ReferenceEquals(swept, room))
        {
            Save(swept);
            Android.Util.Log.Warn("Plate", $"The Darkroom sweep put back {swept.Items.Count - room.Items.Count} unlisted pictures or videos.");
        }

        return swept;
    }

    /// <summary>The folder the pictures sit in, made if it is not there yet.</summary>
    public Java.IO.File Directory()
    {
        var directory = new Java.IO.File(context.FilesDir, Folder);
        if (!directory.Exists())
        {
            directory.Mkdirs();
        }
        return directory;
    }

    /// <summary>A new, unused file for a capture. The name is the item's id.</summary>
    public Java.IO.File NewFile(string extension) =>
        new(Directory(), $"{DateTime.Now:yyyyMMdd_HHmmss_fff}.{extension}");

    /// <summary>A new burst's name: no file of its own, only what its frames are named after.</summary>
    public static string NewBurstId() => $"burst_{DateTime.Now:yyyyMMdd_HHmmss_fff}";

    /// <summary>The file for frame <paramref name="index"/> of a burst (from zero), named after the burst.</summary>
    public Java.IO.File BurstFrame(string burstId, int index) => new(Directory(), $"{burstId}_{index + 1:00}.jpg");

    public Java.IO.File FileFor(DarkroomItem item) => new(Directory(), item.Id);

    /// <summary>A file in the room's folder by its name, such as one of a burst's frames.</summary>
    public Java.IO.File FileNamed(string name) => new(Directory(), name);

    /// <summary>
    /// Removes the bytes. Called only once an undo can no longer put the item back — a
    /// delete the owner can still take back must not have thrown the picture away already.
    /// </summary>
    public void Forget(DarkroomItem item)
    {
        foreach (var name in item.Files)
        {
            Forget(name);
        }
    }

    /// <summary>Removes one file by its name, as a burst's frame the owner didn't keep.</summary>
    public void Forget(string name)
    {
        var file = FileNamed(name);
        if (file.Exists())
        {
            file.Delete();
        }
    }
}
