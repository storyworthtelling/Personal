using Codex.Domain.Post;

namespace Codex.Infrastructure.Email;

/// <summary>The flyer queue on disk, with its photos beside it. An unreadable queue is never written over: it is the only list of what is waiting.</summary>
public sealed class FlyerQueueFile(string directory)
{
    private readonly object gate = new();
    private string QueuePath => Path.Combine(directory, "queue.json");

    public string PhotoPath(string id) => Path.Combine(directory, id + ".jpg");

    /// <returns>The queue, or null when the file exists and will not read.</returns>
    public FlyerQueue? Load()
    {
        lock (gate)
        {
            return File.Exists(QueuePath) ? FlyerQueueCodec.Decode(File.ReadAllText(QueuePath)) : FlyerQueue.Empty;
        }
    }

    /// <summary>Keeps a photo and lists it. Throws when the queue cannot be read, so the share says so rather than losing the list.</summary>
    public string Add(byte[] jpeg, DateTimeOffset now)
    {
        lock (gate)
        {
            var queue = Load() ?? throw new InvalidOperationException("The flyer list cannot be read, so the photo was not added.");
            Directory.CreateDirectory(directory);
            var id = Guid.NewGuid().ToString("N");
            File.WriteAllBytes(PhotoPath(id), jpeg);
            Write(queue.Add(id, now));
            return id;
        }
    }

    public void Save(FlyerQueue queue)
    {
        lock (gate)
        {
            if (Load() is null)
            {
                throw new InvalidOperationException("The flyer list cannot be read, so it was not written over.");
            }

            Write(queue);
        }
    }

    /// <summary>Removes a flyer's photo from the disk (the queue entry is the caller's to drop).</summary>
    public void DeletePhoto(string id)
    {
        lock (gate)
        {
            var path = PhotoPath(id);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private void Write(FlyerQueue queue)
    {
        Directory.CreateDirectory(directory);
        var temporary = QueuePath + ".tmp";
        File.WriteAllText(temporary, FlyerQueueCodec.Encode(queue));
        File.Move(temporary, QueuePath, overwrite: true);
    }
}
