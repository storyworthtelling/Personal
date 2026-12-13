using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Telecom;
using Android.Views;
using Android.Widget;
using Codex.Domain.Calls;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Ui;

namespace Flyleaf;

/// <summary>
/// Flyleaf's answer screen (Phase 2, release 1). The phone app's full screen opens when a call rings and then
/// shrinks to a strip at the top while the phone is in use, and the lockdown hides that strip, so the call is lost.
/// This screen stays up while the call rings: Answer and Decline go through Telecom (ANSWER_PHONE_CALLS, granted by
/// the policy pass), Phone app opens the phone app's own screen, and once answered here it hands over to the phone
/// app's in-call screen. Answered elsewhere or ended, it closes (<see cref="AnswerScreen.Next"/>).
/// Round four (the owner's approved layout): the caller's photo or initials, a short summary of the week's correspondence
/// (filed included) and their exact words from the last hour, asked of Post as the screen opens (<see cref="CallerBriefCourier"/>)
/// and shown on the lock screen too, by the owner's choice; one bar of Decline and Answer, the phone app a quiet link.
/// Not verified on a device.
/// </summary>
[Activity(
    Label = "Call",
    Exported = false,
    LaunchMode = LaunchMode.SingleTop,
    ExcludeFromRecents = true,
    TaskAffinity = "com.storyworthtelling.focusphone.launcher.call", // not copy: the screen's own task
    Theme = "@style/Theme.FocusPhone.Paper")]
public class CallAnswerActivity : Activity
{
    private const string Tag = "FlyleafCall";
    private const int CheckEveryMs = 500;
    private const int PortraitDp = 112;

