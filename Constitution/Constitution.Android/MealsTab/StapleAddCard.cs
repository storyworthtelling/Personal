using Android.App;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;
using Constitution.Domain.Groceries;

namespace Constitution.MealsTab;

/// <summary>
/// Add staples (D184): a paper card with one field for a name or several, and under it the ingredients several recipes share, each with a tick. The button
/// counts what it will add. Raised over the whole screen, binder included, as the cuisine card is.
/// </summary>
internal static class StapleAddCard
{
    public static FrameLayout FrameOf(Activity host) => host.FindViewById<FrameLayout>(Android.Resource.Id.Content)!;

    public static void Show(Activity host, IReadOnlyList<StapleSuggestion> suggestions, Action<IReadOnlyList<string>> add)
    {
        var frame = FrameOf(host);
        var chosen = new HashSet<StapleSuggestion>();
        var field = PaperUi.Field(host, StapleWords.AddHint);
        field.SetSingleLine(true);

        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(field);
        column.AddView(PaperUi.Secondary(host, StapleWords.AddHelp));

        IReadOnlyList<string> Names() =>
            StapleEntry.Read(string.Join(',', new[] { field.Text ?? string.Empty }.Concat(suggestions.Where(chosen.Contains).Select(item => item.Name))));

        var addButton = PaperUi.PrimaryButton(host, StapleWords.AddAction(0), () =>
        {
            var names = Names();
            if (names.Count > 0)
            {
                ActionCard.Dismiss(frame);
                add(names);
            }
        });

        void Count()
        {
            var count = Names().Count;
            addButton.Text = StapleWords.AddAction(count);
            addButton.Enabled = count > 0;
        }

        if (suggestions.Count > 0)
        {
            var heading = PaperUi.Headed(PaperUi.Label(host, StapleWords.SuggestedHeading));
            heading.SetPadding(0, PaperTheme.Dp(host, DesignTokens.Space.X4), 0, 0);
            column.AddView(heading);
            foreach (var item in suggestions)
            {
                column.AddView(Row(host, item, on =>
                {
                    _ = on ? chosen.Add(item) : chosen.Remove(item);
                    Count();
                }));
            }
        }

        var cancel = PaperUi.SecondaryButton(host, "Cancel", () => ActionCard.Dismiss(frame));
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X2);
        var buttons = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        buttons.SetPadding(0, PaperTheme.Dp(host, DesignTokens.Space.X3), 0, 0);
        buttons.AddView(cancel, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginEnd = gap });
        buttons.AddView(addButton, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        column.AddView(buttons);

        field.TextChanged += (_, _) => Count();
        Count();
        ActionCard.ShowBody(host, frame, StapleWords.AddTitle, null, column);
    }

    private static LinearLayout Row(Activity host, StapleSuggestion item, Action<bool> picked)
    {
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal, Clickable = true };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        var box = new Checkbox(host);
        var size = PaperTheme.Dp(host, DesignTokens.Shape.CheckboxDp);
        row.AddView(box, new LinearLayout.LayoutParams(size, size) { MarginEnd = PaperTheme.Dp(host, DesignTokens.Space.X3) });
        row.AddView(PaperUi.Body(host, item.Name), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        row.AddView(PaperUi.Secondary(host, StapleWords.Recipes(item.Recipes)));
        var on = false;
        row.Click += (_, _) =>
        {
            on = !on;
            box.SetPicked(on);
            picked(on);
        };
        return row;
    }
}
