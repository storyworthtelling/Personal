using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Nyt;
using Foreword.Infrastructure.Vault;
using Microsoft.Extensions.DependencyInjection;
using Storyworthtelling.Voice.Health;
using Webkit = global::Android.Webkit;

namespace Foreword.Android.Pages;

/// <summary>
/// Signing in to NYT inside the app, so the session is the web view's own: the same cookie jar the morning's article fetch reads, kept
/// between launches and refreshed by NYT as pages are read. Nothing is copied from a computer's browser and no password is stored.
/// Google's sign-in refuses to run in an embedded window, so this is for an email and password or Apple.
/// </summary>
public sealed class NytSignInPage : BinderPage
{
    private const string LoginAddress = "https://myaccount.nytimes.com/auth/login";
    private const string SiteAddress = "https://www.nytimes.com";

    private readonly Label status = new() { Text = "Sign in the way you do on nytimes.com, then tap I’m signed in. Google sign-in doesn’t work in this window, so use your email and password, or Apple." };

    public NytSignInPage()
    {
        var web = new WebView { Source = new UrlWebViewSource { Url = LoginAddress }, VerticalOptions = LayoutOptions.Fill };
        if (Application.Current?.Resources.TryGetValue("CardRowDescription", out var style) == true && style is Style description)
        {
            status.Style = description;
        }

        status.Margin = new Thickness(0, 0, 0, 8);
        var layout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        layout.Add(status, 0, 0);
        layout.Add(web, 0, 1);
        Content = layout;
        Wrap(ForewordArea.Settings, "Sign in to NYT");

        var done = new Button { Text = "I’m signed in" };
        done.Clicked += async (_, _) => await FinishAsync(done);
        SetBar(done);
    }

    private async Task FinishAsync(Button done)
    {
        var jar = Webkit.CookieManager.Instance?.GetCookie(SiteAddress);
        if (NytCookie.Read(jar) is not { } session)
        {
            status.Text = "No NYT sign-in found yet. Finish signing in, then tap again.";
            return;
        }

        CredentialStore.NytSessionCookie = session;
        var services = IPlatformApplication.Current?.Services;
        services?.GetService<VaultSync>()?.MarkChanged(ForewordVaultSection.NytCookie);
        services?.GetService<ICredentialHealthSink>()?.MarkOk(CredentialIds.NytCookie);
        NytSessionNotifier.Clear();

        done.IsEnabled = false;
        status.Text = "Signed in. The next brief uses it.";
        await Navigation.PopAsync();
    }
}
