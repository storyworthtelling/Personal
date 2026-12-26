using Android.App;
using Android.Content;
using Android.Content.PM;
using Codex.Domain.Web;

namespace Codex.Ui;

/// <summary>
/// The phone's half of <see cref="ReturnLink"/>, for Flyleaf's restricted browser and Hardcover's: which apps open a
/// link, which app opened the page, and the opening itself.
/// </summary>
public static class ReturnLinks
{
    /// <summary>Where <paramref name="target"/> goes back to, or null when it isn't a way back to an app.</summary>
    /// <param name="offSite">Whether the browser's own rule would block it as a page.</param>
    public static ReturnAim? Find(Activity browser, string target, bool offSite)
    {
        if (ReturnLink.Read(target) is { } link)
        {
            return link.Aim(OpenedBy(browser, link.Link), Opener(browser));
        }

        return IsWeb(target) && ReturnLink.IsWebReturn(target, offSite) && Opener(browser) is { } opener
            ? ReturnLink.AimWeb(target, offSite, OpenedBy(browser, target, opener), opener)
            : null;
    }

    /// <summary>Opens it; false when the app is gone or won't be opened.</summary>
    public static bool Open(Activity browser, ReturnAim aim)
    {
        try
        {
            var intent = Viewing(aim.Link);
            if (aim.Package is not null)
            {
                intent.SetPackage(aim.Package);
            }

            browser.StartActivity(intent);
            return true;
        }
        catch (Exception e) when (e is ActivityNotFoundException or Java.Lang.SecurityException)
        {
            return false;
        }
    }

    private static bool IsWeb(string target) =>
        Uri.TryCreate(target, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    // The app whose screen opened this one, as the system records it.
    private static string? Opener(Activity browser) =>
        browser.Referrer is { Scheme: "android-app", Host: { Length: > 0 } package } && package != browser.PackageName ? package : null;

    private static List<string> OpenedBy(Activity browser, string link, string? package = null)
    {
        var intent = Viewing(link);
        if (package is not null)
        {
            intent.SetPackage(package);
        }

        return browser.PackageManager!
            .QueryIntentActivities(intent, PackageInfoFlags.MatchDefaultOnly)
            .Where(found => found.ActivityInfo is { Exported: true, PackageName: not null })
            .Select(found => found.ActivityInfo!.PackageName!)
            .Where(found => found != browser.PackageName)
            .Distinct()
            .ToList();
    }

    private static Intent Viewing(string link) =>
        new Intent(Intent.ActionView, Android.Net.Uri.Parse(link)).AddCategory(Intent.CategoryBrowsable)!;
}
