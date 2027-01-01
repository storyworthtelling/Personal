using Codex.Domain.Books;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android;

/// <summary>Has last night's translation read into text once the morning's pages are made. What fails waits for the next morning or the phone's screen.</summary>
internal static class TranslationWatch
{
    public static async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (CredentialStore.OwnReading is not { Translating: true, Reading: { } place })
        {
            return;
        }

        try
        {
            var typing = services.GetRequiredService<TranslationTyping>();
            // A book's last chapter gives way to the next book this morning.
            foreach (var book in new[] { place.Book, (place.Book + BibleCanon.Books.Count - 1) % BibleCanon.Books.Count })
            {
                await typing.ReadAsync(book, cancellationToken);
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            MauiLog.Current?.Write("Reading", LogLevel.Warning, $"TRANSLATION not all read ({failure.GetType().Name})", null);
        }
    }
}
