using Android.Accounts;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Design;
using Watch.Domain.Keys;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

[assembly: Application(Label = "Wave", AllowBackup = false, Theme = "@android:style/Theme.DeviceDefault.NoActionBar")] // not copy: the app's name, which only the watch's settings and app list show (A48)

namespace Wave.Wear;

/// <summary>
/// The sign-in check (A83, P14 C1), for the owner to run once on the watch before Wave streams: does this watch's own
/// Google account issue Wave a read-only Drive token, and does a consent screen appear first; and does the phone's
/// handover (B3, Score's listener) answer. Each step is a line on the screen (<see cref="WaveWords.Probe"/>) and a line in
/// logcat (<see cref="KeyLogLines"/>), saying what it found by fixed words and a count, never a token or an account. A
/// token that comes is dropped, not shown, kept or written down. It has no launcher entry: adb starts it
/// (<c>adb shell am start -n com.storyworthtelling.focusphone.audio/com.storyworthtelling.focusphone.audio.wave.SignInCheckActivity</c>).
/// Every blocking call runs on the pool, bounded; the screens it opens (the account picker, the consent screen) wait for
/// the owner at most <see cref="WaveWaits.Screen"/>. No mockup draws it: it takes Dash's column insets.
/// </summary>
[Activity(Name = WatchIdentity.WaveSignInCheckName, Exported = true)]
public sealed class SignInCheckActivity : Activity
{
    private const int PickCode = 7101;
    private const int ConsentCode = 7102;

    private readonly Lock gate = new();
    private LinearLayout column = null!;
    private TaskCompletionSource<Result>? screen;
    private Account? picked;
    private bool started;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var radius = Math.Min(Resources!.DisplayMetrics!.WidthPixels, Resources.DisplayMetrics.HeightPixels) / 2f;
        var side = (int)Math.Round(DashLayout.RowLeft * radius);
        var top = (int)Math.Round(DashLayout.TitleCentre * radius);

        var root = new ScrollView(this) { Focusable = true, FocusableInTouchMode = true, VerticalScrollBarEnabled = false };
        root.SetBackgroundColor(WatchPaints.Of(WatchTokens.Ground));
        column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        column.SetPadding(side, top, side, top);
        root.AddView(column, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        SetContentView(root);
        root.RequestFocus();

        var heading = new WatchTextView(this) { Type = WatchType.Glance, Weight = WatchWeight.SemiBold, Label = WaveWords.CheckHeading };
        column.AddView(heading, Wide());
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (started)
        {
            return;
        }
        started = true;
        Task.Run(CheckAsync);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        lock (gate)
        {
            if (requestCode == PickCode && resultCode == Result.Ok && data?.GetStringExtra(AccountManager.KeyAccountName) is { Length: > 0 } chosen)
            {
                picked = new Account(chosen, WatchGoogleAccount.GoogleType);
            }
            screen?.TrySetResult(resultCode);
        }
    }

    // The check, on the pool: each step said on the screen and in logcat, in order.
    private async Task CheckAsync()
    {
        try
        {
            var context = ApplicationContext!;
            var watch = new WatchGoogleAccount(context);
            var account = Accounts(watch) ?? await PickAsync();
            var watchGave = account is null ? Skip() : await AccountManagerAsync(watch, account);
            var phone = new ScoreKeys(context);
            await PhoneAsync(phone);

            var source = new WatchTokenSource(watch, phone, () => DateTimeOffset.UtcNow);
            var verdict = await source.TokenAsync(CancellationToken.None);
            Said(ProbeStep.Verdict, SignInVerdict.Of(verdict.From));
            if (WaveWords.For(verdict.Trouble) is { } trouble)
            {
                Say(trouble);
            }
            if (watchGave)
            {
                WaveLog.Info("KEYS the sign-in check is done; the watch’s own account gave a token");
            }
            else
            {
                WaveLog.Info("KEYS the sign-in check is done");
            }
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or InvalidOperationException or TimeoutException or System.OperationCanceledException)
        {
            WaveLog.Quiet("KEYS the sign-in check stopped", failure);
            Say(WaveWords.CheckStopped);
        }
    }

