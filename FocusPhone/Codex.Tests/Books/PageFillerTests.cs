using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>A page 400 points tall: twenty lines of text, forty of a note's.</summary>
public sealed class PageFillerTests
{
    private static readonly PageMeasures Page = new(400, 10, 10);

    // Across the foot a line holds three times what one in the margin does.
    private static MarginNote Note(string id, int lines) => new(id, lines, shown => (int)Math.Ceiling((lines - shown) / 3.0));

    private static List<SetRow> Lines(int count, params (int Row, MarginNote Note)[] notes) =>
        [.. Enumerable.Range(0, count).Select(i => new SetRow(20) { Notes = [.. notes.Where(note => note.Row == i).Select(note => note.Note)] })];

    [Fact]
    public void ANoteStandsLevelWithItsLineAndTheNextWaitsItsTurn()
    {
        var page = PageFiller.Fill(Lines(30, (2, Note("a", 5)), (3, Note("b", 2)), (15, Note("c", 1))), 0, Page);

        Assert.Equal(20, page.Tops.Count);
        Assert.Equal([40, 40 + 50 + PageFiller.NoteGap, 300], page.Notes.Select(note => note.Top));
        Assert.All(page.Notes, note => Assert.Equal(NoteGoesOn.Nowhere, note.GoesOn));
        Assert.Equal(400, page.FootTop);
    }

    [Fact]
    public void ThePageEndsEarlyRatherThanPartANoteFromItsLine()
    {
        var rows = Lines(30, (17, Note("a", 12)));

        var first = PageFiller.Fill(rows, 0, Page);
        var second = PageFiller.Fill(rows, first.Tops.Count, Page);

        Assert.Equal(17, first.Tops.Count);
        Assert.Empty(first.Notes);
        Assert.Equal((0, 0), (Assert.Single(second.Notes).Row, second.Notes[0].Top));
    }

    [Fact]
    public void ALongNoteGoesOnAcrossTheFootOfTheSamePage()
    {
        var page = PageFiller.Fill(Lines(30, (1, Note("a", 43))), 0, Page);

        var note = Assert.Single(page.Notes);
        Assert.Equal((13, NoteGoesOn.Below), (note.Shown, note.GoesOn));
        Assert.Equal(400 - 100 - PageFiller.NoteGap, page.FootTop);
        Assert.Equal(14, page.Tops.Count);
    }

    [Fact]
    public void OneLongerThanHalfAPageFinishesAtTheChaptersEnd()
    {
        var page = PageFiller.Fill(Lines(30, (1, Note("a", 70))), 0, Page);

        Assert.Equal(NoteGoesOn.AtTheEnd, Assert.Single(page.Notes).GoesOn);
        Assert.Equal((20, 400), (page.Tops.Count, page.FootTop));
    }

    [Fact]
    public void NotesThatFitNoPageAreStillAllThere()
    {
        var crowd = Enumerable.Range(0, 9).Select(i => Note($"{i}", 12)).ToArray();
        var rows = new List<SetRow> { new(20) { Notes = crowd }, new(20) };

        var page = PageFiller.Fill(rows, 0, Page);

        Assert.Equal(crowd, page.Notes.Select(note => note.Note));
        Assert.Equal(3, page.Notes.Count(note => note.GoesOn == NoteGoesOn.Nowhere));
        Assert.All(page.Notes.Where(note => note.Shown > 0), note => Assert.True(note.Top + (note.Shown + (note.GoesOn == NoteGoesOn.Nowhere ? 0 : 1)) * 10 <= 400));
        Assert.Contains(page.Notes, note => note.Shown == 0);
    }

    [Fact]
    public void WhatIsDrawnIsNeverPartedHoweverTall()
    {
        var page = PageFiller.Fill(Lines(30, (1, Note("a", 30) with { Whole = true })), 0, Page);
        Assert.Equal((30, NoteGoesOn.Nowhere), (page.Notes[0].Shown, page.Notes[0].GoesOn));

        // With no room left under its line, the line and it go over together.
        Assert.Equal(12, PageFiller.Fill(Lines(30, (12, Note("a", 30) with { Whole = true })), 0, Page).Tops.Count);
    }

    [Fact]
    public void AHeadingIsNeverTheLastOnItsPage()
    {
        var rows = Lines(30);
        rows[19] = rows[19] with { Keep = true };

        Assert.Equal(19, PageFiller.Fill(rows, 0, Page).Tops.Count);
        // With everything kept to the next there is nothing to be done but fill the page.
        Assert.Equal(20, PageFiller.Fill([.. rows.Select(row => row with { Keep = true })], 0, Page).Tops.Count);
    }

    [Fact]
    public void APictureWaitsForTheNotesAboveItAndTheSpaceOverALineGoesAtTheTopOfAPage()
    {
        var rows = Lines(3, (0, Note("a", 6)));
        rows[1] = new SetRow(100, Before: 12, Across: true);
        rows[2] = rows[2] with { Before = 12 };

        var page = PageFiller.Fill(rows, 0, Page);

        Assert.Equal([0, 60 + PageFiller.NoteGap, 160 + PageFiller.NoteGap + 12], page.Tops);
        Assert.Equal(0, PageFiller.Fill(rows, 2, Page).Tops[0]);
    }

    [Fact]
    public void EveryRowIsOnOnePageAndEveryNoteBesideItsLine()
    {
        var chance = new Random(7);
        var notes = Enumerable.Range(0, 300).Select(i => (Row: chance.Next(900), Note: Note($"{i}", 1 + chance.Next(1, 90) * chance.Next(0, 2)))).ToArray();
        var rows = Lines(900, notes);
        var seen = new List<string>();
        for (var at = 0; at < rows.Count;)
        {
            var page = PageFiller.Fill(rows, at, Page);
            Assert.NotEmpty(page.Tops);
            foreach (var note in page.Notes)
            {
                Assert.Contains(note.Note, rows[at + note.Row].Notes);
                Assert.True(note.Shown == 0 || note.Top >= page.Tops[note.Row]);
                Assert.True(note.Top + note.Shown * 10 <= page.FootTop + 0.01 || note.Shown == 0);
            }
            Assert.True(page.Tops[^1] + 20 <= page.FootTop + 0.01);
            seen.AddRange(page.Notes.Select(note => note.Note.Id));
            at += page.Tops.Count;
        }
        Assert.Equal(rows.SelectMany(row => row.Notes).Select(note => note.Id), seen);
    }
}
