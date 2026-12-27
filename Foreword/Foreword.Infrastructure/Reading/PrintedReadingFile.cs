using System.Text.Json;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;

namespace Foreword.Infrastructure.Reading;

/// <summary>The last two mornings' printed lines, on the phone only: places and numbers, none of the words. Two, so a second delivery the same day can still read yesterday's.</summary>
public sealed class PrintedReadingFile(string path) : IPrintedReadings
{
    public const string FileName = "reading-printed.json"; // not copy: a file name

    private readonly object gate = new();

    public void Shown(PrintedReading reading)
    {
        lock (gate)
        {
            var held = Held().Where(before => before.Date != reading.Date && before.Date >= reading.Date.AddDays(-1)).Append(reading).ToList();
            var temporary = path + ".tmp";
            using (var to = File.Create(temporary))
            {
                JsonSerializer.Serialize(to, held);
            }

            File.Move(temporary, path, overwrite: true);
        }
    }

    public PrintedReading? ShownOn(DateOnly date)
    {
        lock (gate)
        {
            return Held().FirstOrDefault(reading => reading.Date == date);
        }
    }

    private List<PrintedReading> Held()
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            using var from = File.OpenRead(path);
            return JsonSerializer.Deserialize<List<PrintedReading>>(from)?.Where(reading => reading is { Pages: not null }).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
