using Microsoft.Extensions.DependencyInjection;
using Folio.Domain.Asking;
using Folio.Domain.Diagnostics;
using Folio.Domain.Reading;
using Folio.Infrastructure.Services;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Paper;

namespace Folio.Android.Pages;

/// <summary>
/// Asking one reader a question about a draft it read (the Folio card, board 2, the owner's approved
/// mock-up). The conversation lies on the desk: each question a slip, each answer a letter signed by the
/// reader, postmarked with the draft it read, its quotes set off beside the chapter they came from.
///
/// <para>The line over the field says how long the book stays open (<see cref="ReaderAsk.OpenLine"/>):
/// a question inside the hour reads it from the cache, one after it rereads it at the first question's
/// price. While an answer is being written the line says so, and a failure is said under it, plainly;
/// the question stays in the field to send again.</para>
/// </summary>
public sealed class ReaderPage : FolioBinderPage
{
    private readonly Guid subjectId;
    private readonly Persona reader;
    private readonly string postmark;
    private readonly bool outline;
    private readonly VerticalStackLayout letters = new() { Spacing = DesignTokens.Space.X3 };
    private readonly Label openLine = new() { Style = PaperResources.Token<Style>("StatusLine") };
    private readonly Label problem = new() { Style = PaperResources.Token<Style>("ErrorLabel"), IsVisible = false };
    private readonly Entry field = new() { Placeholder = "", ReturnType = ReturnType.Send };
    private readonly Button ask = new() { Text = "Ask" };
    private readonly ScrollView scroll;
    private DateTimeOffset? openUntil;

    public ReaderPage(Guid draftId, string personaId, int draftNumber, string line)
        : this(draftId, personaId, $"Draft {draftNumber}", line, outline: false)
    {
    }

    /// <summary>
    /// Asking a reader about an outline (board 9) rather than a draft: the same conversation, with no hour to
    /// keep, since an outline is short enough to read again for each question.
    /// </summary>
    public static ReaderPage ForOutline(OutlineView view, Persona reader) =>
        new(view.Id, reader.Id, $"Outline {view.Number}", $"{reader.Name} · about the outline of {view.Title}", outline: true);