    private readonly Handler handler = new(Looper.MainLooper!);
    private CallerPortraitView? portrait;
    private TextView? caller;
    private LinearLayout? week;
    private TextView? reading;
    private TextView? summary;
    private LinearLayout? lastHour;
    private TextView? problem;
    private CallerBriefState? drawn;
    private bool answered;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(27))
        {
            SetShowWhenLocked(true);
            SetTurnScreenOn(true);
        }

        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);
        page.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X12), edge, edge);

        portrait = new CallerPortraitView(this);
        var side = PaperTheme.Dp(this, PortraitDp);
        page.AddView(portrait, new LinearLayout.LayoutParams(side, side) { BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X6) });
        page.AddView(PaperUi.Title(this, "Incoming call"));
        caller = PaperUi.Display(this, CallScreen.Caller);
        caller.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X1), 0, 0);
        page.AddView(caller);

        // This week: the status line while Post reads, then the summary (the owner's choice: shown on the lock screen too).
        week = Section(page, CallerBriefWords.ThisWeek);
        reading = PaperUi.StatusLine(this, CallerBriefWords.Reading(CallScreen.Caller));
        week.AddView(reading);
        summary = PaperUi.Body(this, string.Empty);
        week.AddView(summary);
        week.Visibility = ViewStates.Gone;

        // Last hour: their own words, exactly, as quotations.
        lastHour = Section(page, CallerBriefWords.LastHour);
        lastHour.Visibility = ViewStates.Gone;

        problem = PaperUi.ProblemLine(this, string.Empty);
        problem.Visibility = ViewStates.Gone;
        problem.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X6), 0, 0);
        page.AddView(problem);

        var phoneApp = PaperUi.QuietButton(this, CallerBriefWords.OpenPhoneApp, OpenPhoneApp);
        page.AddView(phoneApp, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X6),
        });

        var scroll = new ScrollView(this);
        scroll.AddView(page);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        root.AddView(PaperUi.BottomBar(this,
            PaperUi.SecondaryButton(this, "Decline", Decline),
            PaperUi.PrimaryButton(this, "Answer", Answer)));
        SetContentView(PaperUi.WrapForTopInset(this, root));

        portrait.Show(CallScreen.Caller, null);
        CallerBriefCourier.Ask(this, CallScreen.Caller, CallScreen.CallerNumber);
    }

    // A labelled part of the page: its label (Label, InkSoft) over whatever it holds.
    private LinearLayout Section(LinearLayout page, string label)
    {
        var section = new LinearLayout(this) { Orientation = Orientation.Vertical };
        section.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X6), 0, 0);
        var heading = PaperUi.Label(this, label);
        heading.SetPadding(0, 0, 0, PaperTheme.Dp(this, DesignTokens.Space.X1));
        section.AddView(heading);
        page.AddView(section);
        return section;
    }

    // One quotation: the words in Serif behind a hairline rule, then when and how in Label.
    private View Quote(LastHourWords words, DateTimeOffset now)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X2), 0, 0);
        var rule = new View(this);
        rule.SetBackgroundColor(PaperTheme.Hairline);
        row.AddView(rule, new LinearLayout.LayoutParams(PaperTheme.Dp(this, DesignTokens.Shape.HairlineDp), ViewGroup.LayoutParams.MatchParent)
        {
            RightMargin = PaperTheme.Dp(this, DesignTokens.Space.X3),
        });
        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var text = PaperUi.Body(this, words.Words);
        text.SetTypeface(PaperTheme.SerifRegular(this), Android.Graphics.TypefaceStyle.Normal);
        column.AddView(text);
        column.AddView(PaperUi.Label(this, CallerBriefWords.When(words, now, TimeZoneInfo.Local)));
        row.AddView(column, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        return row;
    }

    /// <summary>Draws whatever Post has answered since the last look, once per change.</summary>
    private void DrawBrief()
    {
        var state = CallerBriefCourier.State;
        if (state is null)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var shows = state.Week(now);
        week!.Visibility = shows == WeekShows.Nothing ? ViewStates.Gone : ViewStates.Visible;
        reading!.Visibility = shows == WeekShows.Reading ? ViewStates.Visible : ViewStates.Gone;
        summary!.Visibility = shows == WeekShows.Summary ? ViewStates.Visible : ViewStates.Gone;
        summary.Text = state.Summary ?? string.Empty;

        if (ReferenceEquals(state, drawn))
        {
            return;
        }
        drawn = state;
        if (state.Photo is not null)
        {
            portrait!.Show(CallScreen.Caller, state.Photo);
        }
        while (lastHour!.ChildCount > 1)
        {
            lastHour.RemoveViewAt(1);
        }
        foreach (var words in state.LastHour)
        {
            lastHour.AddView(Quote(words, now));
        }
        lastHour.Visibility = state.LastHour.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
    }

    protected override void OnResume()
    {
        base.OnResume();
        Follow();
    }

    protected override void OnPause()
    {
        base.OnPause();
        handler.RemoveCallbacksAndMessages(null);
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (IsFinishing)
        {
            CallerBriefCourier.Forget(); // the photo and the words go with the ring
        }
    }

    /// <summary>Follows the call the listener keeps in <see cref="CallScreen.Current"/> while the screen is in front.</summary>
    private void Follow()
    {
        var (kind, target) = CallScreen.Current;
        switch (AnswerScreen.Next(kind, answered))
        {
            case AnswerScreenStep.Stay:
                caller!.Text = CallScreen.Caller;
                DrawBrief();
                handler.PostDelayed(Follow, CheckEveryMs);
                return;
            case AnswerScreenStep.OpenInCall:
                if (target is not null)
                {
                    CallScreen.Open(target);
                }
                Finish();
                return;
            default:
                Finish();
                return;
        }
    }

    private TelecomManager? Telecom => GetSystemService(TelecomService) as TelecomManager;

    private void Answer()
    {
        var act = TapWatch.Action(FlyleafKeyActions.CallAnswer, KeyActs.Local);
        try
        {
            Telecom!.AcceptRingingCall();
            answered = true;
            act.Succeeded();
            HeadDiagnostics.Current?.Info("Call", AnswerScreen.Line(AnswerScreenAct.Answered));
        }
        catch (Exception e)
        {
            act.Failed("the call didn’t answer");
            HeadDiagnostics.Current?.Warn("Call", AnswerScreen.Line(AnswerScreenAct.AnswerRefused, e.GetType().Name));
            Say("Couldn’t answer from here. Try the phone app.");
        }
    }

    private void Decline()
    {
        var act = TapWatch.Action(FlyleafKeyActions.CallDecline, KeyActs.Local);
        try
        {
#pragma warning disable CS0618, CA1422 // EndCall is deprecated from Android 10 but still ends a call for an ANSWER_PHONE_CALLS holder.
            var ended = Telecom!.EndCall();
#pragma warning restore CS0618, CA1422
            if (!ended)
            {
                throw new InvalidOperationException("Telecom had no call to end.");
            }
            act.Succeeded();
            HeadDiagnostics.Current?.Info("Call", AnswerScreen.Line(AnswerScreenAct.Declined));
            Finish();
        }
        catch (Exception e)
        {
            act.Failed("the call didn’t decline");
            HeadDiagnostics.Current?.Warn("Call", AnswerScreen.Line(AnswerScreenAct.DeclineRefused, e.GetType().Name));
            Say("Couldn’t decline from here. Try the phone app.");
        }
    }

    private void OpenPhoneApp()
    {
        if (CallScreen.Current.Target is { } target && CallScreen.Open(target))
        {
            HeadDiagnostics.Current?.Info("Call", AnswerScreen.Line(AnswerScreenAct.OpenedPhoneApp));
            return;
        }
        HeadLog.Info(Tag, "The phone app’s screen didn’t open from the answer screen.");
        Say("The phone app’s screen didn’t open.");
    }

    private void Say(string words)
    {
        problem!.Text = words;
        problem.Visibility = ViewStates.Visible;
    }
}
