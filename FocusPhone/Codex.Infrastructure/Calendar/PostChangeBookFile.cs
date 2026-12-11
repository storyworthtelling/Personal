using Codex.Domain.Post;

namespace Codex.Infrastructure.Calendar;

/// <summary>
/// Post's change book on disk. A file that exists but will not read is never written over: the
/// book is the only record of what Post wrote to the calendars, so losing it loses every undo.
/// </summary>
public sealed class PostChangeBookFile
{
    private readonly string path;
    private readonly object gate = new();

    public PostChangeBookFile(string path) => this.path = path;

    /// <summary>The stored book, or an empty one when there is none. <paramref name="readable"/> is false for a file that exists and will not read.</summary>
    public PostChangeBook Load(out bool readable)
    {
        lock (gate)
        {
            readable = true;
            if (!File.Exists(path))
            {
                return PostChangeBook.Empty;
            }

            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                return PostChangeBook.Empty;
            }

            try
            {
                return System.Text.Json.JsonSerializer.Deserialize<PostChangeBook>(text) ?? PostChangeBook.Empty;
            }
            catch (System.Text.Json.JsonException)
            {
                readable = false;
                return PostChangeBook.Empty;
            }
        }
    }

    /// <summary>Writes the book through a temporary file, refusing when the file already there is unreadable.</summary>
    public void Save(PostChangeBook book)
    {
        lock (gate)
        {
            Load(out var readable);
            if (!readable)
            {
                throw new InvalidOperationException("The change book on disk cannot be read, so it was not written over.");
            }

            var temporary = path + ".tmp";
            File.WriteAllText(temporary, PostChangeBookCodec.Encode(book));
            File.Move(temporary, path, overwrite: true);
        }
    }
}
