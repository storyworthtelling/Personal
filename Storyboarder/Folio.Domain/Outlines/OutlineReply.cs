using System.Text.Json;

namespace Folio.Domain.Outlines;

/// <summary>
/// One pass's reply, read as a part of the reading. A reply with no verdict it knows, no sentence or no
/// assessment throws: a short read is a failed pass, not a shorter one, as it is for a book's readers.
/// </summary>
public static class OutlineReply
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true };

    /// <param name="shown">What the last outline was asked to look at for this part, in the order the prompt numbered it.</param>
    public static OutlineRead Parse(OutlinePart part, string reply, IReadOnlyList<string> shown)
    {
        var start = reply.IndexOf('{', StringComparison.Ordinal);
        var end = reply.LastIndexOf('}');
        Dto? dto = null;
        if (start >= 0 && end > start)
        {
            try
            {
                dto = JsonSerializer.Deserialize<Dto>(reply[start..(end + 1)], Json);
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException($"The outline’s {part} reading couldn’t be read.", exception);
            }
        }

        OutlineStanding? standing = dto?.Standing?.Trim().ToLowerInvariant() switch
        {
            "good" => OutlineStanding.Good,
            "work" => OutlineStanding.Work,
            "broken" => OutlineStanding.Broken,
            _ => null,
        };
        if (standing is null || string.IsNullOrWhiteSpace(dto!.Line) || string.IsNullOrWhiteSpace(dto.Assessment))
            throw new InvalidOperationException($"The outline’s {part} reading came back incomplete.");

        IReadOnlyList<OutlineBeat> beats = part != OutlinePart.Pace ? [] : [.. (dto.Beats ?? []).Where(beat => !string.IsNullOrWhiteSpace(beat.Label))
            .Select(beat => new OutlineBeat(beat.Label!.Trim(), Math.Clamp(beat.Tension, 0, 1), beat.Driver?.Trim() ?? string.Empty))];

        return new OutlineRead(part, standing.Value, dto.Line.Trim(), dto.Assessment.Trim())
        {
            Points = [.. (dto.Points ?? []).Where(point => !string.IsNullOrWhiteSpace(point.Text))
                .Select(point => new OutlinePoint(point.Heading?.Trim() ?? string.Empty, point.Text!.Trim()))],
            LookAt = [.. (dto.LookAt ?? []).Where(look => !string.IsNullOrWhiteSpace(look.Action))
                .Select(look => new OutlineLook(look.Action!.Trim(), look.Where?.Trim() ?? string.Empty))],
            Beats = beats,
            // A run the chart has no chapters for can't be drawn, so it is dropped rather than drawn elsewhere.
            Sags = [.. (dto.Sags ?? []).Where(sag => sag.From >= 1 && sag.To >= sag.From && sag.To <= beats.Count)
                .Select(sag => new OutlineSag(sag.From, sag.To, sag.Why?.Trim() ?? string.Empty))],
            Fixed = [.. (dto.Fixed ?? []).Distinct().Where(n => n >= 1 && n <= shown.Count).Select(n => shown[n - 1])],
        };
    }

    private sealed class Dto
    {
        public string? Standing { get; set; }
        public string? Line { get; set; }
        public string? Assessment { get; set; }
        public List<PointDto>? Points { get; set; }
        public List<LookDto>? LookAt { get; set; }
        public List<BeatDto>? Beats { get; set; }
        public List<SagDto>? Sags { get; set; }
        public List<int>? Fixed { get; set; }
    }

    private sealed class SagDto
    {
        public int From { get; set; }
        public int To { get; set; }
        public string? Why { get; set; }
    }

    private sealed class PointDto
    {
        public string? Heading { get; set; }
        public string? Text { get; set; }
    }

    private sealed class LookDto
    {
        public string? Action { get; set; }
        public string? Where { get; set; }
    }

    private sealed class BeatDto
    {
        public string? Label { get; set; }
        public double Tension { get; set; }
        public string? Driver { get; set; }
    }
}
