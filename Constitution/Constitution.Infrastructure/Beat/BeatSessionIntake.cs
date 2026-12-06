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
/// What one pass of Health Connect's waiting writes came to: its outcome (null when nothing waited), how many sessions went to Health
/// Connect, and the store's failure when the marks could not be saved, for its type name in the log.
/// </summary>
public sealed record BeatHealthPass(BeatOutcome? Health, int Written, Exception? Failure);

/// <summary>
/// Takes a finished session from the wrist (P14 D2, W-8.1.1; A29, A66).
///
/// <para><b><c>kept</c> is answered only once the store holds the session</b>: it is the one word that lets the watch delete it. A
/// session already kept is answered <c>kept</c> again and written nowhere twice. <see cref="Keep"/> is the save alone, so the
/// carrier sends <c>kept</c> straight after it and gives Health Connect only what is left of the turn (release D fix round).
/// Health Connect is the second copy (A66), written by <see cref="WriteWaitingAsync"/>: after a new session, when the app opens and
/// on the Body pass; its failure never holds the answer back (the store is the record, and a session stranded on the watch would be
/// lost with it); the write waits in the store and is tried again, newest first, a batch at a time, by client record ids that make
/// a repeated write the same record. A denied or missing Health Connect stops the batch. The marks are put on the sessions as they
/// stand after the writes, so a session kept meanwhile is never dropped by them.</para>
///
/// <para>An unreadable store is not a reason to strand every later session on the watch: the session is kept in a fresh list, and the
/// file store sets the damaged copy aside before it writes.</para>
/// </summary>
public sealed class BeatSessionIntake(IBeatSessionStore store, IBeatHealthWriter health, Func<DateTimeOffset> clock, TimeZoneInfo zone, string? person)
{
    /// <summary>The session kept and the answer to send, or why not; Health Connect is not touched.</summary>
    public BeatIntakeResult Keep(BeatSession session)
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
            return new BeatIntakeResult(BeatOutcome.Kept, reply, null, 0, null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Not kept, so not answered: the watch holds the session and sends it again. The carrier logs the type.
            return new BeatIntakeResult(BeatOutcome.NotKept, null, null, 0, failure);
        }
    }

    /// <summary>Keeps the session, then writes what waits for Health Connect: the two steps the carrier takes, in one call.</summary>
    public async Task<BeatIntakeResult> TakeAsync(BeatSession session, CancellationToken cancellationToken)
    {
        var kept = Keep(session);
        if (kept.Outcome != BeatOutcome.Kept)
        {
            return kept;
        }

        var pass = await WriteWaitingAsync(cancellationToken).ConfigureAwait(false);
        return kept with { Health = pass.Health, Written = pass.Written, Failure = pass.Failure };
    }

    /// <summary>Writes the kept sessions Health Connect does not have yet, newest first, a batch at a time.</summary>
    public async Task<BeatHealthPass> WriteWaitingAsync(CancellationToken cancellationToken)
    {
        if (store.Load() is not KeptSessionsRead.Held read)
        {
            return new BeatHealthPass(null, 0, null);
        }

        var settled = new List<string>();
        var written = 0;
        BeatOutcome? outcome = null;
        foreach (var waiting in BeatSessionBook.Waiting(read.Sessions))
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
            return new BeatHealthPass(outcome, written, null);
        }

        try
        {
            // Marked on the sessions as they stand now, not as they stood before the writes.
            var now = store.Load() is KeptSessionsRead.Held after ? after.Sessions : read.Sessions;
            store.Save(BeatSessionBook.Written(now, settled));
            return new BeatHealthPass(outcome, written, null);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // The sessions are kept; only the marks are lost, and a repeated write is the same record.
            return new BeatHealthPass(outcome, written, failure);
        }
    }
}
