using Android.Content;
using Constitution.Domain.Workouts;
using Constitution.Household;
using Constitution.Infrastructure.Beat;
using Constitution.Infrastructure.Workouts;
using Constitution.ReadBack;
using Constitution.WorkoutDelivery;
using Constitution.WorkoutsTab;
using Storyworthtelling.Household;
using Watch.Domain.Beat;

namespace Constitution.Beat;

/// <summary>What the phone found for the wrist's ask: today (null when the saved week can't be read), and whether the roster could be read.</summary>
internal sealed record BeatTodayRead(BeatToday? Today, bool NoOwner, bool RosterUnread);

/// <summary>
/// Gathers what <see cref="BeatTodayPlan"/> and <see cref="ZoneLimitsFromHistory"/> decide from (P14 D2): the owner and their clock as
/// Today's clipping reads them, the saved week, the owner's skip on the Workouts tab, the progression ledger's doses, the roster's
/// birthdate and the kept sessions. The birthdate is read here, handed to the limits and dropped: nothing in this file logs or sends.
/// Built, device check pending.
/// </summary>
internal static class BeatTodaySource
{
    public static async Task<BeatTodayRead> ReadAsync(Context context, IBeatSessionStore sessions, CancellationToken cancellationToken)
    {
        if (WorkoutsTabServices.OwnerOf(context) is not { } owner)
        {
            return new BeatTodayRead(null, true, false);
        }

        var now = DateTimeOffset.Now;
        var day = Constitution.Domain.Calendar.ZoneClock.DayOf(now, owner.Zone);
        var record = new FileWorkoutWeekReports(Path.Combine(owner.Folder, WorkoutWeekFiles.ReportFile)).Load();
        var skipped = new FileWorkoutOverrides(Path.Combine(owner.Folder, WorkoutWeekFiles.OverridesFile)).Load().IsSkipped(owner.Person, day);
        var learning = new FileWorkoutLearning(ReadBackServices.LedgerOf(context), Path.Combine(owner.Folder, WorkoutWeekPaths.LearningFolder)).Load();
        var baselines = learning.BaselinesOf(owner.Person);

        DateOnly? born = null;
        var rosterUnread = false;
        try
        {
            var household = await ConstitutionHousehold.For(context).Service.ReadAsync(cancellationToken);
            born = OwnerBirthdate.Of(household, owner.Person);
        }
        catch (HouseholdFormatException)
        {
            // The phone's copy of the household won't read: no birthdate, so the limits come from the history alone or not at all.
            rosterUnread = true;
        }

        var history = sessions.Load() is KeptSessionsRead.Held held ? held.Sessions : [];
        var limits = ZoneLimitsFromHistory.For(born, day, history);
        var today = BeatTodayPlan.For(
            record,
            owner.Person,
            now,
            owner.Zone,
            skipped,
            name => string.IsNullOrWhiteSpace(name) ? null : learning.Progression.DoseFor(owner.Person, new Exercise(name), baselines),
            limits);
        return new BeatTodayRead(today, false, rosterUnread);
    }
}
