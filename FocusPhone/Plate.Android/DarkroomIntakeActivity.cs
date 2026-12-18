using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>
/// A picture or video sent from Post (Phase 2, release 1; videos since Dec 2026) goes into the darkroom, where it waits like a capture to be edited,
/// sent or deleted. Behind its own door like the card read: only a caller holding
/// <see cref="DarkroomIntake.Permission"/>, declared at signature level, may start it, by the registered name
/// <see cref="DarkroomIntake.Activity"/>. It draws nothing: it keeps the picture, answers OK, and goes. Post says it
/// arrived; a refusal is answered as cancelled and logged here with its reason.
/// </summary>
[Activity(
    Name = DarkroomIntake.Activity,
    Label = "Plate",
    Exported = true,
    NoHistory = true,
    Permission = DarkroomIntake.Permission,
    Theme = "@android:style/Theme.Translucent.NoTitleBar")]
public class DarkroomIntakeActivity : Activity
{
    private const string Tag = "DarkroomIntake"; // not copy: a log source

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        var version = Intent?.GetIntExtra(DarkroomIntake.VersionExtra, 0) ?? 0;
        var source = Intent?.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri;
        var kind = DarkroomIntake.Plan(Intent?.Type);
        if (!DarkroomIntake.Reads(version) || source is null || kind == IntakeKind.Refuse)
        {
            HeadLog.Warn(Tag, $"Refused a send: version {version}, stream {(source is null ? "missing" : "present")}, {kind}"); // not copy: a log line
            Answer(Result.Canceled);
            return;
        }

        var from = (Intent?.GetStringExtra(DarkroomIntake.FromExtra) ?? string.Empty).Trim();
        var store = new DarkroomStore(this);
        Task.Run(() =>
        {
            try
            {
                var arrived = DateTime.Now;
                var file = new Java.IO.File(store.Directory(), DarkroomIntake.FileName(arrived, Intent?.Type));
                Keep(source, kind, file.AbsolutePath!);
                var item = kind == IntakeKind.KeepVideo
                    ? DarkroomItem.Video(file.Name!, arrived, ClipLength.Read(file.AbsolutePath!))
                    : DarkroomItem.Photo(file.Name!, arrived);
                // Listed at once for a Plate that isn't running; a running one sweeps it in as it comes back to front.
                store.Save(store.Load().Add(item with { From = from }));
                HeadLog.Info(Tag, $"Something arrived from Post ({kind})"); // not copy: a log line
                RunOnUiThread(() => Answer(Result.Ok));
            }
            catch (Exception e)
            {
                HeadLog.Warn(Tag, "Could not keep what Post sent", e); // not copy: a log line
                RunOnUiThread(() => Answer(Result.Canceled));
            }
        });
    }

    private void Keep(Android.Net.Uri source, IntakeKind kind, string path)
    {
        using var input = ContentResolver!.OpenInputStream(source)
            ?? throw new InvalidOperationException("The picture could not be read.");
        if (kind is IntakeKind.Keep or IntakeKind.KeepVideo)
        {
            using var output = System.IO.File.Create(path);
            input.CopyTo(output);
            return;
        }

        using var picture = BitmapFactory.DecodeStream(input)
            ?? throw new InvalidOperationException("The picture could not be decoded.");
        using var stream = System.IO.File.Create(path);
        if (!picture.Compress(Bitmap.CompressFormat.Jpeg!, 95, stream))
        {
            throw new InvalidOperationException("The picture could not be kept as a JPEG.");
        }
    }

    private void Answer(Result result)
    {
        SetResult(result);
        Finish();
    }
}
