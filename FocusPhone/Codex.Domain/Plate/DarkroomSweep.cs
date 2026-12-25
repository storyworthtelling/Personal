namespace Codex.Domain.Plate;

/// <summary>A file found in Plate's private Darkroom folder, and when it was last written.</summary>
public sealed record SweptFile(string Name, DateTime LastModified);

/// <summary>
/// Puts back what a crash left behind (error-handling §18). The Darkroom holds the only copy of each photo, and
/// the row naming a capture is written after the picture is: a process killed in between left the picture in the
/// folder where nothing showed it. A picture the room does not list comes back as a photo dated by its file.
/// A picture the owner deleted whose undo window a crash cut short comes back too, which is the right side to err
/// on when the alternative is losing the only copy of a photo.
/// </summary>
public static class DarkroomSweep
{
    private static readonly string[] PictureExtensions = [".jpg", ".jpeg"];

    private static readonly string[] VideoExtensions = [.. DarkroomIntake.VideoExtensions.Select(extension => "." + extension)];

    public static Darkroom Recover(Darkroom room, IEnumerable<SweptFile> files) => Recover(room, files, Darkroom.Empty);

    /// <summary>
    /// The same, taking what <paramref name="stored"/> (the listing on disk) knows about a file the room in memory
    /// doesn't list: Post writes an arrival there while a running Plate holds its own room, and the listing carries a
    /// video's length and who sent it, which a file alone doesn't.
    /// </summary>
    public static Darkroom Recover(Darkroom room, IEnumerable<SweptFile> files, Darkroom stored)
    {
        // A burst is known by each of its frames too, so its files bring the burst back once rather than as pictures.
        var known = new Dictionary<string, DarkroomItem>(StringComparer.Ordinal);
        foreach (var item in stored.Items)
        {
            foreach (var name in item.Files.Append(item.Id))
            {
                known.TryAdd(name, item);
            }
        }
        var listed = room.Items.SelectMany(item => item.Files.Append(item.Id)).ToHashSet(StringComparer.Ordinal);
        var recovered = room;
        foreach (var file in files)
        {
            if (listed.Contains(file.Name))
            {
                continue;
            }

            if (known.TryGetValue(file.Name, out var entry))
            {
                recovered = recovered.Add(entry);
                listed.UnionWith(entry.Files);
                continue;
            }

            if (PictureExtensions.Any(extension => file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            {
                recovered = recovered.Add(DarkroomItem.Photo(file.Name, file.LastModified));
            }
            else if (VideoExtensions.Any(extension => file.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            {
                // Its length isn't on record; the tile shows none rather than a guess.
                recovered = recovered.Add(DarkroomItem.Video(file.Name, file.LastModified, TimeSpan.Zero));
            }
        }

        return recovered;
    }
}
