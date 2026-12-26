using Folio.Domain.Markup;
using Folio.Domain.Readiness;
using Folio.Domain.Revising;
using TextChapter = Folio.Domain.Text.ChapterSpan;

namespace Folio.Tests.Revising;

// Board 4: the marks on the phone are the marks the report prints, by chapter, in the report's severity
// colours, filtered from the chips; a settled one is struck through.
public class MarkListTests
{
    private const string Manuscript =
        "Chapter 1\nThe yard was empty.\nChapter 2\nShe whispered the word and the door unbarred.\nThe guildhall faced east.\n";

    private static readonly IReadOnlyList<TextChapter> Chapters =
    [
        new(1, "Chapter 1", 0, Manuscript.IndexOf("Chapter 2", StringComparison.Ordinal)),
        new(2, "Chapter 2", Manuscript.IndexOf("Chapter 2", StringComparison.Ordinal), Manuscript.Length),
    ];

    private static Mark MarkOn(string words, ReadinessTier tier, string key, string provenance = "Edie Torial", string label = "Continuity")
    {
        var start = Manuscript.IndexOf(words, StringComparison.Ordinal);
        return new Mark(MarkKind.Query, tier, start, start + words.Length, label, "A note about " + words, provenance) { FindingKey = key };
    }

    private static MarkedReport Report() => new(
        [
            MarkOn("The guildhall faced east.", ReadinessTier.Must, "f2", "Nick Picker", "Inconsistency"),
            MarkOn("She whispered the word", ReadinessTier.Must, "f1"),
            MarkOn("The yard was empty.", ReadinessTier.Consider, "f0"),
            MarkOn("door unbarred", ReadinessTier.Great, "fkeep"),
        ],
        [])
    {
        ChapterNotes =
        [
            new ChapterNoteList(2, Manuscript.IndexOf("She", StringComparison.Ordinal), true,
                [new ChapterNote(ReadinessTier.Should, "Pacing", "The chapter runs slow.", "Prof. Craft") { FindingKey = "f3" }]),
        ],
    };

    [Fact]
    public void MarksRunByChapterThenWhereTheyFallAndKeepsAreLeftOff()
    {
        var marks = MarkList.From(Report(), Manuscript, Chapters);

        Assert.Equal(["f0", "f3", "f1", "f2"], marks.Select(mark => mark.Key));
        Assert.Equal([1, 2, 2, 2], marks.Select(mark => mark.Chapter));
    }

    [Fact]
    public void AMarkSaysWhoRaisedItWhatAndThePassage()
    {
        var mark = MarkList.From(Report(), Manuscript, Chapters).Single(mark => mark.Key == "f1");

        Assert.Equal("Edie Torial · continuity", mark.Who);
        Assert.Equal("A note about She whispered the word", mark.Note);
        Assert.Equal("She whispered the word", mark.Passage);
        Assert.True(mark.OnAPassage);
    }

    [Fact]
    public void AChapterNoteHasNoPassage()
    {
        var note = MarkList.From(Report(), Manuscript, Chapters).Single(mark => mark.Key == "f3");

        Assert.False(note.OnAPassage);
        Assert.Equal(ReadinessTier.Should, note.Severity);
        Assert.Equal("Prof. Craft · pacing", note.Who);
    }

    [Fact]
    public void ALongPassageIsCutAtAWord()
    {
        Assert.Equal("one two three…", MarkWords.Passage("one two three four", 14));
    }

    [Fact]
    public void TheChipsFilterByTierAndSettledShowsOnlyTheSettled()
    {
        var marks = MarkList.From(Report(), Manuscript, Chapters);
        var settled = new HashSet<string> { "f2" };

        Assert.Equal(["f1", "f2"], MarkList.Filter(marks, new MarkFilter(new HashSet<ReadinessTier> { ReadinessTier.Must }, false), settled).Select(mark => mark.Key));
        Assert.Equal(["f2"], MarkList.Filter(marks, new MarkFilter(new HashSet<ReadinessTier>(), true), settled).Select(mark => mark.Key));
        Assert.Equal(4, MarkList.Filter(marks, MarkFilter.All, settled).Count);
    }

    [Fact]
    public void TheCountsAreSaidAsTheBoardSaysThem()
    {
        var counts = MarkCounts.Of(MarkList.From(Report(), Manuscript, Chapters), new HashSet<string> { "f2" });

        Assert.Equal("4 marks, 1 settled", MarkWords.Summary(counts));
        Assert.Equal("2 must, 1 should, 1 could", MarkWords.Tiers(counts));
        Assert.Equal("Draft 3 · 4 marks, 1 settled", MarkWords.Quiet(3, counts));
    }

    [Fact]
    public void WhereAMarkIsInTheListNamesTheChipThatIsOn()
    {
        Assert.Equal("Mark 1 of 9 must", MarkWords.Position(0, 9, new MarkFilter(new HashSet<ReadinessTier> { ReadinessTier.Must }, false)));
        Assert.Equal("Mark 4 of 41", MarkWords.Position(3, 41, MarkFilter.All));
    }

    [Fact]
    public void TheNextOpenMarkWithAPassageFollowsTheOneJustFixed()
    {
        var marks = MarkList.From(Report(), Manuscript, Chapters);

        Assert.Equal("f2", MarkList.NextOpen(marks, "f1", new HashSet<string>())?.Key);
        Assert.Equal("f0", MarkList.NextOpen(marks, null, new HashSet<string>())?.Key);
        Assert.Null(MarkList.NextOpen(marks, "f2", new HashSet<string>()));
        Assert.Equal("f2", MarkList.NextOpen(marks, null, new HashSet<string> { "f0", "f1" })?.Key);
    }

    [Fact]
    public void ASettledMarkSaysWhen()
    {
        Assert.Equal("Settled in the Doc, 15 Dec", MarkWords.Settled(new DateTimeOffset(2026, 12, 15, 18, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc));
    }
}
