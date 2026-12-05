using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Domain.Analysis;
using Folio.Domain.Text;

namespace Folio.Domain.Reading;

/// <summary>
/// One line of the round table (release H, R40): who spoke, in what words, and whom they were answering,
/// if anyone. <see cref="Speaker"/> is a reader's persona id or <see cref="RoundTablePlan.HostId"/>.
/// </summary>
public sealed record RoundTableTurn(string Speaker, string Words)
{
    public string Answering { get; init; } = string.Empty;

    /// <summary>On a host turn, the part of the show it belongs to: the splits, or an agenda topic.</summary>
    public string Topic { get; init; } = string.Empty;
}

/// <summary>What a part of the show is about: the book as a whole, its people, one chapter or scene, or its themes.</summary>
public enum AgendaKind
{
    /// <summary>A topic from a table made before the show ran part by part.</summary>
    Generic = 0,
    Overall,
    Characters,
    Unit,
    Themes,
}

/// <summary>
/// One part of the round table (owner's ruling): its name, the read that put it there, what kind of part it is
/// and, for a chapter or scene, where in the manuscript it lies, so the readers can be given its words.
/// </summary>
public sealed record AgendaItem(string Topic, string Why)
{
    public AgendaKind Kind { get; init; }

    /// <summary>The span of the manuscript a chapter or scene covers; zero for any other part.</summary>
    public int Start { get; init; }

    public int End { get; init; }
}

/// <summary>A chapter or scene the show will discuss, and its span of the manuscript.</summary>
public sealed record RoundTableUnit(string Label, int Start, int End);

/// <summary>The words of a chapter or scene, handed to the speakers while it is under discussion.</summary>
public sealed record RoundTablePassage(string Label, string Text);

/// <summary>
/// The show's agenda (owner's ruling): overall thoughts, then characters, then each chapter in turn (each
/// scene, for a short story), then the book's themes and thesis.
/// </summary>
public static class RoundTableAgenda
{
    public const string OverallTopic = "Overall thoughts";
    public const string CharactersTopic = "Characters";
    public const string ThemesTopic = "Themes and thesis";

    /// <summary>
    /// What the show goes through part by part: a short story by its scenes, a novel or novella by its
    /// chapters; a book with no chapter breaks falls back to its scenes, and a single piece is simply "The story".
    /// </summary>
    public static IReadOnlyList<RoundTableUnit> UnitsFor(
        Folio.Domain.Text.StoryLength length, IReadOnlyList<RoundTableUnit> chapters, IReadOnlyList<RoundTableUnit> scenes)
    {
        var useScenes = length == Folio.Domain.Text.StoryLength.ShortStory || chapters.Count <= 1;
        var pick = useScenes && scenes.Count > 0 ? scenes : chapters;
        return pick.Count == 1 ? [pick[0] with { Label = "The story" }] : pick;
    }

    public static IReadOnlyList<AgendaItem> For(IReadOnlyList<SectionRead> sections, IReadOnlyList<RoundTableUnit> units)
    {
        string Why(string personaId) =>
            sections.FirstOrDefault(section => section.PersonaId == personaId) is { HasContent: true } read
                ? read.Summary.Trim()
                : string.Empty;

        var taken = new HashSet<string>([OverallTopic, CharactersTopic, ThemesTopic], StringComparer.OrdinalIgnoreCase);
        var agenda = new List<AgendaItem>
        {
            new(OverallTopic, Why("structure")) { Kind = AgendaKind.Overall },
            new(CharactersTopic, string.Empty) { Kind = AgendaKind.Characters },
        };
        foreach (var unit in units)
        {
            var name = unit.Label.Trim();
            for (var n = 2; !taken.Add(name); n++)
                name = $"{unit.Label.Trim()} ({n})";
            agenda.Add(new AgendaItem(name, string.Empty) { Kind = AgendaKind.Unit, Start = unit.Start, End = unit.End });
        }
        agenda.Add(new AgendaItem(ThemesTopic, Why("theme-hierarchy")) { Kind = AgendaKind.Themes });
        return agenda;
    }
}

/// <summary>What the host has put to the next speaker, and whom they are to answer, if anyone.</summary>
public sealed record RoundTableCue(string Speaker, string Ask)
{
    public string Answering { get; init; } = string.Empty;

    /// <summary>
    /// Whether the reader may pass: true when they are only offered a chance to come in on the round, false
    /// when the host asked them directly or they owe a rebuttal.
    /// </summary>
    public bool MayPass { get; init; }
}

/// <summary>Where the readers ended up (R32): what they agreed on, and where they still differ. No ruling.</summary>
public sealed record RoundTableSummary(IReadOnlyList<string> Agreed, IReadOnlyList<string> StillDiffer);

