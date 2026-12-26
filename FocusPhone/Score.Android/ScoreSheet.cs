using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Materials.Android;
using Path = Android.Graphics.Path;

namespace Score;

/// <summary>Written music set to the width it is given, a line of it to a view, so only the lines on the screen are drawn.</summary>
internal sealed class ScoreSheet : LinearLayout
{
    /// <summary>The space between two lines of the staff, as the boards drew them.</summary>
    public const float LineSpaceDp = 6.5f;
    public const float PianoSpaceDp = 5.4f;

    private readonly WrittenScore score;
    private readonly ScoreInk ink;
    private readonly Color hue;
    private int setFor;
    private int bar = -1;

    /// <param name="hue">The band's, as the song reaches each bar.</param>
    public ScoreSheet(Context context, WrittenScore score, float spaceDp, Color hue) : base(context)
    {
        this.score = score;
        this.hue = hue;
        ink = new ScoreInk(context, spaceDp * context.Resources!.DisplayMetrics!.Density);
        Orientation = Orientation.Vertical;
    }

    /// <summary>Moves the band to a bar, or takes it off with -1.</summary>
    /// <returns>The line it has just moved to, to bring onto the screen, or null while it stays on the same one.</returns>
    public View? Follow(int bar)
    {
        if (bar == this.bar)
        {
            return null;
        }

        var before = LineOf(this.bar);
        this.bar = bar;
        before?.Mark(bar);
        var line = LineOf(bar);
        line?.Mark(bar);
        return line == before ? null : line;
    }

    private ScoreLine? LineOf(int bar) => Enumerable.Range(0, ChildCount).Select(GetChildAt).OfType<ScoreLine>().FirstOrDefault(line => line.Holds(bar));

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        if (width > 0 && width != setFor)
        {
            setFor = width;
            RemoveAllViewsInLayout();
            foreach (var system in ScoreEngraver.Engrave(score, width / ink.Space, ink.Measure))
            {
                var line = new ScoreLine(Context!, system, ink, hue, ChartPages.Spoken(score, system.From, system.Until));
                line.Mark(bar);
                AddViewInLayout(line, -1, new LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)Math.Ceiling(system.Height * system.Scale * ink.Space))
                {
                    TopMargin = PaperTheme.Dp(Context!, DesignTokens.Space.X2),
                }, true);
            }
        }
        base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
    }
}

/// <summary>The paints a score is drawn with, and how wide its lettering comes out.</summary>
internal sealed class ScoreInk
{
    private readonly float largest;

    public ScoreInk(Context context, float space)
    {
        Space = space;
        largest = PaperTheme.Sp(context, DesignTokens.TypeSp.Heading);
        Lettering.SetTypeface(PaperTheme.SansRegular(context));
        Line.SetStyle(Paint.Style.Stroke);
    }

    /// <summary>The space between two staff lines, in pixels.</summary>
    public float Space { get; }

    public Paint Fill { get; } = new(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };

    public Paint Line { get; } = new(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };

    public Paint Lettering { get; } = new(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };

    /// <summary>The lettering's paint, sized for what it is.</summary>
    public Paint For(ScoreLettering kind)
    {
        Lettering.TextSize = Math.Min(largest, (float)ScoreEngraver.Size(kind) * Space);
        Lettering.Color = kind switch
        {
            ScoreLettering.NotHeard => PaperTheme.ProblemText,
            ScoreLettering.BarNumber => PaperTheme.InkSoft,
            _ => PaperTheme.Ink,
        };
        return Lettering;
    }

    public double Measure(string text, ScoreLettering kind) => For(kind).MeasureText(text) / Space;
}

/// <summary>One line of a score.</summary>
internal sealed class ScoreLine : View
{
    private readonly ScoreSystem system;
    private readonly ScoreInk ink;
    private readonly Color hue;
    private Drawable? band;

    public ScoreLine(Context context, ScoreSystem system, ScoreInk ink, Color hue, string spoken) : base(context)
    {
        this.hue = hue;
        this.system = system;
        this.ink = ink;
        ContentDescription = spoken;
    }

    public bool Holds(int bar) => bar >= system.From && bar < system.Until;

    /// <summary>Puts the band behind a bar, or takes it off when the bar is on another line.</summary>
    public void Mark(int bar)
    {
        band = null;
        if (system.BandOf(bar) is { } box)
        {
            band = PaperUi.Highlight(Context!, hue);
            band.SetBounds((int)(box.Left * ink.Space), (int)(box.Top * ink.Space), (int)(box.Right * ink.Space), (int)(box.Bottom * ink.Space));
        }
        Invalidate();
    }

    // The canvas is scaled to the staff, so everything is drawn at the engraver's own measures; lettering is set in
    // pixels, which keeps its shapes crisp.
    protected override void OnDraw(Canvas canvas)
    {
        band?.Draw(canvas);
        canvas.Scale((float)system.Scale, (float)system.Scale);
        foreach (var word in system.Words)
        {
            canvas.DrawText(word.Text, (float)word.X * ink.Space, (float)word.Y * ink.Space, ink.For(word.Kind));
        }

        canvas.Scale(ink.Space, ink.Space);
        foreach (var line in system.Lines)
        {
            ink.Line.StrokeWidth = (float)line.Thickness;
            canvas.DrawLine((float)line.X1, (float)line.Y1, (float)line.X2, (float)line.Y2, ink.Line);
        }
        foreach (var sign in system.Signs)
        {
            canvas.Save();
            canvas.Translate((float)sign.X, (float)sign.Y);
            canvas.DrawPath(MaterialPainters.PathFor(MusicGlyphs.Of(sign.Sign).Path), ink.Fill);
            canvas.Restore();
        }

        using var shape = new Path();
        foreach (var beam in system.Beams)
        {
            shape.Rewind();
            shape.MoveTo((float)beam.X1, (float)beam.Y1);
            shape.LineTo((float)beam.X2, (float)beam.Y2);
            shape.LineTo((float)beam.X2, (float)(beam.Y2 + beam.Depth));
            shape.LineTo((float)beam.X1, (float)(beam.Y1 + beam.Depth));
            shape.Close();
            canvas.DrawPath(shape, ink.Fill);
        }
        foreach (var tie in system.Ties)
        {
            var (bow, inner) = tie.Bow;
            var quarter = (tie.X2 - tie.X1) / 4;
            shape.Rewind();
            shape.MoveTo((float)tie.X1, (float)tie.Y);
            shape.CubicTo((float)(tie.X1 + quarter), (float)bow, (float)(tie.X2 - quarter), (float)bow, (float)tie.X2, (float)tie.Y);
            shape.CubicTo((float)(tie.X2 - quarter), (float)inner, (float)(tie.X1 + quarter), (float)inner, (float)tie.X1, (float)tie.Y);
            shape.Close();
            canvas.DrawPath(shape, ink.Fill);
        }
    }
}
