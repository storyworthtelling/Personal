using Folio.Domain.Analysis;
using Folio.Domain.Outlines;
using Folio.Domain.Readiness;
using Folio.Domain.Report;
using SkiaSharp;

namespace Folio.Infrastructure.Imaging;

/// <summary>What an outline's printed reading is drawn from.</summary>
public sealed record OutlinePages(
    string Title, string ForLine, int Number, IReadOnlyList<OutlineRead> Reading, IReadOnlyList<OutlineRead> Previous);

/// <summary>
/// An outline's reading, printed for the tablet and Drive (the Folio card, board 10): a first page with the five
/// verdicts, then a part to a tab, each with its verdict, its assessment, what it found and pen boxes for what
/// to look at. Pace also gets the chart of the tension the outline plans, its sags marked.
/// </summary>
public static class OutlineDocument
{
    public static ReportSection Section(OutlinePart part) =>
        new(part.ToString(), part.ToString(), "outline-" + part.ToString().ToLowerInvariant());

    public static byte[] Render(OutlinePages pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var reading = pages.Reading.OrderBy(read => read.Part).ToList();

        using var title = ReportType.Title();
        using var section = ReportType.Section();
        using var heading = ReportType.Heading();
        using var body = ReportType.Body();
        using var bold = ReportType.BodyBold();
        using var small = ReportType.Small();
        using var writer = new PageWriter($"{pages.Title} · outline", [.. reading.Select(read => Section(read.Part))], "outline reading");

        writer.Heading(pages.Title, title, ReportPalette.Ink, ruled: true);
        writer.Paragraph(pages.Number > 1 ? $"{pages.ForLine} · outline {pages.Number}" : pages.ForLine, body, ReportPalette.InkSoft);
        foreach (var read in reading)
        {
            writer.KeepTogether(heading.Size * 4);
            writer.Heading(read.Part.ToString(), heading, ReportPalette.Ink);
            Verdict(writer, read, pages.Previous, bold, small);
            writer.Paragraph(read.Line, body, ReportPalette.Ink);
        }

        foreach (var read in reading)
        {
            var part = Section(read.Part);
            writer.NewPage();
            writer.BeginSection(part);
            writer.Heading(part.Name, section, ReportPalette.Ink, ruled: true);
            Verdict(writer, read, pages.Previous, bold, small);
            foreach (var paragraph in Paragraphs(read.Assessment))
                writer.Paragraph(paragraph, body, ReportPalette.Ink);

            if (read.Beats.Count >= 2)
            {
                writer.Gap(PageGeometry.BlockGap);
                writer.Paragraph("Planned tension, chapter by chapter, as the outline describes it.", small, ReportPalette.InkSoft);
                writer.PacingChart(
                    [.. read.Beats.Select((beat, i) => new ChapterTension(beat.Label, beat.Tension) { Driver = Label(read, i) })], [],
                    [.. read.Sags.Select(sag => (sag.From - 1, sag.To - 1))]);
            }

            foreach (var point in read.Points)
            {
                writer.KeepTogether(heading.Size * 4);
                if (point.Heading.Length > 0)
                    writer.Heading(point.Heading, heading, ReportPalette.Ink);
                foreach (var paragraph in Paragraphs(point.Text))
                    writer.Paragraph(paragraph, body, ReportPalette.Ink);
            }

            if (read.LookAt.Count > 0)
            {
                writer.KeepTogether(heading.Size * 5);
                writer.Heading("What to look at", heading, ReportPalette.Ink);
                writer.Continues("What to look at");
                foreach (var look in read.LookAt)
                    writer.CheckItem(look.Action, look.Where, Hue(read.Standing));
                writer.Continues(null);
            }

            if (read.Fixed.Count > 0)
            {
                writer.KeepTogether(heading.Size * 5);
                writer.Heading("Put right since the last outline", heading, ReportPalette.Ink);
                foreach (var done in read.Fixed)
                    writer.CheckItem(done, string.Empty, ReportPalette.Great, ticked: true);
            }
        }

        return writer.Finish();
    }

    // What is written over one point of the chart: a sag's run and reason over its middle, in place of the
    // drivers inside it, and otherwise the beat's own few words.
    private static string Label(OutlineRead read, int index)
    {
        if (read.Sags.FirstOrDefault(sag => index >= sag.From - 1 && index < sag.To) is not { } sag)
            return read.Beats[index].Driver;
        if (index != (sag.From + sag.To) / 2 - 1)
            return string.Empty;
        var run = sag.From == sag.To ? $"{sag.From}" : $"{sag.From}–{sag.To}";
        return sag.Why.Length == 0 ? run : $"{run}: {sag.Why}";
    }

    // The word in its colour and, on a later outline, what moved. The word itself is the cue the rM2 keeps.
    private static void Verdict(PageWriter writer, OutlineRead read, IReadOnlyList<OutlineRead> previous, SKFont bold, SKFont small)
    {
        writer.Paragraph(OutlineWords.Verdict(read.Part, read.Standing), bold, Hue(read.Standing));
        if (previous.FirstOrDefault(before => before.Part == read.Part) is { } last)
            writer.Paragraph(OutlineWords.Moved(read.Part, last.Standing, read.Standing), small, ReportPalette.InkSoft);
    }

    private static SKColor Hue(OutlineStanding standing) => ReportPalette.Severity(standing switch
    {
        OutlineStanding.Good => ReadinessTier.Great,
        OutlineStanding.Work => ReadinessTier.Should,
        _ => ReadinessTier.Must,
    });

    private static string[] Paragraphs(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
