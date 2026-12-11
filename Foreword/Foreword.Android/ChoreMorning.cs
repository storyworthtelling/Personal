using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Chores;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.Household;
using Storyworthtelling.People;

namespace Foreword.Android;

/// <summary>
/// The chores' part of the morning: meet the shared file, plan or follow, write the Task time blocks, meet the file
/// again so the other phone sees the assignments. Run before The Day is composed so the calendar page already shows
/// the blocks. <b>Never a reason the morning does not go</b>: any failure is logged and the day is composed without.
/// </summary>
internal static class ChoreMorning
{
    public static async Task RunAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        try
        {
            var file = services.GetRequiredService<ChoreFile>();
            await file.SyncAsync(cancellationToken);

            var household = ForewordHousehold.FileFrom(services).People;
            var me = MyPersonId(household) ?? string.Empty;
            var role = ForewordHousehold.Role switch
            {
                HouseholdFileRole.Owner => PlanRole.Owner,
                HouseholdFileRole.SharedWith => PlanRole.Partner,
                _ => PlanRole.Unknown,
            };

            var inputs = new HouseholdChoreInputs(
                services.GetRequiredService<IGoogleCalendarClient>(),
                services.GetRequiredService<Foreword.Infrastructure.Calendar.CalendarColumnMapper>(),
                services.GetRequiredService<Foreword.Infrastructure.Calendar.WorkScheduleAugmenter>(),
                () => household);
            var run = new ChoreDayRun(file, inputs, services.GetRequiredService<TaskTimeWriter>());

            var result = await run.RunAsync(today, role, me, HouseholdNow(household), services.GetRequiredService<Foreword.Domain.Interfaces.ITaskStore>().Away, cancellationToken);
            foreach (var failure in result.Failures)
            {
                MauiLog.Current?.Write("Chores", LogLevel.Warning, "Task time wasn’t written: " + failure, null);
            }

            MauiLog.Current?.Write("Chores", LogLevel.Information,
                $"Chores {result.Outcome}: {result.Plan?.Blocks.Count ?? 0} blocks, {result.Plan?.Unplanned.Count ?? 0} left over", null);
            await file.SyncAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Chores", LogLevel.Warning, "The chores weren’t planned this morning", exception);
        }
    }

    /// <summary>The household adult whose Google account this phone is signed in to, or nobody.</summary>
    public static string? MyPersonId(HouseholdPeople household)
    {
        var address = CredentialStore.GoogleAccountEmail.Trim();
        return address.Length == 0
            ? null
            : household.Adults.FirstOrDefault(adult => string.Equals(adult.GoogleAddress, address, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    /// <summary>The household's clock: its own zone when it has said one, else this phone's.</summary>
    private static DateTimeOffset HouseholdNow(HouseholdPeople household)
    {
        var zone = household.Rhythm.ZoneId is { } id && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var found) ? found : TimeZoneInfo.Local;
        return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
    }
}