/// <summary>The host's last words and where the readers ended up.</summary>
public sealed record RoundTableClosing(string Says, RoundTableSummary Summary);

/// <summary>Two scored readers three or more points apart (R30): each owes the other one answer.</summary>
public sealed record RoundTableSplit(string First, string Second);

/// <summary>
/// The host's move (R40): what it says aloud, whom it hands to and what it asks them, whom they are to
/// answer, or that it would like to close.
/// </summary>
public sealed record HostMove(string Says, string Speaker, string Ask, string Answering, bool Close)
{
    /// <summary>The agenda topic this move is on, in the open discussion; empty otherwise.</summary>
    public string Topic { get; init; } = string.Empty;
}

public enum RoundTableStepKind
{
    HostTurn,
    ReaderTurn,
    Close,
    Done,
}

/// <summary>The next thing the round table needs: a host turn, a reader's turn on a cue, the close, or nothing.</summary>
public sealed record RoundTableStep(RoundTableStepKind Kind, RoundTableCue? Cue = null);

/// <summary>
/// The round table as it stands (release H): the transcript, the cue waiting for its speaker, whether the
/// host has asked to close, and, once closed, the summary. Persisted after every turn, so a worker stopped
/// mid-show resumes at the next turn.
/// </summary>
public sealed record RoundTable(IReadOnlyList<RoundTableTurn> Turns)
{
    public static RoundTable Empty { get; } = new([]);

    public RoundTableCue? Next { get; init; }

    public bool CloseAsked { get; init; }

    public RoundTableSummary? Summary { get; init; }

    /// <summary>The show's parts in order, fixed when it begins.</summary>
    public IReadOnlyList<AgendaItem> Agenda { get; init; } = [];

    /// <summary>The parts raised so far, in order; the last is the one under discussion.</summary>
    public IReadOnlyList<string> Covered { get; init; } = [];

    /// <summary>Retired: the whole-show round cap of a table made before the show ran part by part. Read, never used.</summary>
    public int Cap { get; init; }

    /// <summary>The rounds held so far: each opens with a host turn.</summary>
    public int Rounds { get; init; }

    /// <summary>The readers still to have their chance in this round, in panel order.</summary>
    public IReadOnlyList<string> Waiting { get; init; } = [];

    [JsonIgnore]
    public bool Closed => Summary is not null;
}

/// <summary>What the host must do next: the part in hand, and the one it must raise now, if any.</summary>
public sealed record RoundTableDirection(AgendaItem? Current, AgendaItem? Raise);

/// <summary>
/// The rules of the round table (release H, R28–R33, R40; reshaped part by part at the owner's ruling). The
/// model decides what is said; these decide who may say it, what is owed, and when each part and the show end:
/// <list type="bullet">
/// <item>The show runs in rounds. The host opens each, handing to whom it names; then every other reader gets a
/// chance to come in, a reader named in the last line first, and may pass when they have nothing of their own
/// to add. The host speaks again once the round is done.</item>
/// <item>The show runs through the agenda in order: overall thoughts, characters, each chapter or scene, then
/// themes and thesis. A part goes on round after round until a round brings nothing new (only the reader the host
/// asked spoke) or it reaches <see cref="PartRoundCap"/>; then the next part is raised, whatever the host chose.</item>
/// <item>Every split owes two rebuttals, one each way (R30), and the overall thoughts cannot end before they are
/// given; past that part's cap they are cued straight.</item>
/// <item>The host may close only on the last part. A close asked sooner raises the next part instead, and its
/// words are dropped: the closing step says the show's only goodbye.</item>
/// </list>
/// </summary>
public static class RoundTablePlan
{
    public const string HostId = "host";

    public const string HostName = "Tae Boll";

    /// <summary>The host's voice (R42): how it talks. It never rules on a split (R32).</summary>
    public const string HostVoice =
        "warm, curious and quick; a podcast host who keeps the conversation moving, hands the floor to whoever was just "
        + "named or disagreed with, asks the follow-up a listener would, and never says who is right";

    /// <summary>The most rounds one part of the show may take: a ceiling, not a target.</summary>
    public const int PartRoundCap = 3;

    /// <summary>A show about to begin: its agenda fixed, so it holds however long the show runs.</summary>
    public static RoundTable Begin(IReadOnlyList<AgendaItem> agenda) =>
        RoundTable.Empty with { Agenda = agenda };

    /// <summary>The parts not yet raised, in order.</summary>
    public static IReadOnlyList<AgendaItem> Uncovered(RoundTable table) =>
        [.. table.Agenda.Where(item => !table.Covered.Contains(item.Topic, StringComparer.OrdinalIgnoreCase))];

