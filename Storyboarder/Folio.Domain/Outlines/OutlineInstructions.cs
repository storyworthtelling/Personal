namespace Folio.Domain.Outlines;

/// <summary>An outline as its passes are given it. <paramref name="Bible"/> is empty when there is none.</summary>
public sealed record OutlineToRead(
    string Title, string Text, int WordCount, int BookNumber, string Bible, IReadOnlyList<OutlineRead> Previous);

/// <summary>
/// The requests an outline is read with. Instructions to the model, not copy on a screen.
///
/// <para>The outline comes first and identically in every pass, so the five share one cached prefix; the
/// series bible goes to the continuity pass alone.</para>
/// </summary>
public static class OutlinePrompt
{
    /// <summary>The system blocks, in order. The first is the outline, the one to cache.</summary>
    public static IReadOnlyList<string> System(OutlineToRead outline, OutlinePart part)
    {
        var first = Outline(outline.Title, outline.Text);
        return part == OutlinePart.Continuity && outline.Bible.Length > 0 ? [first, outline.Bible] : [first];
    }

    public static string Outline(string title, string text) =>
        $"THE OUTLINE of \"{title}\", a book its author has planned and not yet written:\n\n{text}";

    public static string Question(OutlineToRead outline, OutlinePart part)
    {
        var previous = outline.Previous.FirstOrDefault(read => read.Part == part)?.LookAt ?? [];
        var last = previous.Count == 0 ? string.Empty
            : "The author’s last outline of this book was read too, and was asked to look at these:\n"
              + string.Join("\n", previous.Select((look, i) => $"{i + 1}. {Look(look)}"))
              + "\nIn \"fixed\", list the numbers this outline has put right. Leave out any you can’t tell.\n\n";

        return $"You read outlines for a novelist. This one is {outline.WordCount} words, for "
            + (outline.BookNumber > 1 ? $"book {outline.BookNumber} of a series" : "a book")
            + ". Judge the plan, never the outline’s own prose, spelling or brevity: what it leaves out may simply not be "
            + "decided yet, so say \"the outline doesn’t say\" rather than calling it a hole. Point at what to look at; never "
            + "write scenes, sentences or plot for the author.\n\n"
            + Brief(part, outline.Bible.Length > 0) + "\n\n" + last
            + "Reply with JSON only:\n"
            + "{\"standing\": \"good\" if this part works as planned, \"work\" if it needs work, \"broken\" if the book can’t "
            + "be written as planned without changing it,\n"
            + "\"line\": \"one plain sentence, at most 14 words, saying the most important thing\",\n"
            + "\"assessment\": \"two or three short paragraphs, separated by blank lines, 150 to 250 words\",\n"
            + "\"points\": [{\"heading\": \"at most five words\", \"text\": \"two to four sentences\"}] (two to four of them),\n"
            + "\"lookAt\": [{\"action\": \"one thing to look at, at most 16 words\", \"where\": \"Ch. 12 to 16\"}] (at most five, the "
            + "most important first; empty if nothing needs it)"
            + (part == OutlinePart.Pace
                ? ",\n\"beats\": [{\"label\": \"Chapter 1\", \"tension\": 0.0 to 1.0, \"driver\": \"at most four words\"}] (one for every "
                  + "chapter, or for every planned beat where the outline has no chapters, in order; give \"driver\" only at the turns "
                  + "that matter and leave it empty elsewhere),\n"
                  + "\"sags\": [{\"from\": 12, \"to\": 16, \"why\": \"at most four words\"}] (each run of two or more entries of \"beats\", counted "
                  + "from 1, where a reader’s interest would flag; a quiet opening is not a sag; empty if there is none)"
                : string.Empty)
            + (previous.Count > 0 ? ",\n\"fixed\": [1]" : string.Empty)
            + "}";
    }

    /// <summary>One look-at item with its place.</summary>
    public static string Look(OutlineLook look) => look.Where.Length == 0 ? look.Action : $"{look.Action} ({look.Where})";

    private static string Brief(OutlinePart part, bool series) => part switch
    {
        OutlinePart.Structure =>
            "Read it for STRUCTURE only: the acts and their turns, whether the opening promise is the one the ending keeps, cause and "
            + "effect from one event to the next, and threads begun and never finished. Leave characters, pace and market to others.",
        OutlinePart.Arcs =>
            "Read it for ARCS only: what each main character wants, what it costs them, where they turn and by whose choice, and who is "
            + "in the plot without changing it. Leave structure, pace and market to others.",
        OutlinePart.Pace =>
            "Read it for PACE only: how the tension the outline plans rises and falls from chapter to chapter, where it sags for more "
            + "than one chapter and why, and where two peaks crowd each other. Judge the tension as a reader would feel it, not by "
            + "how much happens. Leave structure, characters and market to others.",
        OutlinePart.Market =>
            "Read it for the MARKET only: the genre and age it would be sold as, the length that genre expects and whether this much "
            + "plot fits it, what makes it different from what is already on that shelf, and who would hesitate to buy it and why. "
            + "Name no agents, publishers or sales figures. Leave structure, characters and pace to others.",
        _ when series =>
            "Read it for CONTINUITY only: where it contradicts the series bible you were given, brings back someone the books have "
            + "killed or sent away, breaks a rule of the world, or leaves a thread the books opened. Name the book each point comes "
            + "from. The earliest-written book is canon, and the author’s corrections win over every book. Never claim the books "
            + "say something the bible does not hold.",
        _ =>
            "Read it for CONTINUITY only. No earlier books are on hand, so read the outline against itself: events out of order, a "
            + "character in two places or knowing what they can’t know yet, a rule of the world stated and then broken.",
    };
}
