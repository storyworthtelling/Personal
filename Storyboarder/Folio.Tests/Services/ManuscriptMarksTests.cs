using System.Text.Json;
using Moq;
using Folio.Domain.Analysis;
using Folio.Domain.Model;
using Folio.Domain.Revising;
using Folio.Infrastructure.Services;
using Folio.Tests.Support;

namespace Folio.Tests.Services;

// The Folio card, boards 4 and 5: the phone lists the report's own marks, opens a mark's passage as it is in the
// Doc today, and settles the mark only once its fix is in the Doc.
public class ManuscriptMarksTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 18, 0, 0, TimeSpan.Zero);
    private const string Text = "Chapter 1\nThe yard was empty.\nShe whispered the word and the door unbarred.\nInside, the glass was warm.\n";

    private readonly TestDatabase database = new();
    private readonly Mock<IManuscriptDoc> doc = new();

    public void Dispose() => database.Dispose();

    private ManuscriptMarks Marks() => new(database, doc.Object, new FakeClock(Now));

    [Fact]
    public async Task TheMarksAreTheReportsOwn()
    {
        var draft = Seed();

        var marks = await Marks().LoadAsync(draft, CancellationToken.None);

        var mark = Assert.Single(marks.Marks);
        Assert.Equal("She whispered the word", mark.Passage);
        Assert.Equal("must", ReadinessTierOf(mark));
        Assert.Empty(marks.Settled);
    }

    [Fact]
    public async Task AMarkOpensOnThePassageAsItIsInTheDocToday()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        var today = "A line typed in the Doc since.\n" + Text;
        doc.Setup(d => d.ReadAsync("doc", "token", It.IsAny<CancellationToken>())).ReturnsAsync(new DocText(today, "rev"));

        var opened = await Marks().OpenAsync(marks, marks.Marks[0], "token", CancellationToken.None);

        Assert.Equal("She whispered the word and the door unbarred.", opened!.Window.Passage);
        Assert.Equal(["Chapter 1", "The yard was empty."], opened.Window.Before);
    }

    [Fact]
    public async Task APassageRewrittenInTheDocDoesNotOpen()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        doc.Setup(d => d.ReadAsync("doc", "token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocText(Text.Replace("She whispered", "She said", StringComparison.Ordinal), "rev"));

        Assert.Null(await Marks().OpenAsync(marks, marks.Marks[0], "token", CancellationToken.None));
    }

    [Fact]
    public async Task AFixWrittenSettlesTheMarkAndUndoOpensItAgain()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        var after = Text.Replace("unbarred", "gave", StringComparison.Ordinal);
        doc.Setup(d => d.WriteAsync("doc", "token", Text, after, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocWrite(DocWriteOutcome.Written, 1, after));
        doc.Setup(d => d.WriteAsync("doc", "token", after, Text, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocWrite(DocWriteOutcome.Written, 1, Text));

        await Marks().FixAsync(marks, marks.Marks[0], Text, after, "token", CancellationToken.None);
        var settled = await Marks().LoadAsync(draft, CancellationToken.None);
        await Marks().UndoAsync(settled, settled.Marks[0], after, Text, "token", CancellationToken.None);
        var reopened = await Marks().LoadAsync(draft, CancellationToken.None);

        Assert.Equal(Now, settled.Settled[marks.Marks[0].Key]);
        Assert.Empty(reopened.Settled);
    }

    [Fact]
    public async Task AFixNotPlacedLeavesTheMarkOpen()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        doc.Setup(d => d.WriteAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocWrite(DocWriteOutcome.NotPlaced, 0, Text));

        var write = await Marks().FixAsync(marks, marks.Marks[0], Text, Text + "x", "token", CancellationToken.None);

        Assert.Equal(DocWriteOutcome.NotPlaced, write.Outcome);
        Assert.Empty((await Marks().LoadAsync(draft, CancellationToken.None)).Settled);
    }

    [Fact]
    public async Task TheChaptersAreTheDocsTodayWithTheirOpenMarks()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        doc.Setup(d => d.ReadAsync("doc", "token", It.IsAny<CancellationToken>())).ReturnsAsync(new DocText(Text, "rev"));

        var opened = await Marks().ChaptersAsync(marks, "token", CancellationToken.None);

        var row = Assert.Single(opened.Rows);
        Assert.Equal(1, row.OpenMarks);
        Assert.Equal(Text, opened.Doc.Text);
    }

    [Fact]
    public async Task AChapterSaveWritesTheWholeDocBeforeAndAfterAndSettlesNothing()
    {
        var draft = Seed();
        var marks = await Marks().LoadAsync(draft, CancellationToken.None);
        var after = Text.Replace("empty", "bare", StringComparison.Ordinal);
        doc.Setup(d => d.WriteAsync("doc", "token", Text, after, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DocWrite(DocWriteOutcome.Written, 1, after));

        var write = await Marks().SaveChapterAsync(marks, Text, after, "token", CancellationToken.None);

        Assert.Equal(DocWriteOutcome.Written, write.Outcome);
        Assert.Empty((await Marks().LoadAsync(draft, CancellationToken.None)).Settled);
    }

    [Fact]
    public async Task ConvertingPointsTheDraftAtTheNewDoc()
    {
        var draft = Seed();
        doc.Setup(d => d.ConvertAsync("doc", "token", It.IsAny<CancellationToken>())).ReturnsAsync(("doc-2", "The Glassmaker"));

        await Marks().ConvertAsync(draft, "doc", "token", CancellationToken.None);

        Assert.Equal("doc-2", (await Marks().LoadAsync(draft, CancellationToken.None)).DocId);
    }

    private static string ReadinessTierOf(PhoneMark mark) => MarkWords.TierWord(mark.Severity);

    private Guid Seed()
    {
        using var context = database.NewContext();
        var novel = new Novel
        {
            Title = "The Glassmaker’s Apprentice",
            GoogleDocId = "doc",
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
            DraftNumber = 3,
            Stage = ProjectStage.Completed,
        };
        novel.ProjectId = novel.Id;
        novel.Source = new SourceText { NovelId = novel.Id, FullText = Text, CharacterCount = Text.Length };
        var craft = CraftReport.Empty with
        {
            LineEdits = [new LineEdit("Chapter 1", "She whispered the word", "", "Wren learns the word in chapter 5.") { Severity = "Must" }],
        };
        novel.Analysis = new BookAnalysis
        {
            NovelId = novel.Id,
            ConsolidatedJson = JsonSerializer.Serialize(BookAnalysisResult.Empty),
            CraftJson = JsonSerializer.Serialize(craft),
        };
        novel.Chapters.Add(new Chapter { NovelId = novel.Id, Number = 1, Label = "Chapter 1", StartOffset = 0, EndOffset = Text.Length });
        context.Novels.Add(novel);
        context.SaveChanges();
        return novel.Id;
    }
}
