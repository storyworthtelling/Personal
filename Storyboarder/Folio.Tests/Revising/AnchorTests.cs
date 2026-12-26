using Folio.Domain.Revising;

namespace Folio.Tests.Revising;

// The Folio card: a change is written into the Doc only where the words around it still say what they said
// when it was made. A passage that changed in the Doc meanwhile is not guessed at.
public class AnchorTests
{
    private const string Source = "The yard was empty. Wren set her palm against the iron. She whispered the word and the door unbarred. Inside, the glass held the light.";

    [Fact]
    public void APassageFoundOnceIsFoundWhereItIs()
    {
        var current = "Chapter 2\n\n" + Source;
        var start = Source.IndexOf("She whispered", StringComparison.Ordinal);

        Assert.Equal(current.IndexOf("She whispered", StringComparison.Ordinal), Anchor.Find(current, Source, start, start + 13));
    }

    [Fact]
    public void ARepeatedPassageIsTiedDownByTheWordsAroundIt()
    {
        const string source = "He said no. She left. He said no. She stayed.";
        var second = source.LastIndexOf("He said no.", StringComparison.Ordinal);
        var current = "Morning. " + source;

        Assert.Equal(current.LastIndexOf("He said no.", StringComparison.Ordinal), Anchor.Find(current, source, second, second + 11));
    }

    [Fact]
    public void APassageThatChangedInTheDocIsNotFound()
    {
        var start = Source.IndexOf("She whispered", StringComparison.Ordinal);
        var current = Source.Replace("She whispered the word", "She spoke the word", StringComparison.Ordinal);

        Assert.Null(Anchor.Find(current, Source, start, start + 22));
    }

    [Fact]
    public void AnInsertionIsPlacedByTheWordsEitherSide()
    {
        var at = Source.IndexOf(" against", StringComparison.Ordinal);
        var current = "Added at the top. " + Source;

        Assert.Equal(current.IndexOf(" against", StringComparison.Ordinal), Anchor.Find(current, Source, at, at));
    }

    [Fact]
    public void EditsArePlacedInTheDocAsItIsNowWhateverChangedElsewhere()
    {
        var after = Source.Replace("unbarred", "gave", StringComparison.Ordinal).Replace("empty", "cold", StringComparison.Ordinal);
        var edits = TextChange.Edits(Source, after);
        var current = "A new opening line, typed in the Doc.\n" + Source + " And a new close.";

        var placed = Anchor.Place(current, Source, edits);

        Assert.All(placed, Assert.NotNull);
        Assert.Equal(
            "A new opening line, typed in the Doc.\n" + after + " And a new close.",
            TextChange.Apply(current, [.. placed.Select(edit => edit!)]));
    }

    [Fact]
    public void AnEditWhosePassageChangedIsLeftUnplacedAndTheRestPlaced()
    {
        var after = Source.Replace("unbarred", "gave", StringComparison.Ordinal).Replace("empty", "cold", StringComparison.Ordinal);
        var edits = TextChange.Edits(Source, after);
        var current = Source.Replace("door unbarred", "gate swung open", StringComparison.Ordinal);

        var placed = Anchor.Place(current, Source, edits);

        Assert.NotNull(placed[0]);
        Assert.Null(placed[1]);
    }
}
