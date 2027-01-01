using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Foreword.Domain.Interfaces;
using Storyworthtelling.Maui.Diagnostics;
using Foreword.Domain.Calendar;
using Foreword.Domain.Delivery;
using Foreword.Infrastructure.Delivery;
using Foreword.Infrastructure.Prayer;

namespace Foreword.Android;

/// <summary>
/// The morning's documents as one <see cref="MorningRun"/>, for the delivery worker and the Deliver now button alike:
/// the brief, the first-Sunday bonus puzzle, The Day and prayer, each sent at most once a day and reported on its own
/// (audit 11 §6–7). The outcome goes to the status line; the run's caller decides whether to go round again.
/// </summary>
internal static class Morning
{
    /// <summary>
    /// Whether the scheduled morning stays unsent because the owner is away and said so on the Away page. The chores are
    /// still planned, since the household's other adult may be home. Deliver now isn't asked: pressing it is asking.
    /// </summary>
    public static async Task<bool> HeldWhileAway(IServiceProvider services, DateOnly today)
    {
        var store = services.GetRequiredService<ITaskStore>();
        if (store.Away.StillDeliver)
        {
            return false;
        }

        await AwayWatch.RunIfDueAsync(services, today, AwayWatch.Every);
        if (!store.Away.Covers(today))
        {
            return false;
        }

        if (CredentialStore.IsGoogleConfigured)
        {
            await ForewordHousehold.RefreshAsync(services, CancellationToken.None);
            await ComingUpWatch.RunAsync(services, today, CancellationToken.None);
            await ChoreMorning.RunAsync(services, today, CancellationToken.None);
        }

        CredentialStore.LastDeliveryOutcome = "Not sent while you’re away";
        CredentialStore.LastDeliveryAtUtc = DateTime.UtcNow;
        MauiLog.Current?.Write("Away", LogLevel.Information, "The morning was held: away, and set not to go out", null);
        return true;
    }

    public static async Task<MorningOutcome> Deliver(IServiceProvider services, DateOnly today, bool pressed = false)
    {
        var crossword = services.GetRequiredService<CrosswordDeliveryService>();
        var google = CredentialStore.IsGoogleConfigured;
        var daily = google ? services.GetRequiredService<DailyDeliveryService>() : null;
        var prayer = google ? services.GetRequiredService<PrayerDeliveryService>() : null;

        MorningStep[] steps =
        [
            new(MorningDocument.Brief, async () => await crossword.DeliverDailyPuzzle(today)),
            new(MorningDocument.Bonus, CrosswordDeliveryService.IsFirstSundayOfMonth(today)
                ? async () => { await crossword.DeliverBonusPuzzle(today); return null; }
                : null),
            new(MorningDocument.Day, daily is null ? null : async () =>
            {
                // The household's people are the columns: meet it first, so a person added or renamed yesterday prints today.
                await ForewordHousehold.RefreshAsync(services, CancellationToken.None);
                await daily.EnsureColumnCalendars();
                await AwayWatch.RunIfDueAsync(services, today, AwayWatch.Every);
                await HomeNeedWatch.RunAsync(services, CancellationToken.None);
                await ComingUpWatch.RunAsync(services, today, CancellationToken.None);
                await ChoreMorning.RunAsync(services, today, CancellationToken.None);
                var day = await daily.DeliverDailyDocuments(today);
                CredentialStore.UnreadableCalendars = UnreadableCalendarNotice.Store(day.UnreadableCalendars);
                if (!day.Uploaded)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(
                        day.Failure ?? new InvalidOperationException("The Day did not reach the tablet."));
                }

                // This month's picture for Today's wall calendar, once The Day is on the tablet. Never throws.
                await MonthPictures.RunIfDueAsync(services, today, CancellationToken.None);

                // The week's conflicts for Today's fold. Never throws.
                await ConflictWatch.RunIfDueAsync(services, today, force: true);
                return null;
            }),
            // Prayer keeps its own outcome line as well: it reads a file the rest of the morning does not, behind a
            // passphrase the rest does not need, so its reason is worth a line of its own.
            // Deliver now sends it again even when it has landed (owner's ruling), so readings that came late can be had today.
            new(MorningDocument.Prayer,
                prayer is null ? null : () => Prayer(() => prayer.Deliver(today), null),
                prayer is null || !pressed ? null : () => Prayer(() => prayer.DeliverAgain(today), "sent again")),
        ];

        var outcome = await new MorningRun(() => CredentialStore.DeliveredToday, value => CredentialStore.DeliveredToday = value)
            .Deliver(today, steps);
        if (google)
        {
            await TranslationWatch.RunAsync(services, CancellationToken.None);
        }

        CredentialStore.LastDeliveryOutcome = outcome.Summary();
        CredentialStore.LastDeliveryAtUtc = DateTime.UtcNow;
        return outcome;
    }

    private static async Task<string?> Prayer(Func<Task> send, string? detail)
    {
        try
        {
            await send();
            CredentialStore.LastPrayerOutcome = "Delivered";
            return detail;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            CredentialStore.LastPrayerOutcome = $"Failed: {MorningRun.Reason(ex)}";
            throw;
        }
    }
}
