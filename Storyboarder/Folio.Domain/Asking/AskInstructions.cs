namespace Folio.Domain.Asking;

/// <summary>
/// What the model is told when the owner asks a reader or the series bible a question (the Folio card).
/// Instructions to the model, not copy on a screen.
/// </summary>
internal static class AskInstructions
{
    /// <summary>The new question to a reader, and how to answer it.</summary>
    public static string Reader(string question) =>
        "The author has read your review and asks you this:\n\n" + question.Trim() + "\n\n"
        + "Answer as yourself, in your own voice, about this manuscript, in at most 250 words. Say what you "
        + "think and why; never rewrite the author’s prose or offer replacement sentences. Where a passage "
        + "makes your point, quote it, using only words that appear in the manuscript exactly, with the chapter "
        + "it is in. If the question asks about something the manuscript does not hold, say so plainly.\n\n"
        + "Reply with JSON only: {\"answer\": \"your answer\", \"quotes\": [{\"text\": \"the exact words\", "
        + "\"chapter\": \"Chapter 1\"}]}. \"quotes\" may be empty.";

    /// <summary>The series bible's standing instruction.</summary>
    public const string Bible =
        "You answer the author’s questions about their book series only from the series bible below: what the "
        + "books have established about each character, setting, world rule, event and open thread, book by book "
        + "in the order they were written. The earliest-written book is canon, and the author’s correction, where "
        + "there is one, wins over every book. Say where the books disagree. Never invent anything the bible "
        + "does not hold. Answer in at most 120 words.\n\n"
        + "Reply with JSON only: {\"answer\": \"your answer\", \"found\": true, \"entry\": the number of the entry "
        + "the answer is mostly about, \"evidence\": [{\"entry\": the entry's number, \"book\": \"the book's title\", "
        + "\"quote\": \"that book's quote, exactly as the bible gives it\"}]}. If the bible does not hold the "
        + "answer, reply {\"answer\": \"one sentence saying what the bible does not hold\", \"found\": false, "
        + "\"evidence\": []}.";
}
