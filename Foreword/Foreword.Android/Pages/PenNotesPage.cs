using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Maui.Views;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>
/// The owner's own handwriting off the reading pages, a chapter at a time (the approved board 12). It is drawn as it was
/// written and nothing reads it. Holding one deletes it, undone from the dog-ear.
/// </summary>
public sealed class PenNotesPage : BinderPage
{
    private readonly IPenNotes pen = IPlatformApplication.Current!.Services.GetRequiredService<IPenNotes>();
    private readonly Label status = Words("", "StatusLine");
    private readonly VerticalStackLayout rows = new();
    private IReadOnlyList<PenNote> notes = [];
    private PenChapter? shown;

    public PenNotesPage()
    {
        Content = new ScrollView
        {
            Content = new VerticalStackLayout { Padding = PaperResources.Token<Thickness>("ScreenPadding"), Children = { status, rows } },
        };
        Wrap(ForewordArea.Today, "Your notes");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        status.Text = "Opening your notes…";
        try
        {
            var read = await pen.LoadAsync(CancellationToken.None);
            notes = read.Notes;
            Show(PenWords.Trouble(read.Status));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Failed("The pen notes couldn’t be opened", failure);
        }
    }

    private void Show(string? trouble = null)
    {
        status.Text = trouble ?? PenWords.Line(notes);
        rows.Clear();
        var chapters = PenWords.Chapters(notes);
        shown = chapters.FirstOrDefault(chapter => chapter.Book == shown?.Book && chapter.Chapter == shown?.Chapter) ?? chapters.FirstOrDefault();
        if (shown is null)
        {
            SetBar();
            return;
        }

        SetBar(Act("Find a chapter", "", FindAsync));
        if (chapters.Count > 1)
        {
            rows.Add(Words(shown.Name, "GroupLabel"));
        }

        rows.Add(Card(PenWords.Rows(notes, shown).Select(NoteRow)));
        rows.Add(Words("Your handwriting as you wrote it. Nothing reads it. Hold one to delete it.", "CardCaption"));
    }

    private View NoteRow(PenRow note)
    {
        var row = Row(note.Title, note.About);
        if (note.Strokes.Count > 0)
        {
            ((VerticalStackLayout)row.Children[0]).Insert(1, new HandwritingView(note.Strokes));
        }

        Hold(row, "Delete", async () => await DeleteAsync(note));
        return row;
    }

    private async Task FindAsync()
    {
        var chapters = PenWords.Chapters(notes);
        if (await PaperCards.Choose(this, "Find a chapter", null, [.. chapters.Select(PenWords.Choice)]) is { } picked)
        {
            shown = chapters.First(chapter => PenWords.Choice(chapter) == picked);
            Show();
        }
    }

    private async Task DeleteAsync(PenRow row)
    {
        var gone = notes.Where(note => row.Ids.Contains(note.Id)).ToList();
        try
        {
            await pen.RemoveAsync(row.Ids, CancellationToken.None);
            notes = [.. notes.Except(gone)];
            Show();
            OfferUndo(row.Strokes.Count > 0 ? "Note deleted" : "Marks deleted", async () => await PutBackAsync(gone));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Failed("A pen note couldn’t be deleted", failure);
        }
    }

    private async Task PutBackAsync(IReadOnlyList<PenNote> gone)
    {
        try
        {
            await pen.AddAsync(gone, CancellationToken.None);
            notes = [.. notes, .. gone];
            Show();
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            Failed("A pen note couldn’t be put back", failure);
        }
    }

    private void Failed(string what, Exception failure)
    {
        MauiLog.Current?.Write("Reading", LogLevel.Warning, what, failure);
        status.Text = $"{what}: {PlainError.Describe(failure, "Google Drive")}";
    }
}
