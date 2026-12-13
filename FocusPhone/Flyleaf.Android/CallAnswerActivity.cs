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

    private readonly Handler handler = new(Looper.MainLooper!);
    private TextView? caller;
    private TextView? problem;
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
        page.AddView(PaperUi.Title(this, "Incoming call"));
        caller = PaperUi.Display(this, CallScreen.Caller);
        caller.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X4), 0, 0);
        page.AddView(caller);
        problem = PaperUi.ProblemLine(this, string.Empty);
        problem.Visibility = ViewStates.Gone;
        problem.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X6), 0, 0);
        page.AddView(problem);

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.AddView(page, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        root.AddView(PaperUi.BottomBar(this,
            PaperUi.SecondaryButton(this, "Decline", Decline),
            PaperUi.SecondaryButton(this, "Phone app", OpenPhoneApp),
            PaperUi.PrimaryButton(this, "Answer", Answer)));
        SetContentView(PaperUi.WrapForTopInset(this, root));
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

    /// <summary>Follows the call the listener keeps in <see cref="CallScreen.Current"/> while the screen is in front.</summary>
    private void Follow()
    {
        var (kind, target) = CallScreen.Current;
        switch (AnswerScreen.Next(kind, answered))
        {
            case AnswerScreenStep.Stay:
                caller!.Text = CallScreen.Caller;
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
