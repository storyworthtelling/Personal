namespace Foreword.Domain.Reading;

/// <summary>How a paragraph of Scripture is set.</summary>
public enum ScriptureStyle
{
    Prose,
    Poetry,

    /// <summary>The second line of a couplet, set further in.</summary>
    PoetryInner,

    /// <summary>A psalm's own heading ("A psalm of David"), which is part of the text.</summary>
    Heading,
}

/// <summary>A verse's words, or the part of them in one paragraph. The number is null where a verse carries on.</summary>
public sealed record VersePiece(string? Number, string Text);

/// <summary>One paragraph, or one line of a poem.</summary>
public sealed record ScriptureParagraph(ScriptureStyle Style, IReadOnlyList<VersePiece> Pieces, bool Spaced = false);

/// <summary>Why a passage's words aren't here.</summary>
public enum ScriptureProblem
{
    None,
    NoKey,
    KeyRefused,

    /// <summary>The key works and its plan doesn't include the translation.</summary>
    NotOnThePlan,
    NotReached,
}

/// <summary>A passage's words and the notice its publisher asks to be printed with them.</summary>
public sealed record ScriptureText(ScriptureProblem Problem, IReadOnlyList<ScriptureParagraph> Paragraphs, string Copyright)
{
    public static ScriptureText Missing(ScriptureProblem problem) => new(problem, [], string.Empty);
}

/// <summary>One passage as the page prints it: its name, and its words when they came.</summary>
public sealed record PrintedPassage(string Name, bool IsPrimary, IReadOnlyList<ScriptureParagraph> Paragraphs);

/// <summary>The plan's readings for a morning, ready to print.</summary>
public sealed record MorningReading(
    string Label, string Note, string Line, IReadOnlyList<PrintedPassage> Passages, IReadOnlyList<string> Named, string Copyright, ScriptureProblem Problem)
{
    /// <summary>What stands in for the words that didn't come; empty when they all did.</summary>
    public string Notice => Problem switch
    {
        ScriptureProblem.None => string.Empty,
        ScriptureProblem.NoKey => "Add an API.Bible key in Foreword’s settings, under Connections, and the words print here.",
        ScriptureProblem.KeyRefused => "API.Bible refused the key, so the words aren’t here. Enter it again in Foreword’s settings, under Connections.",
        ScriptureProblem.NotOnThePlan => "The API.Bible plan doesn’t include the NLT yet, so the words aren’t here. Add it on your API.Bible dashboard.",
        _ => "API.Bible couldn’t be reached this morning, so the words aren’t here.",
    };

    /// <summary>The line under the named passages, when some weren't printed.</summary>
    public string NamedLine => Named.Count == 0 ? string.Empty : $"Also today, in your own Bible: {string.Join(" · ", Named)}";
}
