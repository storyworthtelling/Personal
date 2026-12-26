using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Browser.CustomTabs;
using Hardcover.Domain;

namespace Hardcover;

/// <summary>
/// Says the restricted browser has Custom Tabs. An app opens its sign-in in a browser that says so, by name; while
/// this one didn't, every sign-in went to Chrome, which is suspended outside Admin mode. The page itself opens in
/// <see cref="RestrictedBrowserActivity"/> under its usual rules, so nothing is warmed up, loaded ahead or reported
/// back here.
///
/// <para>The policy pass turns it off for an Admin session, when Chrome is there to reach the banks and the Google
/// sign-in that refuse a web view. It is off until Hardcover is the device owner, so Flyleaf's answers until then.</para>
/// </summary>
[Service(Name = HardcoverIdentity.ApplicationId + ".BrowserTabsService", Exported = true, Enabled = false)]
[IntentFilter(["android.support.customtabs.action.CustomTabsService"])]
public class BrowserTabsService : CustomTabsService
{
    /// <summary>Whether an app looking for Custom Tabs finds this browser.</summary>
    public static void Offer(Context context, bool offered) =>
        context.PackageManager!.SetComponentEnabledSetting(
            new ComponentName(context, Java.Lang.Class.FromType(typeof(BrowserTabsService))),
            offered ? ComponentEnabledState.Enabled : ComponentEnabledState.Disabled,
            ComponentEnableOption.DontKillApp);

    protected override bool NewSession(CustomTabsSessionToken sessionToken) => true;

    protected override bool Warmup(long flags) => true;

    protected override bool MayLaunchUrl(CustomTabsSessionToken sessionToken, Android.Net.Uri? url, Bundle? extras, IList<Bundle>? otherLikelyBundles) => false;

    protected override Bundle? ExtraCommand(string commandName, Bundle? args) => null;

    protected override bool UpdateVisuals(CustomTabsSessionToken sessionToken, Bundle? bundle) => false;

    protected override bool RequestPostMessageChannel(CustomTabsSessionToken sessionToken, Android.Net.Uri postMessageOrigin) => false;

    protected override int PostMessage(CustomTabsSessionToken sessionToken, string message, Bundle? extras) => ResultFailureDisallowed;

    protected override bool ValidateRelationship(CustomTabsSessionToken sessionToken, int relation, Android.Net.Uri origin, Bundle? extras) => false;

    protected override bool ReceiveFile(CustomTabsSessionToken sessionToken, Android.Net.Uri uri, int purpose, Bundle? extras) => false;
}
