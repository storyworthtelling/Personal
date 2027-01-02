using Binding.Domain.Things;
using Storyworthtelling.Things;

namespace Binding.Infrastructure.Things;

/// <summary>
/// Everything Binding does with things, whatever page asked for it: finding, asking, switching and mending. It keeps the one book,
/// writes it down after each change, and says when it has changed. Called from any thread.
/// </summary>
public sealed class ThingDesk
{
    public static readonly TimeSpan LookFor = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LookAgainFor = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan BlinkFor = TimeSpan.FromMilliseconds(700);
    private const int AtOnce = 8;

    private readonly IThingRoads roads;
    private readonly ThingBookFile file;
    private readonly TimeProvider clock;
    private readonly Action<string> log;
    private readonly Func<CancellationToken, Task<bool>>? newKeys;
    private readonly Lock gate = new();
    private ThingBook book;

    /// <param name="newKeys">Looks for keys to things none of the known ones open; true when there may be some.</param>
    public ThingDesk(
        IThingRoads roads, ThingBookFile file, TimeProvider? clock = null, Action<string>? log = null,
        Func<CancellationToken, Task<bool>>? newKeys = null)
    {
        this.newKeys = newKeys;
        this.roads = roads;
        this.file = file;
        this.clock = clock ?? TimeProvider.System;
        this.log = log ?? (_ => { });
        book = file.Load();
    }

    /// <summary>The book changed. Raised on whichever thread changed it.</summary>
    public event Action? Changed;

    public ThingBook Book
    {
        get
        {
            lock (gate)
            {
                return book;
            }
        }
    }

    public DateTimeOffset Now => clock.GetUtcNow();

