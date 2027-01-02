using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Things;

namespace Binding.Things;

/// <summary>One thing on a post-it (the approved screens 3 and 4): its pen drawing, its name, a line, and at most one act.</summary>
public static class ThingNote
{
    public static View Build(
        Context context, ThingKind kind, string name, string line, int place,
        bool problem = false, (string Label, Action Act)? act = null, string? mark = null, Action? open = null)
    {
        var note = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        note.SetGravity(GravityFlags.CenterVertical);
        var (side, foot) = (PaperTheme.Dp(context, DesignTokens.Space.X3), PaperTheme.Dp(context, DesignTokens.Space.X2));
        note.SetPadding(side, foot, side, foot);
        note.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.ListRowMinHeightDp));
        note.Background = PaperUi.Fill(context, Paper(kind), DesignTokens.ThingNotes.NoteRadiusDp);
        note.Elevation = PaperTheme.Dp(context, DesignTokens.ThingNotes.NoteLiftDp);
        note.Rotation = place % 2 == 0 ? -DesignTokens.ThingNotes.TiltDegrees : DesignTokens.ThingNotes.TiltDegrees;

        var size = PaperTheme.Dp(context, DesignTokens.ThingNotes.NoteDrawingDp);
        var drawing = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
        drawing.SetImageResource(Drawing(kind));
        note.AddView(drawing, new LinearLayout.LayoutParams(size, size) { MarginEnd = side });

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var title = PaperUi.Body(context, name);
        title.Typeface = PaperTheme.SansSemibold(context);
        words.AddView(title);
        var said = PaperUi.Secondary(context, line);
        said.SetTextColor(problem ? PaperTheme.ProblemText : PaperTheme.InkSoft);
        words.AddView(said);
        note.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        if (act is { } button)
        {
            note.AddView(PaperUi.SecondaryButton(context, button.Label, button.Act), Beside(side));
        }
        else if (mark is not null)
        {
            var label = PaperUi.Label(context, mark);
            label.SetTextColor(PaperTheme.InkSoft);
            note.AddView(label, Beside(side));
        }

        if (open is not null)
        {
            note.Clickable = true;
            note.Focusable = true;
            note.Click += (_, _) => open();
        }

        return note;
    }

    /// <summary>Lays a note on a page, with room round it for its shadow and its lean.</summary>
    public static void AddTo(LinearLayout column, View note)
    {
        var gap = PaperTheme.Dp(column.Context!, DesignTokens.Space.X1);
        column.AddView(note, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = gap,
            BottomMargin = gap,
            LeftMargin = gap,
            RightMargin = gap,
        });
    }

    private static LinearLayout.LayoutParams Beside(int gap) =>
        new(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginStart = gap };

    private static Color Paper(ThingKind kind) => Color.ParseColor(kind switch
    {
        ThingKind.Light or ThingKind.Plug or ThingKind.Switch => DesignTokens.ThingNotes.Light,
        ThingKind.Speaker or ThingKind.Display or ThingKind.Television => DesignTokens.ThingNotes.Sound,
        ThingKind.Washer or ThingKind.Dryer or ThingKind.Oven or ThingKind.Bed => DesignTokens.ThingNotes.Appliance,
        ThingKind.Thermostat => DesignTokens.ThingNotes.Heating,
        ThingKind.SmokeAlarm => DesignTokens.ThingNotes.Safety,
        ThingKind.Doorbell => DesignTokens.ThingNotes.Door,
        _ => DesignTokens.ThingNotes.Plain,
    });

    // The approved pen drawings, added as the road to each kind of thing is built.
    private static int Drawing(ThingKind kind) => kind switch
    {
        ThingKind.Light => Resource.Drawable.thing_light,
        ThingKind.Plug or ThingKind.Switch => Resource.Drawable.thing_plug,
        ThingKind.Speaker => Resource.Drawable.thing_speaker,
        ThingKind.Display => Resource.Drawable.thing_display,
        ThingKind.Television => Resource.Drawable.thing_television,
        _ => Resource.Drawable.thing_other,
    };
}
