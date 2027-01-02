using Android.Graphics;
using Android.Views;
using Android.Widget;
using Binding.Domain.Diagnostics;
using Binding.Domain.Things;
using Codex.Domain.Design;
using Codex.Ui;

namespace Binding.Things;

/// <summary>
/// Mending one thing (the approved screen 4). Binding tries first and ticks that off, then asks for one thing at a time. It keeps
/// asking the whole while, so the page knows by itself when the thing is back.
/// </summary>
public sealed class MendPageView(MainActivity host, FrameLayout overlay, Action redraw, string key, Action done) : ThingPage(host, overlay, redraw)
{
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(30);

    private CancellationTokenSource? listening;
    private TriedAlready? tried;
    private int passed;
    private bool answers;
    private bool trying = true;

    private static Infrastructure.Things.ThingDesk Desk => BindingApplication.Things;

    public override string Title => Desk.Book.For(key)?.Thing.Name ?? "Mend";

    public override string Line => answers ? "It’s answering again."
        : trying ? "Trying by itself first"
        : Desk.Book.For(key) is { } entry ? ThingWords.Since(entry, Desk.Now, TimeZoneInfo.Local)
        : "It’s no longer on your list.";

    public override async void Show()
    {
        if (listening is not null || answers)
        {
            return;
        }

        using var mine = listening = new CancellationTokenSource();
        var stop = mine.Token;
        try
        {
            if (tried is null)
            {
                trying = true;
                tried = await Task.Run(() => Desk.TryMendAsync(key, stop));
                answers = tried is null;
                trying = false;
                Redraw();
            }

            while (!answers && !stop.IsCancellationRequested)
            {
                await Task.Delay(Between, stop);
                answers = await Task.Run(() => Desk.IsBackAsync(key, stop));
                if (answers)
                {
                    Redraw();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the page was left
        }
        catch (Exception e)
        {
            HeadLog.Warn(BindingApplication.ThingsTag, "Mending stopped", e);
            trying = false;
            tried ??= new TriedAlready(false);
            Redraw();
        }
        finally
        {
            if (ReferenceEquals(listening, mine))
            {
                listening = null;
            }
        }
    }

    public override void Hide()
    {
        listening?.Cancel();
        listening = null;
    }

    private MendPage? Page()
    {
        if (answers || trying || Desk.Book.For(key) is not { } entry)
        {
            return null;
        }

        var (others, answering) = Desk.Others(key);
        return Mending.For(entry, others, answering, tried, passed);
    }

    public override View BuildView()
    {
        var column = Column(Host, out var scroll);
        if (Page() is not { } page || Desk.Book.For(key) is not { } entry)
        {
            if (trying && !answers)
            {
                column.AddView(PaperUi.StatusLine(Host, "Asking it again, then looking for it at a new address."));
            }

            return scroll;
        }

        ThingNote.AddTo(column, ThingNote.Build(Host, entry.Thing.Kind, page.Cause, page.Why, 0));
        foreach (var step in page.Steps)
        {
            column.AddView(Row(step));
        }

        if (page.Current is null)
        {
            var last = PaperUi.Body(Host, "Nothing has worked yet. Binding keeps asking it, and will say when it answers.");
            last.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X4), 0, 0);
            column.AddView(last);
        }

        return scroll;
    }

    public override View? BuildBottomBar()
    {
        if (answers)
        {
            return PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "Done", done));
        }

        if (Page() is not { } page)
        {
            return null;
        }

        return page.Current is { Act: { } act }
            ? PaperUi.BottomBar(Host, PaperUi.SecondaryButton(Host, "Skip", Skip), PaperUi.PrimaryButton(Host, act, TryNow))
            : PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "Start again", StartAgain));
    }

    private void Skip()
    {
        passed++;
        Redraw();
    }

    private void StartAgain()
    {
        Hide();
        (tried, passed, trying) = (null, 0, true);
        Redraw();
        Show();
    }

    // The thing is asked at once rather than at the next listen; no answer moves on to the next thing to try.
    private async void TryNow()
    {
        var watched = TapWatch.Action(BindingKeyActions.Mend, AnswerWithin);
        try
        {
            var step = $"step {passed + 1}";
            answers = await Task.Run(() => Desk.MendStepAsync(key, step, CancellationToken.None));
            watched.Succeeded();
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            HeadLog.Warn(BindingApplication.ThingsTag, "A mending step stopped", e);
        }

        if (!answers)
        {
            passed++;
        }

        Redraw();
    }

    private View Row(MendStep step)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        var pad = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        row.SetPadding(pad, pad, pad, pad);
        if (step.State == StepState.Now)
        {
            row.Background = PaperUi.Fill(Host, PaperTheme.PaperBright, DesignTokens.ThingNotes.NoteRadiusDp);
            row.Elevation = PaperTheme.Dp(Host, DesignTokens.ThingNotes.NoteLiftDp);
        }

        var size = PaperTheme.Dp(Host, DesignTokens.Space.X6);
        row.AddView(new StepMark(Host, step.State), new LinearLayout.LayoutParams(size, size) { MarginEnd = pad });
        var words = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var title = PaperUi.Body(Host, step.Title);
        if (step.State == StepState.Now)
        {
            title.Typeface = PaperTheme.SansSemibold(Host);
        }

        words.AddView(title);
        words.AddView(PaperUi.Secondary(Host, step.Detail));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.ContentDescription = $"{step.State switch { StepState.Done => "Done", StepState.Now => "Now", _ => "Later" }}: {step.Title}. {step.Detail}";

        var holder = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        holder.AddView(row);
        var rule = new View(Host);
        rule.SetBackgroundColor(PaperTheme.Hairline);
        holder.AddView(rule, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(Host, DesignTokens.Shape.HairlineDp)));
        return holder;
    }

    /// <summary>A tick for what is done, an arrow at what to do now, a ring for what may come. The row says it in words.</summary>
    private sealed class StepMark : View
    {
        private readonly StepState state;
        private readonly Paint pen = new() { AntiAlias = true };

        public StepMark(Android.Content.Context context, StepState state) : base(context)
        {
            this.state = state;
            ImportantForAccessibility = ImportantForAccessibility.No;
            pen.SetStyle(Paint.Style.Stroke);
            pen.StrokeCap = Paint.Cap.Round;
            pen.StrokeJoin = Paint.Join.Round;
            pen.StrokeWidth = PaperTheme.Dp(context, 2);
            pen.Color = state switch
            {
                StepState.Done => PaperTheme.PositiveMark,
                StepState.Now => PaperTheme.ProblemMark,
                _ => PaperTheme.InkMuted,
            };
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            float X(float at) => Width * at;
            float Y(float at) => Height * at;
            using var line = new Android.Graphics.Path();
            switch (state)
            {
                case StepState.Done:
                    line.MoveTo(X(0.2f), Y(0.54f));
                    line.LineTo(X(0.4f), Y(0.73f));
                    line.LineTo(X(0.8f), Y(0.27f));
                    break;
                case StepState.Now:
                    line.MoveTo(X(0.17f), Y(0.5f));
                    line.LineTo(X(0.79f), Y(0.5f));
                    line.MoveTo(X(0.54f), Y(0.25f));
                    line.LineTo(X(0.79f), Y(0.5f));
                    line.LineTo(X(0.54f), Y(0.75f));
                    break;
                default:
                    line.AddCircle(X(0.5f), Y(0.5f), X(0.17f), Android.Graphics.Path.Direction.Cw!);
                    break;
            }

            canvas.DrawPath(line, pen);
        }
    }
}
