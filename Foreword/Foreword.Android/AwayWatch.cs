using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Household;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android;

/// <summary>
/// Finds this phone's person's trips on the calendar (Lapses, the owner's approved mock-up): in the morning before the
/// chores are planned, and as Tasks or Away opens. Then the household is told the dates, so whoever is home is offered
/// the chores. Never throws: a look that fails keeps the trips the last one found. Log lines are counts, never a title.
/// </summary>
internal static class AwayWatch
{
    // not copy: a preference key
    private const string LookedKey = "TripsLookedAt";

    public static readonly TimeSpan Every = TimeSpan.FromHours(6);

    /// <summary>The Away page is opened to see its trips, so it looks again sooner.</summary>
    public static readonly TimeSpan OnTheAwayPage = TimeSpan.FromMinutes(10);

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Looks when the last look is older than <paramref name="atMost"/>. Says whether it looked.</summary>
    public static async Task<bool> RunIfDueAsync(IServiceProvider services, DateOnly today, TimeSpan atMost)
    {
        if (DateTime.Now - Preferences.Get(LookedKey, DateTime.MinValue) < atMost || !CredentialStore.IsGoogleConfigured || !await Gate.WaitAsync(0))
        {
            return false;
        }

        try
        {
            var store = services.GetRequiredService<ITaskStore>();
            var looked = await services.GetRequiredService<TripLook>().LookAsync(store.Away, today);

            // Onto what the store holds now: a switch tapped while the calendar was read is kept.
            store.Away = store.Away.WithFound(looked.Trips);
            Preferences.Set(LookedKey, DateTime.Now);
            MauiLog.Current?.Write("Away", LogLevel.Information, $"TRIPS {looked.Trips.Count} found, {looked.Standing().Count} counted", null);
            await ChoreAccess.TellAwayAsync(services, today);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Away", LogLevel.Warning, "The calendar wasn’t looked at for trips", exception);
            return false;
        }
        finally
        {
            Gate.Release();
        }
    }
}

/// <summary>Has Claude guess "Needs you at home" for the tasks nobody has answered for. At most one try an hour in a run of the app.</summary>
internal static class HomeNeedWatch
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime tried = DateTime.MinValue;

    /// <summary>Says whether any task was answered for, so an open list is drawn again.</summary>
    public static async Task<bool> RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        if (DateTime.Now - tried < TimeSpan.FromHours(1) || !await Gate.WaitAsync(0, cancellationToken))
        {
            return false;
        }

        try
        {
            // The owner's phone answers for the shared chores, so two phones never answer differently.
            var chores = ForewordHousehold.Role == HouseholdFileRole.Owner ? services.GetRequiredService<Foreword.Infrastructure.Chores.ChoreFile>() : null;
            var run = await services.GetRequiredService<HomeNeedGuesses>().RunAsync(chores, cancellationToken);
            if (run is null)
            {
                return false;
            }

            tried = DateTime.Now;
            MauiLog.Current?.Write("Away", run.Answered == 0 ? LogLevel.Warning : LogLevel.Information, run.LogLine(), null);
            return run.Answered > 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            tried = DateTime.Now;
            MauiLog.Current?.Write("Away", LogLevel.Warning, "The tasks weren’t asked about", exception);
            return false;
        }
        finally
        {
            Gate.Release();
        }
    }
}
