namespace Codex.Domain.Charts;

/// <summary>What can be sent to the reMarkable, in the order it is bound there.</summary>
public enum TabletPart
{
    Piano,
    Chords,
    Fingerings,
    Bass,
    Sax,
}

/// <summary>The words of a chart on the reMarkable (the owner's approved board 13): each part ticked gets a tab of its own.</summary>
public static class TabletPages
{
    public const string Send = "Send to reMarkable";
    public const string Which = "Each part gets a tab of its own.";
    public const string Sending = "Sending to the reMarkable";
    public const string NotPairedTitle = "The reMarkable isn’t paired with this phone.";
    public const string NotPaired = "Pair it once under Connections in Settings, then send the chart again.";

    /// <summary>The parts a chart has: a line only where one was heard.</summary>
    public static IReadOnlyList<TabletPart> Parts(SongChart chart) =>
    [
        .. Enum.GetValues<TabletPart>().Where(part => part switch
        {
            TabletPart.Bass => chart.Bass.Count > 0,
            TabletPart.Sax => chart.Melody.Count > 0,
            _ => true,
        }),
    ];

    /// <summary>What a part is called where it is ticked and at the foot of its pages; its tab has the one word.</summary>
    /// <param name="sung">Whether the chords stand over words.</param>
    /// <param name="sketch">Whether the piano's page is a sketch of many players.</param>
    public static string Name(TabletPart part, bool sung, bool sketch = false) => part switch
    {
        TabletPart.Piano => sketch ? "Piano sketch" : ChartPages.PianoScore,
        TabletPart.Chords => sung ? "Words and chords" : "Chords",
        TabletPart.Bass => "Bass line",
        TabletPart.Sax => "Alto sax",
        _ => part.ToString(),
    };

    /// <summary>The foot of a page: "Words and chords, 1 of 2", or the name alone when the part is one page.</summary>
    public static string Foot(string name, int page, int of) => of == 1 ? name : $"{name}, {page} of {of}";

    /// <summary>Under the title: "Wren Abbott · A♭ · 92 beats a minute".</summary>
    public static string Line(SongChart chart, string artist, TabletPart part)
    {
        if (part == TabletPart.Fingerings)
        {
            var capo = ChartPages.CapoOf(chart);
            return $"Guitar with {(capo == 0 ? "no capo" : $"the capo on fret {capo}")}. Piano as the song sounds, in {chart.PlayedKey.Name}.";
        }

        var said = part == TabletPart.Chords ? ChartPages.Beat(chart)
            : $"{ChartPages.KeyLine(chart, part == TabletPart.Sax ? ChartPart.AltoSax : ChartPart.Piano)} · {(chart.Grid.Steady ? ChartPages.Tempo(chart) : ChartPages.Beat(chart))}";
        return string.IsNullOrWhiteSpace(artist) ? char.ToUpperInvariant(said[0]) + said[1..] : $"{artist} · {said}";
    }

    /// <summary>At the top right of the chords: "Key: G, capo 1", the key its shapes are in.</summary>
    public static string KeyAndCapo(SongChart chart)
    {
        var capo = ChartPages.CapoOf(chart);
        return $"Key: {chart.PlayedKey.Moved(-capo).Name}{(capo == 0 ? string.Empty : $", capo {capo}")}";
    }

    /// <summary>"On the reMarkable: piano score, fingerings".</summary>
    public static string Sent(IReadOnlyList<TabletPart> parts, bool sung, bool sketch = false) =>
        $"On the reMarkable: {string.Join(", ", parts.Select(part => Name(part, sung, sketch).ToLowerInvariant()))}";

    public static string NotSent(string title) => $"The chart for {title} didn’t reach the reMarkable.";

    /// <summary>The log's line: counts only, never the song.</summary>
    public static string Log(int parts, int pages, int bytes) => $"CHART sent to the reMarkable: {parts} parts, {pages} pages, {bytes / 1024} KB";
}
