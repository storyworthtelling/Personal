using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class BookTabsTests
{
    private static OutlineEntry Chapter(string name, string number = "") => new(name, number, "", null);

    private static OutlineEntry Scripture(string book, int chapter) => new($"{book} {chapter}", "", book, chapter);

    private static string Said(IReadOnlyList<OutlineEntry> book, int? at)
    {
        var (tabs, open) = BookTabs.For(book, at);
        return string.Join(" | ", tabs.Select((tab, i) => i == open ? $"[{tab.Label}]" : tab.Label));
    }

    [Fact]
    public void ABookInPartsHasATabForEach()
    {
        var book = new[] { Chapter("Preface"), Chapter("Part One: The Ice"), Chapter("1. The Bay", "1"), Chapter("Part Two"), Chapter("2. The Thaw", "2"), Chapter("Notes") };

        Assert.Equal("[Contents] | Part One | Part Two | Notes", Said(book, null));
        Assert.Equal("Contents | Part One | [Part Two] | Notes", Said(book, 4));
        Assert.Equal("Contents | Part One | Part Two | [Notes]", Said(book, 5));
    }

    [Fact]
    public void OneWithoutIsTabbedInStretches()
    {
        var book = Enumerable.Range(1, 30).Select(i => Chapter($"{i}. Night {i}", $"{i}")).ToList();

        Assert.Equal("Contents | 1 to 5 | 6 to 10 | [11 to 15] | 16 to 20 | 21 to 25 | 26 to 30", Said(book, 12));
        Assert.Equal("Contents | Chapter 1 | [Chapter 2]", Said(book[..2], 1));
        Assert.Equal("Contents | [Prologue]", Said([Chapter("Prologue")], 0));
        Assert.Equal("Contents | [Text]", Said([Chapter("")], 0));
    }

    [Fact]
    public void ABibleHasTheBookBeingReadAndWhatFollowsTheLast()
    {
        var book = new[] { Chapter("Foreword"), Scripture("Joel", 1), Scripture("Joel", 2), Scripture("Amos", 1), Chapter("Maps"), Chapter("Index") };

        Assert.Equal("[Books] | Maps | Index", Said(book, null));
        Assert.Equal("Books | Maps | Index", Said(book, 0));
        Assert.Equal("Books | [Joel] | Maps | Index", Said(book, 2));
        Assert.Equal("Books | Maps | [Index]", Said(book, 5));
        Assert.Equal(new BookTab("Amos", 3, IsBook: true), BookTabs.For(book, 3).Tabs[1]);
    }

    [Fact]
    public void TheOutlineNotesTheChaptersThatShowAsTheyPass()
    {
        BookChapter[] book = [new("7", "The Long Freeze", [], []), new("", "", [], []), new("", "Amos 1", [], []) { Group = "Amos", Scripture = new ScriptureChapter(29, 1, [], [], []) }];
        var outline = new BookOutline();

        Assert.Equal(book, outline.Noting(book));

        Assert.Equal([new OutlineEntry("7. The Long Freeze", "7", "", null), new OutlineEntry("Amos 1", "", "Amos", 1)], outline.Entries);
        Assert.Equal(outline.Entries, BookOutline.Of(book).Entries);
    }
}
