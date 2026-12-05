using Constitution.Domain.Calendar;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// What taking one session from the wrist came to: the outcome for the log, the answer to send (null when the store refused, so the
/// watch holds the session and sends it again), Health Connect's outcome (null when nothing was there to write), how many sessions
/// went to Health Connect, and the store's failure, for its type name in the log.
/// </summary>
public sealed record BeatIntakeResult(BeatOutcome Outcome, SessionKept? Reply, BeatOutcome? Health, int Written, Exception? Failure);

/// <summary>
/// Takes a finished session from the wrist (P14 D2, W-8.1.1; A29, A66).
///
/// <para><b><c>kept</c> is answered only once the store holds the session</b>: it is the one word that lets the watch delete it. A
/// session already kept is answered <c>kept</c> again and written nowhere twice. Health Connect is the second copy (A66): it is
/// written after the store, and its failure does not hold the answer back (the store is the record, and a session stranded on the
/// watch would be lost with it); the write waits in the store and is tried again with each later session, newest first, a batch
/// at a time, by client record ids that make a repeated write the same record. A denied or missing Health Connect stops the batch.</para>
///
/// <para>An unreadable store is not a reason to strand every later session on the watch: the session is kept in a fresh list, and the
/// file store sets the damaged copy aside before it writes.</para>
/// </summary>
public sealed class BeatSessionIntake(IBeatSessionStore store, IBeatHealthWriter health, Func<DateTimeOffset> clock, TimeZoneInfo zone, string? person)
{
    public async Task<BeatIntakeResult> TakeAsync(BeatSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var reply = new SessionKept(session.Id);
        var held = store.Load() is KeptSessionsRead.Held read ? read.Sessions : [];
        var day = ZoneClock.DayOf(session.Start, zone);
        var keep = BeatSessionBook.Keep(held, session, day, clock());
        if (keep.AlreadyKept)
        {
            return new BeatIntakeResult(BeatOutcome.AlreadyKept, reply, null, 0, null);
        }

        try
        {
            store.Save(keep.Held);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Not kept, so not answered: the watch holds the session and sends it again. The carrier logs the type.
            return new BeatIntakeResult(BeatOutcome.NotKept, null, null, 0, failure);
        }

        var settled = new List<string>();
        var written = 0;
        BeatOutcome? outcome = null;
        foreach (var waiting in BeatSessionBook.Waiting(keep.Held))
        {
            var kind = person is null ? null : BeatTodayPlan.KindOfWorkout(waiting.Session.Workout, person, waiting.Day);
            if (HealthWritePlan.For(waiting.Session, kind) is not { } records)
            {
                settled.Add(waiting.Session.Id);
                continue;
            }

            var answer = await health.WriteAsync(records, cancellationToken).ConfigureAwait(false);
            if (answer != BeatHealthWrite.Written)
            {
                outcome = answer switch
                {
                    BeatHealthWrite.Denied => BeatOutcome.HealthDenied,
                    BeatHealthWrite.Unsupported => BeatOutcome.HealthUnsupported,
                    _ => BeatOutcome.HealthFailed,
                };
                break;
            }

            settled.Add(waiting.Session.Id);
            written++;
            outcome = BeatOutcome.HealthWritten;
        }

        if (settled.Count == 0)
        {
            return new BeatIntakeResult(BeatOutcome.Kept, reply, outcome, written, null);
        }

        try
        {
            store.Save(BeatSessionBook.Written(keep.Held, settled));
            return new BeatIntakeResult(BeatOutcome.Kept, reply, outcome, written, null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // The session is kept (the first save landed); only the marks are lost, and a repeated write is the same record.
            return new BeatIntakeResult(BeatOutcome.Kept, reply, outcome, written, failure);
        }
    }
}
