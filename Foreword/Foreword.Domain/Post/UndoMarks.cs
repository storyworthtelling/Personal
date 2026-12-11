using System.Text.Json;

namespace Foreword.Domain.Post;

/// <summary>What the owner marked on the Added by Post strip: which boxes, and so which of Post's changes to undo.</summary>
public static class UndoMarks
{
    /// <summary>Only Post's own lines have a box: a balance a statement set is not something a pen mark takes back.</summary>
    public static IReadOnlyList<PostAddedLine> Undoable(IEnumerable<PostAddedLine> lines) =>
        [.. lines.Where(line => line.Source == PostAddedSources.Post)];

    /// <summary>
    /// The change ids for the box numbers the reading says are marked. A number never printed, a repeat or anything that is not a
    /// whole number is ignored, and a reply of any other shape asks for nothing: an undo is only ever asked for on a clear mark.
    /// </summary>
    public static IReadOnlyList<string> Parse(string reply, ShownPostLines shown)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            if (!document.RootElement.TryGetProperty("marked", out var marked) || marked.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var ids = new List<string>();
            foreach (var item in marked.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number)
                    && number >= 1 && number <= shown.Ids.Count && !ids.Contains(shown.Ids[number - 1]))
                {
                    ids.Add(shown.Ids[number - 1]);
                }
            }

            return ids;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
