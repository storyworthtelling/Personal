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
/// calendar that won't answer in time is unread, and any failure while gathering is "couldn't tell" (release E fix round): either is
/// no card, and the wrist asks again while the hour lasts. It never throws. Built, device check pending.
/// </summary>
internal static class BeatDinnerSource
{
    private const string Tag = "Beat"; // not copy: the log's tag

    public static async Task<DinnerAnswer> ReadAsync(Context context, CancellationToken cancellationToken)
    {
        // The hour first, on its own: a failure here (the setup unreadable, an owner the setup doesn't name) is "couldn't tell", with
        // no hour, so the wrist keeps the one it has. Logged by its shape only; the answer stays well-formed (release E fix round).
        WeekOwner? owner;
        SetupRules? setup;
        FamilyDinner? hour;
        try
        {
            owner = WorkoutsTabServices.OwnerOf(context);
            if (owner is null)
            {
                return new DinnerAnswer(null, DinnerJudgement.NoHour);
            }

            var workScheduleJson = new ConstitutionConnections(context).WorkScheduleJson;
            setup = PlanningSetupFile.Read(Path.Combine(owner.Folder, WorkoutWeekCalendarSeams.SetupFile)) is HouseholdSetupRead.Configured configured
                ? SetupRules.From(configured.Setup, string.IsNullOrWhiteSpace(workScheduleJson) ? null : workScheduleJson, TimeZoneInfo.Local)
                : null;
            hour = DinnerAway.HourOf(setup);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            HeadLog.Quiet(Tag, "BEAT the dinner hour couldn’t be read", failure);
            return DinnerAway.Failed(null);
        }

        // Then tonight: the saved week and, unless tonight is already out, the calendars. Anything that fails here (the week's read,
        // the calendar read, BusyTime refusing an owner who isn't one of the setup's adults) is "couldn't tell" with the hour.
        try
        {
            var now = DateTimeOffset.Now;
            var day = ZoneClock.DayOf(now, owner.Zone);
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
                    // The calendars didn't answer in time: unread, so the evening is "unknown" and the wrist asks again a few times
                    // while the hour lasts (DinnerCard.ReAskAfter); no card on a guess.
                    busy = null;
                }
            }

            return DinnerAway.Judge(hour, owner.Zone, day, tonight, busy);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            HeadLog.Quiet(Tag, "BEAT tonight couldn’t be judged for the dinner hour", failure);
            return DinnerAway.Failed(hour);
        }
    }
}
