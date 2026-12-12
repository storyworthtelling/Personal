using System.Text.Json;
using Foreword.Domain.Document;
using Foreword.Domain.Interfaces;

namespace Foreword.Infrastructure.ReadBack;

/// <summary>
/// The last checklist printed, on this phone, for the next morning's read of that page. Only the latest page is kept,
/// since only yesterday's is ever read. A file that will not read is no page: the worst that costs is a morning's ticks
/// unread, which the page then says.
/// </summary>
public sealed class ChecklistShownFile(string path) : IChecklistShownBook
{
    public const string FileName = "checklist-shown.json"; // not copy: a file name

    private readonly object gate = new();

    public void Shown(ChecklistShown page)
    {
        lock (gate)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(page));
            File.Move(temporary, path, overwrite: true);
        }
    }

    public ChecklistShown? ShownOn(DateOnly date)
    {
        lock (gate)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                return JsonSerializer.Deserialize<ChecklistShown>(File.ReadAllText(path)) is { } page && page.Date == date && page.Lines is not null
                    ? page
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