    /// <summary>The part under discussion, or null before the show has raised its first.</summary>
    public static AgendaItem? Current(RoundTable table) =>
        table.Covered.Count == 0
            ? null
            : table.Agenda.FirstOrDefault(item => string.Equals(item.Topic, table.Covered[^1], StringComparison.OrdinalIgnoreCase));

    /// <summary>The rounds the host has opened on this part.</summary>
    public static int RoundsOn(RoundTable table, string topic) =>
        table.Turns.Count(turn => turn.Speaker == HostId && string.Equals(turn.Topic, topic, StringComparison.OrdinalIgnoreCase));

    /// <summary>The rounds left on the part under discussion.</summary>
    public static int RoundsLeft(RoundTable table) =>
        Math.Max(0, PartRoundCap - (Current(table) is { } part ? RoundsOn(table, part.Topic) : 0));

    // The readers' lines since the host last spoke: the round in hand or the last one held.
    private static int ReaderLinesSinceHost(RoundTable table)
    {
        var lines = 0;
        for (var i = table.Turns.Count - 1; i >= 0 && table.Turns[i].Speaker != HostId; i--)
            lines++;
        return lines;
    }

    /// <summary>
    /// Whether the part under discussion has run its course: it reached its cap, or a round came back with
    /// nothing from anyone but the reader the host asked (everyone else would only have repeated).
    /// </summary>
    public static bool PartIsDone(RoundTable table, IReadOnlyList<Review> reviews)
    {
        if (Current(table) is not { } part)
            return false;
        var rounds = RoundsOn(table, part.Topic);
        if (rounds >= PartRoundCap)
            return true;
        if (table.Next is not null || table.Waiting.Count > 0)
            return false;
        return rounds >= 1 && ReaderLinesSinceHost(table) <= 1;
    }

    // The overall thoughts cannot be left while a rebuttal is owed.
    private static bool HeldByDebts(AgendaItem? part, RoundTable table, IReadOnlyList<Review> reviews) =>
        part is { Kind: AgendaKind.Overall } && Owed(table, reviews).Count > 0;

    /// <summary>The part the host is in, and the next one it must raise now (the part is done, or none has been raised).</summary>
    public static RoundTableDirection Direction(RoundTable table, IReadOnlyList<Review> reviews)
    {
        var current = Current(table);
        var uncovered = Uncovered(table);
        var raise = current is null
            ? uncovered.FirstOrDefault()
            : uncovered.Count > 0 && PartIsDone(table, reviews) && !HeldByDebts(current, table, reviews)
                ? uncovered[0]
                : null;
        return new RoundTableDirection(current, raise);
    }

    /// <summary>The name a speaker goes by in the transcript: the host's, or the reader's invented name.</summary>
    public static string Name(string speaker) =>
        speaker == HostId
            ? HostName
            : PersonaCatalogue.Readers.FirstOrDefault(persona => persona.Id == speaker) is { } persona
                ? persona.ReaderName ?? persona.Name
                : speaker;

    /// <summary>Every pair of scored readers three or more points apart (R30), in panel order.</summary>
    public static IReadOnlyList<RoundTableSplit> Splits(IReadOnlyList<Review> reviews)
    {
        var scored = reviews.Where(review => review.Score > 0).ToList();
        var splits = new List<RoundTableSplit>();
        for (var i = 0; i < scored.Count; i++)
            for (var j = i + 1; j < scored.Count; j++)
                if (Math.Abs(scored[i].Score - scored[j].Score) >= 3)
                    splits.Add(new RoundTableSplit(scored[i].PersonaId, scored[j].PersonaId));
        return splits;
    }

    /// <summary>The rebuttals still owed (R30): a cue for each reader in a split who has not yet answered the other.</summary>
    public static IReadOnlyList<RoundTableCue> Owed(RoundTable table, IReadOnlyList<Review> reviews)
    {
        var owed = new List<RoundTableCue>();
        foreach (var split in Splits(reviews))
        {
            foreach (var (speaker, other) in new[] { (split.First, split.Second), (split.Second, split.First) })
            {
                if (!table.Turns.Any(turn => turn.Speaker == speaker && turn.Answering == other))
                {
                    owed.Add(new RoundTableCue(speaker,
                        $"You and {Name(other)} scored this book well apart. Answer {Name(other)} directly on where you differ.")
                    {
                        Answering = other,
                    });
                }
            }
        }
        return owed;
    }

