using Android.App;
using Android.Content;
using Codex.Domain.Policy;

namespace Score;

/// <summary>A link Score offers opens in Flyleaf's restricted browser, named outright as Post and Plate name it, else in whatever opens links.</summary>
internal static class ScoreLinks
{
    /// <returns>Whether anything opened it.</returns>
    public static bool Open(Activity host, string address)
    {
        var uri = Android.Net.Uri.Parse(address);
        var intent = new Intent(Intent.ActionView, uri);
        intent.SetComponent(new ComponentName(RestrictedBrowserHandoff.Package, RestrictedBrowserHandoff.Activity));
        try
        {
            host.StartActivity(intent);
            return true;
        }
        catch (ActivityNotFoundException)
        {
            try
            {
                host.StartActivity(new Intent(Intent.ActionView, uri));
                return true;
            }
            catch (ActivityNotFoundException e)
            {
                AudioDiagnostics.LogWarning("Chart", "Nothing on the phone opens a link", e);
                return false;
            }
        }
    }
}