    public void Change(Func<ThingBook, ThingBook> change)
    {
        lock (gate)
        {
            var changed = change(book);
            if (ReferenceEquals(changed, book))
            {
                return;
            }

            book = changed;
            file.Save(book);
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Looks over the Wi-Fi. What Binding can ask joins the book as it is heard; the rest is only told, since a thing it can't ask
    /// would sit on the list doing nothing. When something needs a key Binding hasn't got, it looks for one and then looks again,
    /// so what is found can hold one thing twice, the later being what is now known of it.
    /// </summary>
    public async Task<IReadOnlyList<FoundThing>> FindAsync(Action<FoundThing>? heard, CancellationToken cancel)
    {
        var found = await LookAsync(LookFor, heard, cancel);
        return newKeys is not null && found.Any(one => one.Road == ThingRoad.Tuya && Book.For($"{one.Road}:{one.Id}") is null)
            && await newKeys(cancel)
                ? [.. found, .. await LookAsync(LookAgainFor, heard, cancel)]
                : found;
    }

    /// <summary>Asks every thing how it is, a few at a time. One that says nothing is asked once more, since one lost message is ordinary.</summary>
    public async Task AskAllAsync(CancellationToken cancel)
    {
        using var room = new SemaphoreSlim(AtOnce);
        await Task.WhenAll(Book.Entries.Select(async entry =>
        {
            await room.WaitAsync(cancel);
            try
            {
                if (await AskAsync(entry.Thing.Key, null, cancel) is { Outcome: ThingOutcome.Silent })
                {
                    await AskAsync(entry.Thing.Key, null, cancel);
                }
            }
            finally
            {
                room.Release();
            }
        }));
    }

    /// <summary>Asks a thing, or tells it to change, and writes down how it went. Null when Binding can't ask it.</summary>
    public async Task<ThingAnswer?> AskAsync(string key, ThingChange? change, CancellationToken cancel)
    {
        if (Book.For(key)?.Thing is not { } thing || roads.Open(thing) is not { } open)
        {
            return null;
        }

        var answer = change is null ? await open.ReadAsync(cancel) : await open.SetAsync(change, cancel);
        cancel.ThrowIfCancellationRequested();
        Change(now => now.Asked(key, Now, answer));
        if (ThingLogLines.Asked(thing, answer) is { } line)
        {
            log(line);
        }

        return answer;
    }

    /// <summary>Turns a thing the other way twice, so it can be told which it is. It ends as it began.</summary>
    public async Task<bool> BlinkAsync(string key, CancellationToken cancel)
    {
        if (await AskAsync(key, null, cancel) is not { State: { } before })
        {
            return false;
        }

        var answered = true;
        for (var turn = 0; turn < 4; turn++)
        {
            answered &= await AskAsync(key, new ThingChange(On: turn % 2 == 0 ? !before.On : before.On), CancellationToken.None) is { Answered: true };
            await Task.Delay(BlinkFor, clock, CancellationToken.None);
        }

        return answered;
    }

    /// <summary>
    /// What Binding can do by itself: ask again, then look for the thing at a new address, which is where most lost ones are, since
    /// a router may hand out new ones. Null once it answers.
    /// </summary>
    public async Task<TriedAlready?> TryMendAsync(string key, CancellationToken cancel)
    {
        if (await MendStepAsync(key, "asked again", cancel))
        {
            return null;
        }

        // Setting a thing up again in Smart Life gives it a new key, and it turns the old one away.
        if (newKeys is not null && Book.For(key) is { Thing.Road: ThingRoad.Tuya, Record.Asks: [.., { Outcome: ThingOutcome.Refused }] }
            && await newKeys(cancel) && await MendStepAsync(key, "asked with a new key", cancel))
        {
            return null;
        }

        var found = await LookAsync(LookAgainFor, null, cancel);
        var there = found.Any(one => $"{one.Road}:{one.Id}" == key);
        return there && await MendStepAsync(key, "found again", cancel) ? null : new TriedAlready(there);
    }

    /// <summary>Asks a thing that is being mended; the first answer after a silence counts as a mend.</summary>
    public async Task<bool> MendStepAsync(string key, string step, CancellationToken cancel)
    {
        var broken = Book.For(key)?.Health(Now) == ThingHealth.NotAnswering;
        var answers = await AskAsync(key, null, cancel) is { Answered: true };
        if (broken && answers)
        {
            Change(now => now.MendedAt(key, Now));
        }

        if (Book.For(key)?.Thing is { } thing)
        {
            log(ThingLogLines.Mend(thing, step, answers));
        }

        return answers;
    }

    /// <summary>
    /// Whether a thing being mended is back. Silence isn't written down, or an open mending page would be what a thing is judged on;
    /// its first answer is, as any is.
    /// </summary>
    public async Task<bool> IsBackAsync(string key, CancellationToken cancel) =>
        Book.For(key)?.Thing is { } thing && roads.Open(thing) is { } open
        && await open.ReadAsync(cancel) is { Answered: true }
        && await MendStepAsync(key, "came back", cancel);

    /// <summary>How many other things were asked last time around, and how many of them answered.</summary>
    public (int Asked, int Answering) Others(string key)
    {
        var others = Book.Entries.Where(entry => entry.Thing.Key != key && entry.Record.Asks.Count > 0).ToList();
        return (others.Count, others.Count(entry => entry.Record.Asks[^1].Outcome == ThingOutcome.Answered));
    }

    private async Task<IReadOnlyList<FoundThing>> LookAsync(TimeSpan time, Action<FoundThing>? heard, CancellationToken cancel)
    {
        var found = new List<FoundThing>();
        await roads.FindAsync(one =>
        {
            lock (found)
            {
                found.Add(one);
            }

            Change(now =>
            {
                var next = now.Found(one);
                return next.For($"{one.Road}:{one.Id}") is { } entry && roads.Open(entry.Thing) is not null ? next : now;
            });
            heard?.Invoke(one);
        }, time, cancel);

        lock (found)
        {
            log(ThingLogLines.Found(found));
            return found.ToList();
        }
    }
}
