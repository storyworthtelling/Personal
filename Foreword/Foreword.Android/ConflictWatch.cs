using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Calendar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Folds;
using Storyworthtelling.Maui.Diagnostics;

namespace Foreword.Android;

/// <summary>
/// The conflict dog-ear on Today (Release 2, the owner's approved mock-up). The week is checked after the morning's
/// Day lands and whenever Today opens, at most every three hours; what it finds waits behind Today's fold, one row a
/// conflict, each with "Not a problem", which lets it go for good. No notification and no buzz.
/// </summary>
internal static class ConflictWatch
{
    // not copy: preference keys
    private const string BookKey = "ConflictBook";
    private const string CheckedKey = "ConflictsCheckedAt";
    private const string NoticePrefix = "conflict:";

    private static readonly TimeSpan Every = TimeSpan.FromHours(3);
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly HashSet<string> Raised = [];

    public static ConflictBook Book
    {
        get => ConflictBook.Read(Preferences.Get(BookKey, string.Empty));
        private set => Preferences.Set(BookKey, value.Write());
    }

    /// <summary>Checks the week when it is due (or <paramref name="force"/>d). Never throws: a check that fails keeps the last book.</summary>
    public static async Task<bool> RunIfDueAsync(IServiceProvider services, DateOnly today, bool force)
    {
        var last = Preferences.Get(CheckedKey, DateTime.MinValue);
        if ((!force && DateTime.Now - last < Every) || !CredentialStore.IsGoogleConfigured || !await Gate.WaitAsync(0))
        {
            return false;
        }

        try
        {
            var calendar = services.GetRequiredService<IGoogleCalendarClient>();
            var mapper = services.GetRequiredService<CalendarColumnMapper>();
            var work = services.GetRequiredService<WorkScheduleAugmenter>();
            var household = ForewordHousehold.FileFrom(services).People;

            async Task<IReadOnlyList<CalendarEvent>> DayEvents(DateOnly date)
            {
                var read = await calendar.GetEventsForDay(date);
                return work.Augment(mapper.Assign(read.Events.Where(e => !mapper.IsNotPrinted(e.SourceCalendarId))), date);
            }

            var check = new ConflictCheck(
                DayEvents,
                services.GetRequiredService<IRouteClient>(),
                mapper.Owner,
                [.. household.Adults.Select(adult => new PersonColumn(adult.Name))],
                [.. household.Children.Select(child => new PersonColumn(child.Name))]);

            var run = await check.RunAsync(today);
            Book = Book.WithFound(run.Found);
            Preferences.Set(CheckedKey, DateTime.Now);
            MauiLog.Current?.Write("Conflicts", run.DaysUnread > 0 ? LogLevel.Warning : LogLevel.Information, run.LogLine(), null);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Conflicts", LogLevel.Warning, "The week wasn’t checked for conflicts", exception);
            return false;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>States the waiting conflicts on a fold: one notice each, and any no longer waiting taken away.</summary>
    public static void Raise(DogEarState state, DateOnly today)
    {
        var waiting = Book.Waiting(today);
        var keys = waiting.Select(conflict => NoticePrefix + conflict.Key).ToHashSet();

        foreach (var gone in Raised.Where(key => !keys.Contains(key)).ToList())
        {
            state.SetNotice(gone, null);
            Raised.Remove(gone);
        }

        foreach (var conflict in waiting)
        {
            var key = NoticePrefix + conflict.Key;
            state.SetNotice(key, new DogEarNotice(
                conflict.Headline,
                conflict.Detail,
                DogEarHue.Caution,
                "Not a problem",
                () =>
                {
                    Book = Book.LetGo(conflict.Key);
                    state.SetNotice(key, null);
                    Raised.Remove(key);
                },
                new DateTimeOffset(conflict.Date.ToDateTime(TimeOnly.MinValue))));
            Raised.Add(key);
        }
    }
}