    /// <summary>What the round table needs next.</summary>
    public static RoundTableStep Next(RoundTable table, IReadOnlyList<Review> reviews)
    {
        if (table.Closed)
            return new RoundTableStep(RoundTableStepKind.Done);
        if (table.Next is { } cue)
            return new RoundTableStep(RoundTableStepKind.ReaderTurn, cue);
        if (table.CloseAsked)
            return new RoundTableStep(RoundTableStepKind.Close);
        if (table.Waiting.Count > 0)
            return new RoundTableStep(RoundTableStepKind.ReaderTurn, NextInRound(table, reviews));
        if (Current(table) is not { } part)
            return new RoundTableStep(RoundTableStepKind.HostTurn);

        // Past the overall thoughts' cap, a rebuttal still owed is cued straight, with no host turn between.
        if (part.Kind == AgendaKind.Overall && RoundsOn(table, part.Topic) >= PartRoundCap
            && Owed(table, reviews) is { Count: > 0 } owed)
            return new RoundTableStep(RoundTableStepKind.ReaderTurn, owed[0]);

        return Uncovered(table).Count == 0 && PartIsDone(table, reviews)
            ? new RoundTableStep(RoundTableStepKind.Close)
            : new RoundTableStep(RoundTableStepKind.HostTurn);
    }

    // Who comes in next in this round: a reader owing an answer to someone who has spoken, then a reader the
    // last line named, then the panel in order.
    private static RoundTableCue NextInRound(RoundTable table, IReadOnlyList<Review> reviews)
    {
        var spoken = table.Turns.Select(turn => turn.Speaker).ToHashSet();
        if (Owed(table, reviews).FirstOrDefault(cue => table.Waiting.Contains(cue.Speaker) && spoken.Contains(cue.Answering)) is { } owed)
            return owed;
        var last = table.Turns.Count > 0 ? table.Turns[^1].Words : string.Empty;
        var speaker = table.Waiting.FirstOrDefault(id => Mentions(last, id)) ?? table.Waiting[0];
        return new RoundTableCue(speaker,
            "Come in on what’s being said, from your own expertise: reply to whoever you like, by name. If this part "
            + "of the book gives nothing to your own area, or you would only be echoing what someone has already "
            + "said, pass.")
        {
            MayPass = true,
        };
    }

    // Whether these words name the reader: their full name, or their first name unless it is a title.
    private static bool Mentions(string words, string speaker)
    {
        var name = Name(speaker);
        var first = name.Split(' ')[0];
        return NamedIn(words, name) || (!first.EndsWith('.') && NamedIn(words, first));
    }

