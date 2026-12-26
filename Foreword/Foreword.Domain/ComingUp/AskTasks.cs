using Foreword.Domain.Models;
using Foreword.Domain.Tasks;

namespace Foreword.Domain.ComingUp;

/// <summary>What a morning does about what Post found asked for: tasks to save, and the ids of those to take away.</summary>
public sealed record AskPlan(ComingUpBook Book, IReadOnlyList<ForewordTask> Tasks, IReadOnlyList<string> Gone);

/// <summary>
/// Slips to sign and things to bring, on this phone's own tasks a week before they are due, or before the event when no day is
/// given (the owner's approved board 6). The event on the calendar is the word on when: one that moves takes its task with it, and
/// one that goes takes it away.
/// </summary>
public static class AskTasks
{
    /// <summary>The furthest the calendar is read for an event that asks something. Past it, Post's own date stands.</summary>
    public const int MostDays = 60;

    // not copy: the start of an ask task's id
    private const string Prefix = "ask-";

    private const int Minutes = 10;
    private const int MostTitle = 40;

    /// <summary>How far the calendar has to be read to see every event that asks something.</summary>
    public static DateOnly LookTo(ComingUpBook book, IReadOnlyList<PostAsk> asks, DateOnly today)
    {
        var ids = asks.Select(ask => ask.Id).ToHashSet();
        var furthest = asks.Select(ask => ask.On).Concat(book.Asks.Where(made => ids.Contains(made.Id)).Select(made => made.On))
            .Append(today.AddDays(Occasions.DaysAhead)).Max();
        return furthest < today.AddDays(MostDays) ? furthest : today.AddDays(MostDays);
    }

    /// <param name="lookedTo">The last day <paramref name="events"/> covers.</param>
    /// <param name="readAll">Whether every calendar opened: an event that can't be seen hasn't been called off.</param>
    public static AskPlan Plan(
        ComingUpBook book, IReadOnlyList<PostAsk> asks, IReadOnlyList<CalendarEvent> events, IReadOnlyList<ForewordTask> own, DateOnly today, DateOnly lookedTo, bool readAll)
    {
        var made = book.Asks.ToList();
        var tasks = new List<ForewordTask>();
        var gone = new List<string>();

        // One ask on two children's calendars is one task, standing while either event does.
        foreach (var same in asks.GroupBy(ask => ask.Id))
        {
            var ask = same.First();
            var at = made.FindIndex(one => one.Id == ask.Id);
            var open = own.FirstOrDefault(task => task.Id == Prefix + ask.Id && task.DoneOn is null);
            if (DayOf(same) is not { } on)
            {
                if (at >= 0 && readAll && made[at].On >= today && made[at].On <= lookedTo)
                {
                    if (open is not null)
                    {
                        gone.Add(open.Id);
                    }

                    made.RemoveAt(at);
                }

                continue;
            }

            var due = ask.By is { } by && by <= on ? by : (DateOnly?)null;
            var about = About(ask, on, due);
            if (at >= 0)
            {
                made[at] = made[at] with { On = on };
                if (open is not null && open.About != about)
                {
                    tasks.Add(open with { About = about });
                }
            }
            else if (today >= (due ?? on).AddDays(-ComingUpBook.WeekAhead))
            {
                made.Add(new AskMade(ask.Id, on));
                tasks.Add(new ForewordTask
                {
                    Id = Prefix + ask.Id,
                    Title = ask.Do,
                    Kind = TaskKind.Once,
                    Minutes = Minutes,
                    NeedsHome = false, // being away doesn't move the day it is due
                    About = about,
                });
            }
        }

        return new AskPlan(book with { Asks = made }, tasks, gone);

        DateOnly? DayOf(IEnumerable<PostAsk> same)
        {
            var copies = same.ToList();
            var seen = events.Where(e => copies.Any(ask => ask.IsAbout(e))).Select(e => DateOnly.FromDateTime(e.Start)).Where(day => day >= today).ToList();
            if (seen.Count > 0)
            {
                return seen.Min();
            }

            return copies[0].On >= today && (!readAll || copies[0].On > lookedTo) ? copies[0].On : null;
        }
    }

    private static string About(PostAsk ask, DateOnly on, DateOnly? due)
    {
        var title = ask.Title.Length <= MostTitle ? ask.Title : ask.Title[..(MostTitle - 1)].TrimEnd() + "…";
        var from = ask.From switch
        {
            "school" => "from school mail", // not copy: a wire value
            "flyer" => "from a flyer", // not copy: a wire value
            _ => "from mail",
        };
        return (due is { } day ? "Due " + AwayWords.Day(day) : $"{title} {AwayWords.Day(on)}") + " · " + from;
    }
}
