using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Telecom;
using Android.Views;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Design;
using Watch.Ui.Wear;

namespace Dash.Wear;

/// <summary>
/// A call back from a person's conversation (Release 2, the owner's approved mock-up "Call back"; the owner's ruling: the LTE
/// watch does what the phone does in Post). "Calling Lee." while Post is asked for the number its own Call would ring
/// (<see cref="DashDialAsk"/>); the watch then places the call itself through Telecom, and the system's own Phone screen
/// takes over. The number lives in one local for that one call: never shown, logged, kept in a field or written down. The
/// first Call asks for CALL_PHONE here. If the call can't start the screen goes and the conversation says why in one line.
/// </summary>
[Activity(Name = WatchIdentity.DashDialActivityName, Exported = false)]
public sealed class DialActivity : Activity
{
    private const int PermissionRequest = 1;
    private const string TelScheme = "tel"; // not copy: a URI scheme

    private string key = string.Empty;
    private string title = string.Empty;

    public static Intent For(Context context, string key, string title) =>
        new Intent(context, typeof(DialActivity)).PutExtra(DashExtras.Key, key).PutExtra(DashExtras.Title, title);

    /// <summary>Why a call back didn't start, for the conversation's quiet line; null when it did, or nothing came back.</summary>
    public static string? WhyFrom(Intent? data) => data?.GetStringExtra(DashExtras.Why);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        key = Intent?.GetStringExtra(DashExtras.Key) ?? string.Empty;
        title = Intent?.GetStringExtra(DashExtras.Title) ?? string.Empty;
        if (!DashIds.IsCorrespondence(key))
        {
            DashLog.Warn("DASH a call back was opened with no correspondence");
            Finish();
            return;
        }

        var round = new Round(this);
        var frame = Screens.Build(this, round, round.Px(DashLayout.TitleCentre), 0);
        var heading = new WatchTextView(this) { Type = WatchType.Glance, Weight = WatchWeight.SemiBold, Label = DashWords.Calling(title) };
        frame.Column.AddView(heading, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = round.Px(0.92 - DashLayout.TitleCentre),
        });
        frame.Column.AddView(frame.Status, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        Screens.Say(frame.Status, DashWords.AskingPhone);

        if (savedInstanceState is not null)
        {
            return;
        }
        if (CheckSelfPermission(Manifest.Permission.CallPhone) == Permission.Granted)
        {
            Ask();
            return;
        }
        RequestPermissions([Manifest.Permission.CallPhone], PermissionRequest);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != PermissionRequest)
        {
            return;
        }
        if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
        {
            Ask();
            return;
        }
        Done(DialOutcome.NotAllowed, DashWords.CallNotAllowed);
    }

    private void Ask()
    {
        var context = ApplicationContext!;
        var ask = new DashDialAsk(key);
        Screens.WhenAnswered(this, Task.Run(() => PostLink.Shared.AskAsync(context, ask)), Answered);
    }

    private void Answered(DashReply reply)
    {
        if (reply.Answer is not DashDial dial)
        {
            Done(DialOutcome.NoPhone, DashWords.For(reply.Trouble ?? DashTrouble.NoAnswer));
            return;
        }
        if (dial.Number is not { } number || !DialNumber.IsDialable(number))
        {
            Done(DialOutcome.NoNumber, DashWords.NoNumber(title));
            return;
        }
        Place(number);
    }

    // The watch's own phone places it (the owner's ruling); the system's call screen shows from here.
    private void Place(string number)
    {
        try
        {
            var telecom = (TelecomManager?)GetSystemService(TelecomService);
            if (telecom is null)
            {
                Done(DialOutcome.Refused, DashWords.CallDidNotStart);
                return;
            }
            telecom.PlaceCall(Android.Net.Uri.FromParts(TelScheme, number, null), new Bundle());
            Done(DialOutcome.Placed, null);
        }
        catch (Java.Lang.SecurityException failure)
        {
            DashLog.Quiet("DASH the watch refused to place a call back", failure);
            Done(DialOutcome.Refused, DashWords.CallNotAllowed);
        }
        catch (Java.Lang.Exception failure)
        {
            DashLog.Quiet("DASH the watch refused to place a call back", failure);
            Done(DialOutcome.Refused, DashWords.CallDidNotStart);
        }
    }

    private void Done(DialOutcome outcome, string? why)
    {
        if (outcome == DialOutcome.Placed)
        {
            DashLog.Info(DashLogLines.Dial(outcome));
        }
        else
        {
            DashLog.Warn(DashLogLines.Dial(outcome));
        }
        SetResult(Result.Ok, why is null ? new Intent() : new Intent().PutExtra(DashExtras.Why, why));
        Finish();
    }
}
