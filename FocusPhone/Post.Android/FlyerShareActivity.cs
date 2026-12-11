using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Codex.Ui;

namespace Post;

/// <summary>
/// How a flyer photo reaches Post: the share sheet (or Plate's hand-over) offers Post for an image. A router rather than a screen: it
/// shrinks each photo, queues it for the next sync and finishes, so nothing shows and nothing is sent anywhere. The photo is read by
/// <see cref="FlyerIntake"/>, not here, so a share that finds no network loses nothing.
/// </summary>
[Activity(
    Name = "com.storyworthtelling.focusphone.communication.FlyerShareActivity",
    Label = "Post",
    Exported = true,
    NoHistory = true,
    Theme = "@style/Theme.FocusPhone.Paper")]
[IntentFilter(
    [Intent.ActionSend],
    Categories = [Intent.CategoryDefault],
    DataMimeType = "image/*")]
[IntentFilter(
    [Intent.ActionSendMultiple],
    Categories = [Intent.CategoryDefault],
    DataMimeType = "image/*")]
public class FlyerShareActivity : Activity
{
    // Long enough side to read small print, small enough to be quick and cheap to send.
    private const int LongestSide = 2000;
    private const int Quality = 85;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);

        try
        {
            var files = FlyerIntake.Files(this);
            var kept = 0;
            foreach (var uri in SharedImages())
            {
                var jpeg = Shrink(uri);
                if (jpeg is not null)
                {
                    files.Add(jpeg, DateTimeOffset.UtcNow);
                    kept++;
                }
            }

            PostDiagnostics.LogInfo("Flyers", $"FLYERS shared: {kept} kept for the next sync");
            if (kept > 0)
            {
                var app = ApplicationContext!;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await PostSync.RunIncrementalAsync(app);
                    }
                    catch (Exception e)
                    {
                        PostDiagnostics.LogWarning("Flyers", "The sync after a shared flyer failed; the next one will read it", e);
                    }
                });
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Flyers", "Could not keep a shared flyer", e);
        }

        Finish();
    }

    private IEnumerable<Android.Net.Uri> SharedImages()
    {
        if (Intent?.Action == Intent.ActionSendMultiple)
        {
            return Intent.GetParcelableArrayListExtra(Intent.ExtraStream)?.OfType<Android.Net.Uri>().ToList() ?? [];
        }

        return Intent?.GetParcelableExtra(Intent.ExtraStream) is Android.Net.Uri one ? [one] : [];
    }

    private byte[]? Shrink(Android.Net.Uri uri)
    {
        byte[] original;
        using (var input = ContentResolver!.OpenInputStream(uri))
        using (var buffer = new MemoryStream())
        {
            if (input is null)
            {
                return null;
            }

            input.CopyTo(buffer);
            original = buffer.ToArray();
        }

        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(original, 0, original.Length, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
        {
            return null;
        }

        var sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / sample > LongestSide * 2)
        {
            sample *= 2;
        }

        using var decoded = BitmapFactory.DecodeByteArray(original, 0, original.Length, new BitmapFactory.Options { InSampleSize = sample });
        if (decoded is null)
        {
            return null;
        }

        var scale = Math.Min(1f, LongestSide / (float)Math.Max(decoded.Width, decoded.Height));
        var matrix = new Matrix();
        matrix.PostScale(scale, scale);
        matrix.PostRotate(RotationOf(original));
        using var upright = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true);
        using var output = new MemoryStream();
        upright.Compress(Bitmap.CompressFormat.Jpeg!, Quality, output);
        return output.ToArray();
    }

    // A camera stores a photo sideways and says so in its tags; a phone's own gallery draws it upright, so the model must see it that way too.
    private static float RotationOf(byte[] jpeg)
    {
        try
        {
            using var stream = new MemoryStream(jpeg);
            var exif = new Android.Media.ExifInterface(stream);
            return exif.GetAttributeInt(Android.Media.ExifInterface.TagOrientation, 1) switch
            {
                6 => 90f,
                3 => 180f,
                8 => 270f,
                _ => 0f,
            };
        }
        catch (Exception)
        {
            return 0f;
        }
    }
}
