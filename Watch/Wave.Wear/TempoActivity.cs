using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware;
using Android.OS;
using Watch.Domain;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// Match your steps (P14 C5, W-6.1.9, A84, A85): cadence tempo turned on and off, reached from Browse. Turning it on asks for
/// the step counter here, on screen, the first time; a refusal is said here, where it happened, with the way to ask again
/// (<see cref="TempoScreen"/>). While it is on and music plays on the watch, the player reads the steps and the screen says
/// what they come to, once a second: the sentence only, the rows built again only when the button changes. Whether it is on is held in memory only (<see cref="WaveSession.TempoOn"/>).
/// </summary>
[Activity(Name = WatchIdentity.WaveTempoName, Exported = false)]
public sealed class TempoActivity : Activity
{
    private const int StepsRequest = 1;

    private WaveScreen screen = null!;
    private Handler? handler;
    private Java.Lang.Runnable? redraw;
    private bool refused;
    private TempoView? shown;

    public static Intent For(Context context) => new(context, typeof(TempoActivity));

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        screen = new WaveScreen(this, WaveLayout.ListTitleCentre);
        handler = new Handler(Looper.MainLooper!);
        redraw = new Java.Lang.Runnable(() =>
        {
            Draw();
            handler.PostDelayed(redraw!, (long)WaveWaits.Redraw.TotalMilliseconds);
        });
        Draw();
    }

    protected override void OnResume()
    {
        base.OnResume();
        handler?.PostDelayed(redraw!, (long)WaveWaits.Redraw.TotalMilliseconds);
    }

    protected override void OnPause()
    {
        handler?.RemoveCallbacks(redraw!);
        base.OnPause();
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != StepsRequest)
        {
            return;
        }
        var granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
        refused = !granted;
        if (granted)
        {
            WaveSession.TempoOn = true;
        }
        else
        {
            WaveLog.Info("WAVE the owner didn’t allow the step counter");
        }
        Draw();
    }

    private StepAccess Access() =>
        CheckSelfPermission(Manifest.Permission.ActivityRecognition) == Permission.Granted ? StepAccess.Granted
        : refused ? StepAccess.Refused
        : StepAccess.Unasked;

    private void Draw()
    {
        var sensor = (GetSystemService(SensorService) as SensorManager)?.GetDefaultSensor(SensorType.StepCounter) is not null;
        var playingHere = WavePlayerService.Current?.Now() is { Playing: true, Medium: WaveMedium.Music };
        var view = TempoScreen.Of(sensor, Access(), WaveSession.TempoOn, playingHere, WaveSession.Cadence);

        if (!TempoScreen.Rebuilds(shown, view))
        {
            screen.Say(view.Sentence);
            shown = view;
            return;
        }
        shown = view;
        screen.Clear();
        screen.Heading(WaveWords.MatchSteps);
        screen.Say(view.Sentence);
        if (view.Label is { } label)
        {
            var row = screen.Row(label, null, WatchWeight.Medium);
            row.Click += (_, _) => Act(view.Action);
        }
    }

    private void Act(TempoAction action)
    {
        switch (action)
        {
            case TempoAction.TurnOn when Access() == StepAccess.Granted:
                WaveSession.TempoOn = true;
                break;
            case TempoAction.TurnOn:
                RequestPermissions([Manifest.Permission.ActivityRecognition], StepsRequest);
                return;
            case TempoAction.TurnOff:
                WaveSession.TempoOn = false;
                break;
        }
        Draw();
    }
}
