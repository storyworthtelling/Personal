using Android.Content;
using Codex.Ui;
using Constitution.Domain.Calendar;
using Constitution.Domain.Placement;
using Constitution.Infrastructure.Beat;
using Constitution.Infrastructure.Workouts;
using Constitution.Services;
using Constitution.WeeklyMeals;
using Constitution.WorkoutsTab;
using Constitution.WorkoutWeek;
using Watch.Domain.Beat;

namespace Constitution.Beat;

/// <summary>
/// The eating-out card's half on the phone (P14 E2, W-9.1.3, A28), gathered for <see cref="DinnerAway"/>: the household's dinner hour
/// from the planning setup (the rhythm Foreword owns, followed here), tonight's planned dinner from the saved week, and, unless tonight
/// is already out, the owner's calendars for today read once, bounded by <see cref="BeatReplies.CalendarWait"/>, as the meal run reads
/// them. No location is read; nothing here is kept, and the log takes only the judgement's word (in <see cref="BeatCarrier"/>). A
/// calendar that won't answer in time, or fails, is unread, and unread is no card. Built, device check pending.
/// </summary>
internal static class BeatDinnerSource
{
    private const string Tag = "Beat"; // not copy: the log's tag

    public static async Task<DinnerAnswer> ReadAsync(Context context, CancellationToken cancellationToken)
    {
        if (WorkoutsTabServices.OwnerOf(context) is not { } owner)
        {
            return new DinnerAnswer(null, DinnerJudgement.NoHour);
        }

        var now = DateTimeOffset.Now;
        var day = ZoneClock.DayOf(now, owner.Zone);
        var workScheduleJson = new ConstitutionConnections(context).WorkScheduleJson;
        var setup = PlanningSetupFile.Read(Path.Combine(owner.Folder, WorkoutWeekCalendarSeams.SetupFile)) is HouseholdSetupRead.Configured configured
            ? SetupRules.From(configured.Setup, string.IsNullOrWhiteSpace(workScheduleJson) ? null : workScheduleJson, TimeZoneInfo.Local)
            : null;
        var hour = DinnerAway.HourOf(setup);
        var tonight = DinnerAway.Tonight(MealWeekServices.Source(context).Read(now), day);

        BusyTime? busy = null;
        if (setup is not null && DinnerAway.AsksTheCalendar(hour, tonight))
        {
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bounded.CancelAfter(BeatReplies.CalendarWait);
            try
            {
                var rules = setup.Rules;
                var calendars = WorkoutWeekCalendarSeams.Create(context, KeyFamily.HouseholdMeal).Calendars;
                var snapshot = await calendars.ReadAsync(ZoneClock.StartOfDay(day, rules.Zone), ZoneClock.StartOfDay(day.AddDays(1), rules.Zone), bounded.Token);
                busy = BusyTime.ForDay(owner.Person, day, rules, snapshot);
            }
            catch (OperationCanceledException)
            {
                // The calendars didn't answer in time: unread, so no card on this ask; the wrist asks again while the hour lasts.
                busy = null;
            }
            catch (Exception failure) when (failure is Java.Lang.Exception or InvalidOperationException or HttpRequestException or IOException)
            {
                // The calendars refused (a sign-in, the network): unread, said by its shape only.
                HeadLog.Quiet(Tag, "BEAT the calendars couldn’t be read for the dinner hour", failure);
                busy = null;
            }
        }

        return DinnerAway.Judge(hour, owner.Zone, day, tonight, busy);
    }
}
