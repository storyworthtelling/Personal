using System.Text.Json;

namespace Storyworthtelling.Remarkable.Ink;

/// <summary>
/// Which printed page each of a document's page ids stands for, read from its <c>.content</c> file: the current layout
/// (<c>cPages</c>, each page pointing at the PDF page it shows) or the older one (<c>pages</c>, with an optional redirection
/// list). A page that shows none is a sheet added on the tablet.
/// </summary>
public sealed class PageMap
{
    private readonly Dictionary<string, int?> pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> deleted = new(StringComparer.OrdinalIgnoreCase);

    private PageMap()
    {
    }

    public bool IsDeleted(string id) => deleted.Contains(id);

    /// <summary>True when the document has this page; <paramref name="printed"/> is the PDF page it shows, counted from 0, or null for an added sheet.</summary>
    public bool TryFind(string id, out int? printed) => pages.TryGetValue(id, out printed);

    public static PageMap Read(string content)
    {
        var map = new PageMap();
        try
        {
            using var json = JsonDocument.Parse(content);
            var root = json.RootElement;
            if (root.TryGetProperty("cPages", out var current) && current.TryGetProperty("pages", out var listed) && listed.ValueKind == JsonValueKind.Array)
            {
                foreach (var page in listed.EnumerateArray())
                {
                    var id = page.GetProperty("id").GetString() ?? string.Empty;
                    if (Number(page, "deleted") is not (null or 0))
                    {
                        map.deleted.Add(id);
                    }
                    else
                    {
                        map.pages[id] = Number(page, "redir");
                    }
                }
            }
            else if (root.TryGetProperty("pages", out var older) && older.ValueKind == JsonValueKind.Array)
            {
                var redirected = root.TryGetProperty("redirectionPageMap", out var redirection) && redirection.ValueKind == JsonValueKind.Array
                    ? redirection.EnumerateArray().Select(page => page.GetInt32()).ToList()
                    : [];
                var index = 0;
                foreach (var page in older.EnumerateArray())
                {
                    var printed = index < redirected.Count ? redirected[index] : index;
                    map.pages[page.GetString() ?? string.Empty] = printed < 0 ? null : printed;
                    index++;
                }
            }
        }
        catch (Exception unread) when (unread is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new InkUnreadableException("the document’s page list could not be read", unread);
        }

        return map.pages.Count > 0 ? map : throw new InkUnreadableException("the document’s page list is empty");
    }

    // The tablet writes each value with the time it was set: {"timestamp":"1:2","value":3}.
    private static int? Number(JsonElement page, string name) =>
        page.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Object && field.TryGetProperty("value", out var value)
            ? value.GetInt32()
            : null;
}