    private ReaderPage(Guid subjectId, string personaId, string postmark, string line, bool outline)
    {
        this.subjectId = subjectId;
        this.postmark = postmark;
        this.outline = outline;
        reader = PersonaCatalogue.ById(personaId);
        field.Placeholder = $"Ask {ReaderAsk.FirstName(reader)} something";
        field.MaxLength = ReaderAsk.MaxQuestionLength;
        SemanticProperties.SetDescription(field, field.Placeholder);

        scroll = new ScrollView
        {
            Padding = PaperResources.Token<Thickness>("ScreenPadding"),
            Content = new VerticalStackLayout
            {
                Spacing = DesignTokens.Space.X3,
                Children = { DeskPaper.Strip(line), letters },
            },
        };
        Content = scroll;

        Wrap(FolioArea.Shelf, reader.ReaderName ?? reader.Name);
        SetBackdrop(new GraphicsView { Drawable = new DeskDrawable() });

        ask.Clicked += (_, _) => _ = Ask();
        field.Completed += (_, _) => _ = Ask();
        var row = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = DesignTokens.Space.X2,
        };
        row.Children.Add(field);
        row.Children.Add(ask);
        Grid.SetColumn(ask, 1);
        SetBar(new VerticalStackLayout { Spacing = DesignTokens.Space.X1, Children = { openLine, problem, row } });
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            ReaderConversation conversation;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                conversation = outline
                    ? await scope.ServiceProvider.GetRequiredService<OutlineQuestions>()
                        .LoadAsync(subjectId, reader.Id, CancellationToken.None)
                    : await scope.ServiceProvider.GetRequiredService<ReaderQuestions>()
                        .LoadAsync(subjectId, reader.Id, CancellationToken.None);
            }

            letters.Children.Clear();
            foreach (var turn in conversation.Turns)
                Show(turn);
            openUntil = conversation.OpenUntil;
            SayOpen();
        }
        catch (Exception ex)
        {
            Problem("The conversation couldn’t be opened: " + PlainError.Describe(ex));
        }
    }

    private async Task Ask()
    {
        var question = field.Text ?? string.Empty;
        if (ReaderAsk.Refusal(question) is { } refusal)
        {
            Problem(refusal);
            return;
        }

        var watch = MauiTapWatch.Action(FolioKeyActions.AskReader, TimeSpan.FromMinutes(4));
        var now = DateTimeOffset.UtcNow;
        var rereading = openUntil is not { } until || until <= now;
        problem.IsVisible = false;
        ask.IsEnabled = false;
        field.IsEnabled = false;
        openLine.Text = outline
            ? $"{ReaderAsk.FirstName(reader)} is reading the outline and writing back."
            : ReaderAsk.Asking(reader, rereading);
        try
        {
            ReaderAnswer answer;
            using (var scope = IPlatformApplication.Current!.Services.CreateScope())
            {
                answer = outline
                    ? await scope.ServiceProvider.GetRequiredService<OutlineQuestions>()
                        .AskAsync(subjectId, reader.Id, question, CancellationToken.None)
                    : await scope.ServiceProvider.GetRequiredService<ReaderQuestions>()
                        .AskAsync(subjectId, reader.Id, question, CancellationToken.None);
            }

            watch.Succeeded();
            Show(new AskedTurn(question.Trim(), answer, now));
            field.Text = string.Empty;
            openUntil = now + ReaderAsk.OpenFor;
            SayOpen();
            await scroll.ScrollToAsync(letters, ScrollToPosition.End, animated: true);
        }
        catch (Exception ex)
        {
            watch.Failed("the reader didn’t answer");
            SayOpen();
            Problem(PlainError.Describe(ex, "Claude"));
        }
        finally
        {
            ask.IsEnabled = true;
            field.IsEnabled = true;
        }
    }

    private void SayOpen() =>
        openLine.Text = outline ? string.Empty : ReaderAsk.OpenLine(reader, openUntil, DateTimeOffset.UtcNow, TimeZoneInfo.Local);

    private void Problem(string sentence)
    {
        problem.Text = sentence;
        problem.IsVisible = true;
    }

    // One question and its answer: a slip on the right, then the letter, turned a little each way.
    private void Show(AskedTurn turn)
    {
        letters.Add(new Border
        {
            Stroke = PaperResources.Colour("Hairline"),
            StrokeThickness = DesignTokens.Shape.HairlineDp,
            BackgroundColor = PaperResources.Colour("PaperDeep"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = Storyworthtelling.Maui.DesignTokens.Shape.RadiusCard },
            Padding = new Thickness(DesignTokens.Space.X3),
            Margin = new Thickness(DesignTokens.Space.X8, 0, 0, 0),
            Rotation = 0.6,
            Content = new VerticalStackLayout
            {
                Children =
                {
                    new Label { Text = "You asked", FontFamily = "SansSemibold", FontSize = PaperResources.Token<double>("LabelSize"), TextColor = PaperResources.Colour("InkSoft") },
                    new Label { Text = turn.Question, FontSize = PaperResources.Token<double>("SecondarySize") },
                },
            },
        });

        var letter = new VerticalStackLayout { Spacing = DesignTokens.Space.X2 };
        letter.Add(new Label
        {
            Text = $"{postmark} · {turn.AskedAt.ToLocalTime():d MMM}",
            FontFamily = "SansSemibold",
            FontSize = PaperResources.Token<double>("LabelSize"),
            TextColor = FolioAreas.Identity,
            HorizontalOptions = LayoutOptions.End,
            Rotation = -6,
        });
        foreach (var paragraph in turn.Answer.Answer.Split("\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            letter.Add(new Label { Text = paragraph, FontSize = PaperResources.Token<double>("BodySize"), LineHeight = 1.3 });

        foreach (var quote in turn.Answer.Quotes)
        {
            var words = new VerticalStackLayout
            {
                Children =
                {
                    new Label { Text = $"“{quote.Text}”", FontFamily = "Serif", FontSize = PaperResources.Token<double>("SecondarySize") },
                    new Label { Text = quote.Chapter, FontSize = PaperResources.Token<double>("LabelSize"), TextColor = PaperResources.Colour("InkSoft") },
                },
            };
            var rule = new BoxView { WidthRequest = 2, Color = FolioAreas.Identity };
            var block = new Grid
            {
                ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)],
                ColumnSpacing = DesignTokens.Space.X2,
            };
            block.Children.Add(rule);
            block.Children.Add(words);
            Grid.SetColumn(words, 1);
            letter.Add(block);
        }

        letter.Add(new Label
        {
            Text = ReaderAsk.FirstName(reader),
            FontFamily = "SerifSemibold",
            FontSize = PaperResources.Token<double>("SecondarySize"),
            HorizontalOptions = LayoutOptions.End,
        });

        var card = DeskPaper.Card(letter);
        card.Rotation = -0.5;
        card.Margin = new Thickness(0, 0, DesignTokens.Space.X3, 0);
        letters.Add(card);
    }
}
