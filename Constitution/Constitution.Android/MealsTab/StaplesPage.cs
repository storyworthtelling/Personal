using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;
using Constitution.Domain.Groceries;
using Constitution.Domain.Scraps;
using Constitution.Scrapbook;

namespace Constitution.MealsTab;

/// <summary>
/// The Staples side of the Meals tab (D184): one notepad leaf taped to the crinkled page, a label for each store aisle and a ruled row for each staple.
/// A tap ticks or unticks it; holding one raises its card. Every word is <see cref="StaplesModel"/>'s. The page is rebuilt as the list changes, so it is
/// handed how far it was scrolled and says where it is left.
/// </summary>
internal sealed class StaplesPage : LinearLayout
{
    public const string ScrapId = "meals-staples";

    public StaplesPage(Context context, StaplesModel model, Color hue, int startAt, Action<int> scrolled, Action<StapleRow> tick, Action<StapleRow> hold) : base(context)
    {
        Orientation = Orientation.Vertical;
        if (model.Empty is { } empty)
        {
            AddView(PageFurniture.Sentence(context, empty));
            return;
        }

        var column = ScrapContent.Column(context);
        foreach (var section in model.Sections)
        {
            var label = PaperUi.Headed(ScrapContent.Label(context, section.Label));
            label.SetPadding(0, PaperTheme.Dp(context, DesignTokens.Space.X3), 0, PaperTheme.Dp(context, DesignTokens.Space.X1));
            column.AddView(label);
            column.AddView(Rule(context));
            foreach (var row in section.Rows)
            {
                column.AddView(Row(context, row, hue, tick, hold));
                column.AddView(Rule(context));
            }
        }

        var host = new ScrapHost(context);
        host.SetScraps([new ScrapEntry(ScrapKind.NotepadLeaf, ScrapId, column, Ruled: false)]);
        var scroll = new ScrollView(context);
        scroll.AddView(host, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        var placed = false;
        scroll.LayoutChange += (_, _) =>
        {
            // Put back where it was before the first frame is drawn, so a tick never jumps the list to the top.
            if (!placed)
            {
                placed = true;
                scroll.ScrollTo(0, startAt);
            }
        };
        scroll.ScrollChange += (_, moved) => scrolled(moved.ScrollY);
        AddView(scroll, new LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
    }

    private static LinearLayout Row(Context context, StapleRow staple, Color hue, Action<StapleRow> tick, Action<StapleRow> hold)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));

        var box = new Checkbox(context) { ImportantForAccessibility = ImportantForAccessibility.No };
        box.SetPicked(staple.Needed);
        var size = PaperTheme.Dp(context, DesignTokens.Shape.CheckboxDp);
        row.AddView(box, new LayoutParams(size, size) { MarginEnd = PaperTheme.Dp(context, DesignTokens.Space.X3) });

        var name = PaperUi.Body(context, staple.Name);
        if (staple.Needed)
        {
            name.Typeface = PaperTheme.SansSemibold(context);
            name.Background = PaperUi.Highlight(context, hue);
        }

        var edge = PaperTheme.Dp(context, DesignTokens.Space.X1);
        name.SetPadding(edge, edge, edge, edge);
        row.AddView(name, new LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));

        row.ContentDescription = staple.Name;
        row.StateDescription = staple.Needed ? StapleWords.Needed : StapleWords.NotNeeded;
        row.Clickable = true;
        row.Click += (_, _) => tick(staple);
        row.LongClick += (_, _) => hold(staple);
        PaperUi.NameLongPress(row, StapleWords.HoldLabel);
        return row;
    }

    private static View Rule(Context context)
    {
        var rule = new View(context);
        rule.SetBackgroundColor(ScrapInk.NotepadRule);
        rule.LayoutParameters = new LayoutParams(ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(context, DesignTokens.Shape.HairlineDp));
        return rule;
    }
}