    private static bool NamedIn(string words, string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(words, $@"(?<![\p{{L}}]){System.Text.RegularExpressions.Regex.Escape(name)}(?![\p{{L}}])");

    /// <summary>
    /// The table after the host's move: its words in the transcript, then the cue it asked for — or, when it
    /// names nobody on the panel, the quietest reader. The part moves on when it is done, when the host names
    /// the next one or asks to close early (its words dropped); the overall thoughts cannot be left, nor the show
    /// closed, while a rebuttal is owed.
    /// </summary>
    public static RoundTable Apply(RoundTable table, HostMove move, IReadOnlyList<Review> reviews)
    {
        ArgumentNullException.ThrowIfNull(move);
        var panel = reviews.Select(review => review.PersonaId).ToList();
        string Quietest(RoundTable at) =>
            panel.OrderBy(id => at.Turns.Count(turn => turn.Speaker == id)).ThenBy(panel.IndexOf).First();

        var current = Current(table);
        var uncovered = Uncovered(table);
        var owed = Owed(table, reviews);
        var namedNext = uncovered.Count > 0
            && string.Equals(uncovered[0].Topic, move.Topic?.Trim(), StringComparison.OrdinalIgnoreCase);
        var leaving = uncovered.Count > 0
            && (current is null || move.Close || namedNext || PartIsDone(table, reviews));
        if (current is not null && HeldByDebts(current, table, reviews))
            leaving = false;
        var raised = leaving ? uncovered[0] : null;
        var covered = raised is null ? table.Covered : [.. table.Covered, raised.Topic];
        var topic = raised?.Topic ?? current?.Topic ?? string.Empty;

        if (move.Close)
        {
            // The host's words on a close are dropped: the closing step says the show's only goodbye.
            if (raised is null && owed.Count == 0)
                return table with { CloseAsked = true, Next = null, Waiting = [] };

            // A close the rules refuse is not a goodbye: a plain hand-on takes its place and the round runs as any other.
            var refused = table with { Covered = covered };
            if (raised is null)
            {
                var cue = owed[0];
                refused = refused with { Turns = [.. refused.Turns, new RoundTableTurn(HostId,
                    $"Before we go on: {Name(cue.Speaker)}, {Name(cue.Answering)} is waiting on your answer.") { Topic = topic }] };
                return StartRound(refused, cue, panel);
            }
            var answerer = Quietest(refused);
            refused = refused with { Turns = [.. refused.Turns, new RoundTableTurn(HostId,
                $"Let’s turn to {raised.Topic}. {Name(answerer)}, start us off?") { Topic = raised.Topic }] };
            return StartRound(refused, new RoundTableCue(answerer, TopicAsk(raised)), panel);
        }

        var spoken = string.IsNullOrWhiteSpace(move.Says)
            ? table with { Covered = covered }
            : table with { Covered = covered, Turns = [.. table.Turns, new RoundTableTurn(HostId, move.Says.Trim()) { Topic = topic }] };
        var speaker = panel.Contains(move.Speaker?.Trim() ?? string.Empty) ? move.Speaker!.Trim() : Quietest(spoken);
        var answering = move.Answering?.Trim() ?? string.Empty;
        // A host turn always lands in the transcript, so silent host turns cannot loop short of the part's cap.
        if (string.IsNullOrWhiteSpace(move.Says))
            spoken = spoken with { Turns = [.. spoken.Turns, new RoundTableTurn(HostId, $"Over to you, {Name(speaker)}.") { Topic = topic }] };
        // The host's own ask stands for the show's opening and for a part it chose to move to; a part the rules
        // moved it to is asked in the part's own terms.
        var forced = raised is not null && current is not null && !namedNext;
        return StartRound(spoken, new RoundTableCue(speaker, forced ? TopicAsk(raised!) : move.Ask?.Trim() ?? string.Empty)
        {
            Answering = !forced && panel.Contains(answering) && answering != speaker ? answering : string.Empty,
        }, panel);
    }

    // A round opens: the host's cue goes first, and every other reader waits for their chance.
    private static RoundTable StartRound(RoundTable table, RoundTableCue first, IReadOnlyList<string> panel) =>
        table with
        {
            Next = first,
            Rounds = table.Rounds + 1,
            Waiting = [.. panel.Where(id => id != first.Speaker)],
        };

    private static string TopicAsk(AgendaItem item)
    {
        var ask = item.Kind switch
        {
            AgendaKind.Overall => "What are your overall thoughts on the book?",
            AgendaKind.Characters => "What did you make of the book’s characters?",
            AgendaKind.Unit => $"What do you make of {item.Topic}, from where you sit? Take it as it stands.",
            AgendaKind.Themes => "What is this book’s thesis, and which themes carry it?",
            _ => $"What did you make of the book’s {item.Topic.ToLowerInvariant()}?",
        };
        return ask + (item.Why.Length > 0 ? $" The reads said: {item.Why}" : string.Empty);
    }

    /// <summary>
    /// The table after the cued reader has spoken, or passed: a pass, allowed only when the cue offered it,
    /// leaves no line.
    /// </summary>
    public static RoundTable Spoken(RoundTable table, string words)
    {
        var cue = table.Next ?? throw new InvalidOperationException("No reader was cued to speak.");
        var waiting = table.Waiting.Where(id => id != cue.Speaker).ToList();
        if (string.IsNullOrWhiteSpace(words))
        {
            return cue.MayPass
                ? table with { Next = null, Waiting = waiting }
                : throw new InvalidOperationException($"{Name(cue.Speaker)} was asked directly and may not pass.");
        }
        return table with
        {
            Turns = [.. table.Turns, new RoundTableTurn(cue.Speaker, words.Trim()) { Answering = cue.Answering }],
            Next = null,
            Waiting = waiting,
        };
    }

    /// <summary>The table closed by the host's last words, with where the readers ended up.</summary>
    public static RoundTable Closed(RoundTable table, string says, RoundTableSummary summary)
    {
        var turns = string.IsNullOrWhiteSpace(says) ? table.Turns : [.. table.Turns, new RoundTableTurn(HostId, says.Trim())];
        return table with { Turns = turns, Next = null, Waiting = [], CloseAsked = true, Summary = summary };
    }
}

/// <summary>How the round table is stored on the draft: JSON; anything unreadable is a table not yet begun.</summary>
public static class RoundTableCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static string Write(RoundTable table) => JsonSerializer.Serialize(table, Options);

    public static RoundTable Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return RoundTable.Empty;
        try
        {
            var table = JsonSerializer.Deserialize<RoundTable>(json, Options);
            return table?.Turns is null ? RoundTable.Empty : table;
        }
        catch (JsonException)
        {
            return RoundTable.Empty;
        }
    }
}
