using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Codex.Domain.Car;
using Codex.Ui;

namespace Score;

/// <summary>
/// Where "Hey Google, play Long drives on Score" lands: it puts the ask on, opens Score and is gone. Android Auto also
/// looks for it before it offers an app's music by voice. It draws nothing.
/// </summary>
[Activity(
    Name = Codex.Domain.Policy.PolicyContext.AudioPackage + ".PlayFromSearchActivity",
    Theme = "@android:style/Theme.NoDisplay",
    Exported = true,
    NoHistory = true)]
[IntentFilter([MediaStore.IntentActionMediaPlayFromSearch], Categories = [Intent.CategoryDefault])]
public class PlayFromSearchActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        Play(ApplicationContext!, CarStarter.Heard(Intent?.GetStringExtra(SearchManager.Query), Intent?.Extras));
        StartActivity(new Intent(this, typeof(ScoreActivity)).AddFlags(ActivityFlags.NewTask));
        Finish();
    }

    // Outlives this screen, which is closed before the library is read.
    private static async void Play(Context context, CarAsk ask)
    {
        try
        {
            await CarStarter.RunAsync(
                context, held => CarStarts.Asked(held, ask, DateTimeOffset.Now, Random.Shared), "a spoken ask");
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Car", "CAR a spoken ask stopped", e);
        }
    }
}
