using Foreword.Domain.Diagnostics;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Maui;
using Storyworthtelling.Maui.Diagnostics;
using static Foreword.Android.Pages.ReadingParts;

namespace Foreword.Android.Pages;

/// <summary>
/// Asking for the Septuagint, once (the approved board 8). Its keepers want a declaration from each reader, which is the
/// owner's to send, so nothing is fetched until they say they have.
/// </summary>
public sealed class SeptuagintPage : BinderPage
{
    private readonly Septuagint septuagint = IPlatformApplication.Current!.Services.GetRequiredService<Septuagint>();
    private readonly Label status = Words("Needed before Genesis", "StatusLine");
    private readonly Button sent;

    public SeptuagintPage()
    {
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = PaperResources.Token<Thickness>("ScreenPadding"),
                Spacing = DesignTokens.Space.X3,
                Children =
                {
                    status,
                    Words("Foreword prints the Septuagint in Rahlfs’ edition, which is free for personal use.", "CardRowDescription"),
                    Words("Its keepers at the University of Pennsylvania ask each reader to send a short declaration first.", "CardRowDescription"),
                    Card(Row("1. The declaration", "Opens in the browser, yours to send", Act("Open", "QuietButton", OpenAsync)), Row("2. Get the text", "Kept in your Drive, for this app only")),
                    Words("Until then the Hebrew prints without the Greek, and everything else works.", "CardRowDescription"),
                },
            },
        };
        Wrap(ForewordArea.Today, "Septuagint");
        sent = Act("I’ve sent it", "", FetchAsync);
        SetBar(Act("Not now", "SecondaryButton", async () => await Navigation.PopAsync()), sent);
    }

    private async Task OpenAsync()
    {
        try
        {
            await Launcher.Default.OpenAsync(new Uri(Septuagint.Declaration));
        }
        catch (Exception failure)
        {
            MauiLog.Current?.Write("Reading", LogLevel.Warning, "The declaration’s page couldn’t be opened", failure);
            status.Text = "No browser on this phone could open it.";
        }
    }

    private async Task FetchAsync()
    {
        var getting = MauiTapWatch.Action(ForewordKeyActions.GetSeptuagint, TimeSpan.FromMinutes(10));
        sent.IsEnabled = false;
        status.Text = "Getting the text. It’s about 30 MB, so give it a few minutes.";
        try
        {
            // A folder Android may empty: the text comes as one big file and is gone from it at the end.
            await Task.Run(() => septuagint.FetchAsync(Path.Combine(FileSystem.CacheDirectory, "septuagint"), CancellationToken.None)); // not copy: a folder
            getting.Succeeded();
            status.Text = "The Septuagint is here. It prints beside the Hebrew from now on.";
            sent.IsVisible = false;
        }
        catch (Exception failure)
        {
            getting.Failed(failure.GetType().Name);
            MauiLog.Current?.Write("Reading", LogLevel.Warning, "The Septuagint didn’t come", failure);
            status.Text = $"The text didn’t come: {PlainError.Describe(failure, "The Septuagint")}";
            sent.IsEnabled = true;
        }
    }
}
