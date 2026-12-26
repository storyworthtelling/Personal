using Foreword.Domain.Models;
using Storyworthtelling.Time;

namespace Foreword.Domain.ComingUp;

/// <summary>
/// The events to look through, each already in its columns: which calendars are the household's (the family's or a child's,
/// where a school event counts) and which print.
/// </summary>
public sealed record OccasionCalendar(IReadOnlyList<CalendarEvent> Events, Func<string, bool> IsHouseholds, Func<string, bool> IsPrinted);

/// <summary>
/// What is coming up (Lapses, the owner's approved boards 4 and 5): birthdays from the household and the phone's contacts,
/// school events on the household's calendars, and birthday parties on any calendar that haven't been declined.
/// </summary>
public static class Occasions
{
    /// <summary>How far ahead is looked, so a thing is known before its week begins and only a late one is "just added".</summary>
    public const int DaysAhead = 14;

    public static IReadOnlyList<Occasion> Birthdays(OccasionHousehold household, IReadOnlyList<ContactBirthday> contacts, DateOnly today)
    {
        var found = new List<Occasion>();
        foreach (var person in household.People)
        {
            if (person.Birthdate is not { } born)
            {
                continue;
            }

            var on = Next(born.Month, born.Day, today);
            var age = on.Year - born.Year;
            var title = age > 0 ? $"{person.Name} turns {age}" : Theirs(person.Name);
            found.Add(new Occasion("birthday:" + person.Id, OccasionKind.Birthday, title, on, true, person.Name, GiftFrom(household, person))); // not copy: a key
        }

        foreach (var contact in contacts.DistinctBy(contact => (contact.Name.ToLowerInvariant(), contact.Month, contact.Day)))
        {
            var on = Next(contact.Month, contact.Day, today);
            if (found.Any(known => known.On == on && known.Household && OccasionWords.SamePerson(known.Person!, contact.Name)))
            {
                continue; // a member of the household who is also in the contacts
            }

            var gift = !contact.Starred ? GiftFor.Nobody : household.Shares ? GiftFor.HouseholdMine : GiftFor.Own;
            found.Add(new Occasion("birthday:" + contact.Name.ToLowerInvariant(), OccasionKind.Birthday, Theirs(contact.Name), on, false, contact.Name, gift)); // not copy: a key
        }

        return [.. found.Where(occasion => occasion.On <= today.AddDays(DaysAhead)).OrderBy(occasion => occasion.On)];
    }

    /// <summary>
    /// The parties and school events among the calendar's. <paramref name="judged"/> is what Claude said of a title the words
    /// don't settle, null for one nobody has read.
    /// </summary>
    public static IReadOnlyList<Occasion> Events(OccasionCalendar calendar, OccasionHousehold household, Func<string, bool?> judged, DateOnly today)
    {
        var found = new List<Occasion>();

        // One event on two calendars is one: the household's copy is kept, since its gift is anybody's.
        foreach (var same in Counted(calendar, today).GroupBy(e => (e.Title.Trim().ToLowerInvariant(), e.Start)))
        {
            var e = same.OrderBy(copy => calendar.IsHouseholds(copy.SourceCalendarId) ? 0 : 1).First();
            var party = OccasionWords.IsParty(e.Title, e.IsAllDay);
            if (!party && !(calendar.IsHouseholds(e.SourceCalendarId) && (OccasionWords.IsSchool(e.Title) || judged(e.Title) == true)))
            {
                continue;
            }

            var person = party ? OccasionWords.PartyPerson(e.Title) : null;
            found.Add(new Occasion(
                "event:" + e.EventId, // not copy: a key
                party ? OccasionKind.Party : OccasionKind.School,
                Said(e, household),
                DateOnly.FromDateTime(e.Start),
                calendar.IsHouseholds(e.SourceCalendarId),
                person,
                party ? PartyGift(household, person, calendar.IsHouseholds(e.SourceCalendarId)) : GiftFor.Nobody)
            {
                Printed = same.Any(copy => calendar.IsPrinted(copy.SourceCalendarId)),
            });
        }

        return found;
    }

    /// <summary>The titles worth asking about: on a household calendar, not settled by their words and not read before.</summary>
    public static IReadOnlyList<string> ToRead(OccasionCalendar calendar, Func<string, bool?> judged, DateOnly today) =>
    [
        .. Counted(calendar, today)
            .Where(e => calendar.IsHouseholds(e.SourceCalendarId))
            .Select(e => new { e.Title, e.IsAllDay })
            .Where(e => !OccasionWords.IsParty(e.Title, e.IsAllDay) && !OccasionWords.IsSchool(e.Title) && judged(e.Title) is null)
            .Select(e => e.Title)
            .Distinct(),
    ];

    /// <summary>One of a kind, still to come, not declined, and not Foreword's own Task time.</summary>
    private static IEnumerable<CalendarEvent> Counted(OccasionCalendar calendar, DateOnly today) =>
        calendar.Events.Where(e =>
            e.Recurrence is RecurrenceFrequency.None or RecurrenceFrequency.Yearly
            && !e.IsDeclined
            && e.TaskTimeKey is null
            && !string.IsNullOrWhiteSpace(e.Title)
            && DateOnly.FromDateTime(e.Start) >= today
            && DateOnly.FromDateTime(e.Start) <= today.AddDays(DaysAhead));

    private static string Said(CalendarEvent e, OccasionHousehold household)
    {
        var text = e.IsAllDay ? e.Title.Trim() : $"{e.Title.Trim()}, {TimeFormats.Clock12(e.Start)}";

        // The child it is for. Everyone's names nobody.
        var going = household.People.Where(person => e.Columns.Contains(new PersonColumn(person.Name))).ToList();
        var children = going.Where(person => person.IsChild).Select(person => person.Name).ToList();
        return children.Count == 0 || going.Count == household.People.Count ? text : $"{text} · {string.Join(", ", children)}";
    }

    private static GiftFor PartyGift(OccasionHousehold household, string? person, bool onAHouseholdCalendar)
    {
        if (person is not null && household.People.FirstOrDefault(p => OccasionWords.SamePerson(p.Name, person)) is { } ours)
        {
            return GiftFrom(household, ours);
        }

        return !household.Shares ? GiftFor.Own : onAHouseholdCalendar ? GiftFor.Household : GiftFor.HouseholdMine;
    }

    private static GiftFor GiftFrom(OccasionHousehold household, HouseholdBirthday person) =>
        person.Id == household.Me ? GiftFor.Nobody
        : household.Shares && person.IsChild ? GiftFor.Household
        : GiftFor.Own;

    /// <summary>The next time the day comes round. The 29th of February is the 28th in a year without one.</summary>
    private static DateOnly Next(int month, int day, DateOnly today)
    {
        var on = In(today.Year);
        return on >= today ? on : In(today.Year + 1);

        DateOnly In(int year) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
    }

    private static string Theirs(string name) => $"{name}’s birthday";
}
