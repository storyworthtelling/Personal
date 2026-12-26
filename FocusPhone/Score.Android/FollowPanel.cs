using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

namespace Score;

/// <summary>
/// The clipping's third side (the approved board 5): the chord being played with its notes and its keys or shape, the bar's
/// beats counted off under it, and the words with their chords, the band moving down them. A tap on a line goes to it.
/// </summary>
internal sealed class FollowPanel : LinearLayout
{
    private readonly FollowAlong follow;
    private readonly BinderArea tab;
    private readonly LinearLayout now;
    private readonly BeatStrokes beats;
    private readonly ScrollView scroll;
    private readonly List<Line> lines = [];
    private (int? Chord, bool Started, bool Blank)? shown;
    private int litRow = int.MinValue;
    private TextView? litBar;

    // One row's views: a chord over its words, or a line of bars.
    private sealed record Line(View Row, TextView? Name, TextView? Text, IReadOnlyDictionary<int, TextView> Bars);

    public FollowPanel(Activity host, FollowAlong follow, BinderArea tab, Action<TimeSpan> goTo, Action turnOver, Action more) : base(host)
    {
        (this.follow, this.tab) = (follow, tab);
        Orientation = Orientation.Vertical;
        SetClipChildren(false);

        var card = new PastedSheet(host, -0.4f) { Clickable = true, LongClickable = true };
        card.Click += (_, _) => turnOver();
        card.LongClick += (_, _) => more();
        PaperUi.NameLongPress(card, "More for this song");
        now = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        now.SetGravity(GravityFlags.CenterVertical);
        card.AddView(now);
        beats = new BeatStrokes(host, follow.Chart.Grid.BeatsInBar, tab.Hue)
        {
            Visibility = follow.Chart.Grid.Steady ? ViewStates.Visible : ViewStates.Gone,
        };
        card.AddView(beats, new LayoutParams(ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(host, BeatStrokes.HeightDp)));
        AddView(card, Pasted(0));

        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        foreach (var row in follow.Rows)
        {
            var line = row.Bars.Count > 0 ? BarsLine(host, row, goTo) : ChordLine(host, row, goTo);
            lines.Add(line);
            column.AddView(line.Row, new LayoutParams(
                row.Bars.Count > 0 ? ViewGroup.LayoutParams.MatchParent : ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        }
        scroll = new ScrollView(host);
        scroll.AddView(column);
        var sheet = new PastedSheet(host, 0.3f);
        sheet.AddView(scroll, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        AddView(sheet, Pasted(1));
    }

    private LayoutParams Pasted(float weight) => new(ViewGroup.LayoutParams.MatchParent, weight > 0 ? 0 : ViewGroup.LayoutParams.WrapContent)
    {
        Weight = weight,
        TopMargin = PaperTheme.Dp(Context!, DesignTokens.Space.X3),
    };

    /// <summary>Sets the panel to a moment of the song, touching only what has changed since the last.</summary>
    public void Show(double time)
    {
        var at = follow.At(time);
        var key = (at.Chord, at.Started, at.Started && follow.Chart.IsBlank(at.Bar));
        if (key != shown)
        {
            shown = key;
            SetCard(follow.Card(at));
        }
        beats.Show(at.Started ? at.Beat + 1 : 0);

        if (at.Row != litRow && scroll.Height > 0) // nothing has a place until it is laid out
        {
            litRow = at.Row;
            for (var row = 0; row < lines.Count; row++)
            {
                SetLook(lines[row], LyricsPage.Look(row, at.Row));
            }
            if (at.Row >= 0)
            {
                // A third of the way down, so the next lines can be read before they come.
                scroll.SmoothScrollTo(0, Math.Max(0, lines[at.Row].Row.Top - (scroll.Height / 3)));
            }
        }

        var bar = at.Row >= 0 ? lines[at.Row].Bars.GetValueOrDefault(at.Bar) : null;
        if (bar != litBar)
        {
            if (litBar is not null)
            {
                litBar.Background = null;
            }
            if (bar is not null)
            {
                bar.Background = PaperUi.Highlight(Context!, tab.Hue);
            }
            litBar = bar;
        }
    }

    private void SetCard(FollowCard card)
    {
        now.RemoveAllViews();
        var guitar = card.Shape is not null;
        now.SetMinimumHeight(PaperTheme.Dp(Context!, guitar ? FretView.HeightDp : KeyboardView.HeightDp));
        var said = new LinearLayout(Context) { Orientation = Orientation.Vertical };
        said.AddView(PaperUi.Secondary(Context!, card.Label));
        var name = PaperUi.Title(Context!, card.Name);
        name.AccessibilityHeading = false; // it changes with the song, so it isn't a place on the page
        name.SetTextColor(tab.Hue);
        said.AddView(name);
        if (card.Line.Length > 0)
        {
            said.AddView(PaperUi.Secondary(Context!, card.Line));
        }
        now.AddView(said, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        if (card.Position is { } position)
        {
            Picture(new KeyboardView(Context!, position, card.Name, tab), KeyboardView.WidthDp, KeyboardView.HeightDp);
        }
        else if (card.Shape is { } shape)
        {
            Picture(new FretView(Context!, shape, card.Name, tab.Hue), FretView.WidthDp, FretView.HeightDp);
        }

        void Picture(View view, int width, int height)
        {
            view.ImportantForAccessibility = ImportantForAccessibility.No; // the words beside it say the chord
            now.AddView(view, new LayoutParams(PaperTheme.Dp(Context!, width), PaperTheme.Dp(Context!, height)));
        }
    }

    private Line ChordLine(Activity host, FollowRow row, Action<TimeSpan> goTo)
    {
        var cell = new LinearLayout(host) { Orientation = Orientation.Vertical, Clickable = true };
        var (x, y) = (PaperTheme.Dp(host, DesignTokens.Space.X2), PaperTheme.Dp(host, DesignTokens.Space.X1));
        cell.SetPadding(x, y, x, y);
        TextView? name = null, text = null;
        if (row.Name is { } chord)
        {
            name = PaperUi.Body(host, chord);
            name.Typeface = PaperTheme.SerifSemibold(host);
            cell.AddView(name);
        }
        if (row.Text.Length > 0)
        {
            text = PaperUi.Body(host, row.Text);
            cell.AddView(text);
        }
        cell.ContentDescription = string.Join(". ", new[] { row.Name, row.Text }.Where(said => !string.IsNullOrEmpty(said)));
        cell.Click += (_, _) => goTo(TimeSpan.FromSeconds(row.At));
        return new Line(cell, name, text, new Dictionary<int, TextView>());
    }

    private Line BarsLine(Activity host, FollowRow row, Action<TimeSpan> goTo)
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        TextView? section = null;
        if (row.Section is { } called)
        {
            section = PaperUi.Heading(host, called);
            column.AddView(section);
        }

        var bars = new Dictionary<int, TextView>();
        var cells = new LinearLayout(host) { Orientation = Orientation.Horizontal, WeightSum = BarGrid.BarsInALine };
        foreach (var bar in row.Bars)
        {
            var said = follow.NamesIn(bar);
            var cell = PaperUi.Body(host, said);
            cell.Typeface = PaperTheme.SerifSemibold(host);
            cell.Gravity = GravityFlags.Center;
            cell.SetMaxLines(2);
            if (said.Length > 5)
            {
                cell.SetTextSize(ComplexUnitType.Sp, DesignTokens.TypeSp.Label);
            }
            cell.ContentDescription = $"Bar {bar.Bar + 1}, {said}";
            cell.Clickable = true;
            cell.Click += (_, _) => goTo(TimeSpan.FromSeconds(follow.Chart.Grid.BarStart(bar.Bar)));
            bars[bar.Bar] = cell;
            cells.AddView(cell, new LayoutParams(0, PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp)) { Weight = 1 });
        }
        column.AddView(cells);
        return new Line(column, null, null, bars);
    }

    private void SetLook(Line line, LyricLook look)
    {
        var isNow = look == LyricLook.Now;
        var ink = look is LyricLook.Now or LyricLook.Coming ? PaperTheme.Ink : PaperTheme.InkSoft;
        foreach (var bar in line.Bars.Values)
        {
            bar.SetTextColor(ink);
        }
        if (line.Bars.Count > 0)
        {
            return;
        }

        line.Row.Background = isNow ? PaperUi.Highlight(Context!, tab.Hue) : null;
        line.Name?.SetTextColor(look is LyricLook.Now or LyricLook.Coming ? tab.Hue : PaperTheme.InkSoft);
        if (line.Text is { } text)
        {
            text.Typeface = isNow ? PaperTheme.SerifSemibold(Context!) : PaperTheme.SansRegular(Context!);
            text.SetTextSize(ComplexUnitType.Sp, isNow ? DesignTokens.TypeSp.Heading : DesignTokens.TypeSp.Body);
            text.SetTextColor(ink);
        }
    }
}

/// <summary>A bar's beats as pencil strokes, each filled in as it is counted.</summary>
internal sealed class BeatStrokes : View
{
    public const int HeightDp = DesignTokens.Space.X4;
    private const float StrokeDp = 5;

    private readonly int count;
    private readonly Paint played = new(PaintFlags.AntiAlias);
    private readonly Paint ahead = new(PaintFlags.AntiAlias) { Color = PaperTheme.Hairline };
    private int counted;

    public BeatStrokes(Context context, int count, Color hue) : base(context)
    {
        this.count = count;
        var unit = context.Resources!.DisplayMetrics!.Density;
        MaterialPainters.Pencil(played, hue, unit);
        foreach (var paint in new[] { played, ahead })
        {
            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = StrokeDp * unit;
            paint.StrokeCap = Paint.Cap.Round;
        }
        ImportantForAccessibility = ImportantForAccessibility.No; // a count four times a second is nothing to read out
    }

    public void Show(int beats)
    {
        if (beats != counted)
        {
            counted = beats;
            Invalidate();
        }
    }

    protected override void OnDraw(Canvas canvas)
    {
        var (gap, half) = (PaperTheme.Dp(Context!, DesignTokens.Space.X2), played.StrokeWidth / 2);
        var each = (Width - (gap * (count - 1f))) / count;
        var y = Height - half;
        for (var beat = 0; beat < count; beat++)
        {
            var x = beat * (each + gap);
            canvas.DrawLine(x + half, y, x + each - half, y, beat < counted ? played : ahead);
        }
    }
}