    // Step one: the Google accounts the watch lets Wave see, by count; the first, if any.
    private Account? Accounts(WatchGoogleAccount watch)
    {
        var accounts = watch.Accounts();
        Said(ProbeStep.Accounts, accounts.Length > 0 ? ProbeOutcome.Found : ProbeOutcome.NoneVisible, accounts.Length);
        return accounts.FirstOrDefault();
    }

    // Step two, with none seen: the system's account picker, if this watch has one, and what the owner chose.
    private async Task<Account?> PickAsync()
    {
        var pick = AccountManager.NewChooseAccountIntent(null, null, [WatchGoogleAccount.GoogleType], null, null, null, null);
        if (pick?.ResolveActivity(PackageManager!) is null)
        {
            Said(ProbeStep.Picker, ProbeOutcome.NoPicker);
            return null;
        }

        Said(ProbeStep.Picker, ProbeOutcome.PickerShown);
        var result = await ShowAsync(pick, PickCode);
        Account? chosen;
        lock (gate)
        {
            chosen = picked;
        }
        Said(ProbeStep.Picker, result == Result.Ok && chosen is not null ? ProbeOutcome.Chosen : ProbeOutcome.Cancelled);
        return chosen;
    }

    private bool Skip()
    {
        Said(ProbeStep.AccountManager, ProbeOutcome.Skipped);
        return false;
    }

    // Steps three and four: a token with no screen, then, if Google asked for one, the consent screen and a second ask.
    private async Task<bool> AccountManagerAsync(WatchGoogleAccount watch, Account account)
    {
        var answer = await watch.TokenAsync(account, CancellationToken.None);
        Said(ProbeStep.AccountManager, OutcomeOf(answer));
        if (answer is not AccountConsent || watch.Consent is not { } consent)
        {
            return answer is AccountToken;
        }

        Said(ProbeStep.Consent, ProbeOutcome.ConsentShown);
        if (await ShowAsync(consent, ConsentCode) != Result.Ok)
        {
            Said(ProbeStep.Consent, ProbeOutcome.Cancelled);
            return false;
        }
        var again = await watch.TokenAsync(account, CancellationToken.None);
        Said(ProbeStep.Consent, OutcomeOf(again));
        return again is AccountToken;
    }

    // Step five: the phone's handover, by Score's listener.
    private async Task PhoneAsync(ScoreKeys phone)
    {
        var reply = await phone.AskWithReachAsync(new TokenAsk(TokenScope.DriveReadOnly), CancellationToken.None);
        Said(ProbeStep.Phone, SignInVerdict.OfPhone(reply.Answer, reply.PhoneFound));
    }

    private static ProbeOutcome OutcomeOf(WatchAccountAnswer answer) => answer switch
    {
        AccountToken => ProbeOutcome.Issued,
        AccountConsent => ProbeOutcome.ConsentNeeded,
        AccountMissing { Why: AccountTrouble.NoAccount } => ProbeOutcome.Skipped,
        AccountMissing { Why: AccountTrouble.Refused } => ProbeOutcome.Refused,
        _ => ProbeOutcome.Failed,
    };

    // Opens a screen of the system's on the main thread and waits for the owner, at most WaveWaits.Screen.
    private async Task<Result> ShowAsync(Intent intent, int code)
    {
        var shown = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            screen = shown;
        }
        RunOnUiThread(() => StartActivityForResult(intent, code));
        try
        {
            return await shown.Task.WaitAsync(WaveWaits.Screen);
        }
        catch (TimeoutException)
        {
            WaveLog.Warn("KEYS the screen the check opened wasn’t answered in time");
            return Result.Canceled;
        }
    }

    // A step's line in logcat and its sentence on the screen.
    private void Said(ProbeStep step, ProbeOutcome outcome, int count = 0)
    {
        WaveLog.Info(KeyLogLines.Probe(step, outcome, count));
        Say(WaveWords.Probe(step, outcome, count));
    }

    private void Say(string sentence) => RunOnUiThread(() =>
    {
        if (IsFinishing || IsDestroyed)
        {
            return;
        }
        var line = new WatchTextView(this) { Sentence = sentence };
        column.AddView(line, Wide());
    });

    private static LinearLayout.LayoutParams Wide() => new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
}
