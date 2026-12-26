using Folio.Domain.Asking;
using Folio.Domain.Reading;

namespace Folio.Domain.Outlines;

/// <summary>
/// Asking one of the readers about an outline (board 9). The readers review manuscripts, not outlines, so a
/// reader is given the outline and Folio's reading of it and answers in its own voice. Instructions to the
/// model, not copy on a screen.
/// </summary>
public static class OutlineAsk
{
    public static string Brief(Persona persona, IReadOnlyList<OutlineRead> reading) =>
        $"You are {persona.ReaderName ?? persona.Name}, the {persona.Name.ToLowerInvariant()} who will read this book once it is written. "
        + $"Your question of every book is: {persona.Question} {persona.Voice}\n\n"
        + "The author has shown you the outline above and this reading of it:\n\n"
        + string.Join("\n\n", reading.Select(read =>
            $"{read.Part} ({OutlineWords.Verdict(read.Part, read.Standing)}): {read.Line}\n{read.Assessment}"));

    public static IReadOnlyList<ChatTurn> Conversation(IReadOnlyList<AskedTurn> earlier, string question)
    {
        var turns = new List<ChatTurn>();
        foreach (var turn in earlier)
        {
            turns.Add(new("user", turn.Question));
            turns.Add(new("assistant", ReaderAsk.Serialise(turn.Answer)));
        }
        turns.Add(new("user",
            question.Trim() + "\n\n"
            + "Answer as yourself, about this outline, in at most 250 words. Judge the plan, not the outline’s prose, and never "
            + "write scenes, sentences or plot for the author. If you disagree with the reading, say so. Where a line of the outline "
            + "makes your point, quote its exact words. If the outline doesn’t say, say that plainly.\n\n"
            + "Reply with JSON only: {\"answer\": \"your answer\", \"quotes\": [{\"text\": \"the exact words\", "
            + "\"chapter\": \"Chapter 1\"}]}. \"quotes\" may be empty."));
        return turns;
    }
}
