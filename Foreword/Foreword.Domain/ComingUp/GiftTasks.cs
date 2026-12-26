using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;

namespace Foreword.Domain.ComingUp;

/// <summary>A gift task to take away because its party was called off.</summary>
public sealed record GiftGone(string Id, bool Shared);

/// <summary>What a morning does about gifts: tasks to save, chores to save, and the ones to take away.</summary>
public sealed record GiftPlan(ComingUpBook Book, IReadOnlyList<ForewordTask> Tasks, IReadOnlyList<SharedChore> Chores, IReadOnlyList<GiftGone> Gone);

/// <summary>
/// The gift to get, asked for a week ahead or the next morning when a party is heard of later (the owner's rulings). One gift a
/// person, whether their birthday, their party or both are known, and whichever phone asked first.
/// </summary>
public static class GiftTasks
{
    // not copy: the start of a gift task's id
    private const string Prefix = "gift-";
    private const string TitleStart = "Get a gift for ";
    private const string DateFormat = "yyyyMMdd";

    private const int Minutes = 20;

    /// <summary>A birthday and its party are this close together or they are two occasions.</summary>
    private const int SameOccasionDays = 30;

    /// <param name="readAll">Whether every calendar opened: a party that can't be seen hasn't been called off.</param>
    public static GiftPlan Plan(ComingUpBook book, IReadOnlyList<ForewordTask> own, IReadOnlyList<SharedChore> chores, DateOnly today, string? me, bool readAll)
    {
        var made = book.Gifts.ToList();
        var tasks = new List<ForewordTask>();
        var newChores = new List<SharedChore>();
        var gone = new List<GiftGone>();

        foreach (var occasion in book.Found.Where(o => o.Gift != GiftFor.Nobody && o.On >= today && o.On <= today.AddDays(ComingUpBook.WeekAhead)).OrderBy(o => o.On))
        {
            var before = made.FindIndex(gift => gift.Source == occasion.Source && Near(gift.On, occasion.On));
            if (before >= 0)
            {
                Follow(occasion, made[before]);
                made[before] = made[before] with { On = occasion.On };
                continue;
            }

            if (made.Any(gift => Same(gift.Person, gift.On, occasion)))
            {
                continue;
            }

            var id = IdOf(occasion);
            var asked = chores.Concat(newChores).FirstOrDefault(chore => chore.Id == id || AskedFor(chore, occasion));
            if (asked is null)
            {
                Make(occasion, id);
            }

            made.Add(new GiftMade(occasion.Source, asked?.Id ?? id, occasion.Person, occasion.On));
        }

        if (readAll)
        {
            foreach (var gift in made.Where(CalledOff).ToList())
            {
                if (own.Any(task => task.Id == gift.TaskId && task.DoneOn is null))
                {
                    gone.Add(new GiftGone(gift.TaskId, false));
                }
                else if (chores.Any(chore => chore.Id == gift.TaskId && chore.DoneOn is null))
                {
                    gone.Add(new GiftGone(gift.TaskId, true));
                }

                made.Remove(gift);
            }
        }

        return new GiftPlan(book with { Gifts = made }, tasks, newChores, gone);

        void Make(Occasion occasion, string id)
        {
            var task = new ForewordTask
            {
                Id = id,
                Title = TitleStart + (occasion.Person ?? "the birthday party"),
                Kind = TaskKind.Once,
                Minutes = Minutes,
                NeedsHome = false,
                About = About(occasion),
            };
            if (occasion.Gift == GiftFor.Own)
            {
                tasks.Add(task);
            }
            else
            {
                newChores.Add(new SharedChore { Task = task, AssigneeId = occasion.Gift == GiftFor.HouseholdMine ? me : null });
            }
        }

        // An occasion that moved: its open task says the new day.
        void Follow(Occasion occasion, GiftMade gift)
        {
            var about = About(occasion);
            if (own.FirstOrDefault(task => task.Id == gift.TaskId) is { DoneOn: null } task && task.About != about)
            {
                tasks.Add(task with { About = about });
            }
            else if (chores.FirstOrDefault(chore => chore.Id == gift.TaskId) is { DoneOn: null } chore && chore.Task.About != about)
            {
                newChores.Add(chore with { Task = chore.Task with { About = about } });
            }
        }

        // Only a party can be: a birthday doesn't leave the calendar.
        bool CalledOff(GiftMade gift) =>
            gift.Source.StartsWith("event:", StringComparison.Ordinal) // not copy: a key
            && gift.On >= today
            && book.Found.All(occasion => occasion.Source != gift.Source && !Same(gift.Person, gift.On, occasion));
    }

    private static string About(Occasion occasion) =>
        (occasion.Kind == OccasionKind.Party ? "Party " : "Birthday ") + AwayWords.Day(occasion.On);

    private static bool Same(string? person, DateOnly on, Occasion occasion) =>
        person is not null && occasion.Person is not null && Near(on, occasion.On) && OccasionWords.SamePerson(person, occasion.Person);

    private static bool Near(DateOnly one, DateOnly other) => Math.Abs(one.DayNumber - other.DayNumber) <= SameOccasionDays;

    /// <summary>A gift either phone already put on the shared list for this person, about now.</summary>
    private static bool AskedFor(SharedChore chore, Occasion occasion) =>
        chore.Id.StartsWith(Prefix, StringComparison.Ordinal)
        && chore.Id.Length > Prefix.Length + DateFormat.Length
        && DateOnly.TryParseExact(chore.Id.AsSpan(Prefix.Length, DateFormat.Length), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
        && chore.Task.Title.StartsWith(TitleStart, StringComparison.Ordinal)
        && Same(chore.Task.Title[TitleStart.Length..], on, occasion);

    /// <summary>The same id on both phones for the same person and day, so two phones that ask at once ask for one gift.</summary>
    private static string IdOf(Occasion occasion)
    {
        var who = occasion.Person?.ToLowerInvariant() ?? occasion.Source;
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(who)))[..10];
        return Prefix + occasion.On.ToString(DateFormat, CultureInfo.InvariantCulture) + "-" + digest;
    }
}
