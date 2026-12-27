using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Storyworthtelling.Maui;
using AView = Android.Views.View;

namespace Foreword.Android.Pages;

/// <summary>What the reading screens are built from.</summary>
internal static class ReadingParts
{
    public static Label Words(string text, string style) => new() { Text = text, Style = PaperResources.Token<Style>(style) };

    public static Button Act(string text, string style, Func<Task> act)
    {
        var button = new Button { Text = text };
        if (style.Length > 0)
        {
            button.Style = PaperResources.Token<Style>(style);
        }

        button.Clicked += async (_, _) => await act();
        return button;
    }

    /// <summary>One line of a card: what it is, what there is to say of it, and what can be done with it.</summary>
    public static Grid Row(string title, string about, View? act = null)
    {
        var words = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { Words(title, "CardRowTitle") } };
        if (about.Length > 0)
        {
            words.Add(Words(about, "CardRowDescription"));
        }

        var row = new Grid
        {
            Padding = new Thickness(DesignTokens.Space.X4, DesignTokens.Space.X3),
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = DesignTokens.Space.X3,
            Children = { words },
        };
        if (act is not null)
        {
            act.VerticalOptions = LayoutOptions.Center;
            Grid.SetColumn((BindableObject)act, 1);
            row.Add(act);
        }

        return row;
    }

    /// <summary>A card of rows with a hairline between them.</summary>
    public static Border Card(params IEnumerable<View> rows)
    {
        var stack = new VerticalStackLayout();
        foreach (var row in rows)
        {
            if (stack.Count > 0)
            {
                stack.Add(new BoxView { HeightRequest = DesignTokens.Shape.HairlineDp, Color = PaperResources.Colour("Hairline") });
            }

            stack.Add(row);
        }

        return new Border { Style = PaperResources.Token<Style>("GroupCard"), Content = stack };
    }

    /// <summary>A long press that TalkBack offers by its own name.</summary>
    public static void Hold(View view, string name, Action act) => view.HandlerChanged += (_, _) =>
    {
        if (view.Handler?.PlatformView is not AView platform)
        {
            return;
        }

        platform.LongClickable = true;
        platform.LongClick += (_, _) => act();
        ViewCompat.ReplaceAccessibilityAction(platform, AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionLongClick, name, new Held(act));
    };

    private sealed class Held(Action act) : Java.Lang.Object, IAccessibilityViewCommand
    {
        public bool Perform(AView view, AccessibilityViewCommandCommandArguments? arguments)
        {
            act();
            return true;
        }
    }
}
