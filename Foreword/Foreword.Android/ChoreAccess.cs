using Foreword.Infrastructure.Chores;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Maui.Diagnostics;
using Storyworthtelling.People;

namespace Foreword.Android;

/// <summary>Who is in the household, as the chores screens need them: names by id, this phone's person and the other adult.</summary>
internal sealed record ChoreHousehold(IReadOnlyDictionary<string, string> Names, string? Me, HouseholdPerson? Other)
{
    public static ChoreHousehold None { get; } = new(new Dictionary<string, string>(), null, null);
}

/// <summary>The chores screens' one way to reach the shared file and the household.</summary>
internal static class ChoreAccess
{
    public static ChoreFile File => IPlatformApplication.Current!.Services.GetRequiredService<ChoreFile>();

    public static ChoreHousehold Household()
    {
        var people = ForewordHousehold.FileFrom(IPlatformApplication.Current!.Services).People;
        var me = ChoreMorning.MyPersonId(people);
        return new ChoreHousehold(
            people.Adults.ToDictionary(adult => adult.Id, adult => adult.Name, StringComparer.OrdinalIgnoreCase),
            me,
            people.Adults.FirstOrDefault(adult => !string.Equals(adult.Id, me, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Tells the household which days this phone's person is away: dates only. Does nothing when they haven't changed or
    /// the phone has met no household. Logged and never thrown, since the owner's own page is right without it.
    /// </summary>
    public static async Task TellAwayAsync(IServiceProvider services, DateOnly today)
    {
        try
        {
            if (ChoreMorning.MyPersonId(ForewordHousehold.FileFrom(services).People) is not { } me)
            {
                return;
            }

            var away = services.GetRequiredService<Foreword.Domain.Interfaces.ITaskStore>().Away;
            if (await services.GetRequiredService<ChoreFile>().SetAwayAsync(me, away.Shared(today), CancellationToken.None))
            {
                await SyncAfterEditAsync();
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Chores", LogLevel.Warning, "The household wasn’t told the days away", exception);
        }
    }

    /// <summary>
    /// Meets Drive after an edit so the other phone sees it. Best effort and logged: the edit is already on this phone, and the
    /// morning meets the file again.
    /// </summary>
    public static async Task SyncAfterEditAsync()
    {
        try
        {
            await File.SyncAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            MauiLog.Current?.Write("Chores", LogLevel.Warning, "The chores weren’t shared just now", exception);
        }
    }
}
