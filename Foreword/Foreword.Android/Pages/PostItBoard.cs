using Foreword.Domain.Tasks;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Views;
using Storyworthtelling.Paper;

namespace Foreword.Android.Pages;

/// <summary>
/// The Tasks board's post-its, two to a row (Phase 2 design, the owner's approved mock-up): the
/// suite's post-it (the kit's <see cref="PostIt"/>, which Index's accounts share), cut from the
/// yellow, Foreword's sunrise tint for a repeating task, or the Tasks tab's tint for a shared chore,
/// tilted one way then the other. A job in parts carries the parts left as a stack behind it. A tap
/// opens the task; there is no tick, since only the printed page closes one.
/// </summary>
public static class PostItBoard
{
    private const int MostShownInAStack = 2;
    private const double StackStepXDp = 3;
    private const double StackStepYDp = 4;

    public static View Lay(IReadOnlyList<TaskNote> notes, Func<TaskNote, Task> open)
    {
        var grid = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = 16,
            RowSpacing = 16,
            Padding = new Thickness(0, 8, 0, 0),
        };

        for (var index = 0; index < notes.Count; index++)
        {
            if (index % 2 == 0)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            }

            var view = Note(notes[index], index % 2 == 0 ? PostIt.TiltDegrees : -PostIt.TiltDegrees, open);
            grid.Children.Add(view);
            Grid.SetRow(view, index / 2);
            Grid.SetColumn(view, index % 2);
        }

        return grid;
    }

    /// <summary>The paper each kind is cut from, and its edge.</summary>
    public static (string Tint, string Edge) Paper(PostItPaper paper)
    {
        var tint = paper switch
        {
            PostItPaper.Repeating => PostItTints.From(AppIdentityTokens.ForewordSunriseHex),
            PostItPaper.Shared => PostItTints.From(PaperColorTokens.ActionMark),
            _ => MaterialTokens.PostItHex,
        };
        return (tint, PostItTints.Edge(tint));
    }

    private static View Note(TaskNote note, double tilt, Func<TaskNote, Task> open)
    {
        var (tint, edge) = Paper(note.Paper);

        var title = new Label { Text = note.Title, Style = PaperResources.Token<Style>("CardRowTitle") };
        if (note.Done)
        {
            // A struck line takes the muted ink (DESIGN.md §17).
            title.TextDecorations = TextDecorations.Strikethrough;
            title.TextColor = PaperResources.Colour("InkMuted");
        }

        var content = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                title,
                new Label { Text = note.Line, Style = PaperResources.Token<Style>("CardRowDescription"), TextColor = PaperResources.Colour("InkSoft") },
            },
        };

        var postIt = PostIt.Wrap(tint, edge, content, tilt);
        postIt.MinimumHeightRequest = DesignTokens.Shape.TouchTargetDp * 2;

        var holder = new Grid();
        for (var behind = Math.Min(note.Parts, MostShownInAStack); behind >= 1; behind--)
        {
            var under = PostIt.Wrap(tint, edge, new BoxView { Color = Colors.Transparent }, tilt);
            under.TranslationX = StackStepXDp * behind;
            under.TranslationY = -StackStepYDp * behind;
            under.InputTransparent = true;
            AutomationProperties.SetIsInAccessibleTree(under, false);
            holder.Children.Add(under);
        }

        holder.Children.Add(postIt);

        SemanticProperties.SetDescription(holder, note.Title + ". " + note.Line);
        SemanticProperties.SetHint(holder, "Opens it");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await open(note);
        holder.GestureRecognizers.Add(tap);
        return holder;
    }
}
