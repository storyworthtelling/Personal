using Android.Content;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>How a finished session's hand-back went, for the Done screen's quiet line.</summary>
internal enum HandBackResult
{
    Kept,
    Held,
}

/// <summary>
/// Hands finished sessions to Constitution and lets each go only on its <c>kept</c> (P14 D3, W-7.1.4, A29). A session is
/// sealed and written down first (<see cref="PendingSessions"/>), then sent; when Constitution answers that it kept it, the file
/// is deleted, and when it does not, the file stays and is tried again when Beat next opens or Constitution's phone next comes
/// near, paced by <see cref="HandBackPace"/>. Past <see cref="HandBackPace.MostHeld"/> the oldest are let go, and a file that
/// will not open is let go too; both are counted in the log. One pass at a time; a cue that comes while one runs is dropped,
/// since the pass already running reads every held session. Never on the main thread.
/// </summary>
internal static class HandBack
{
    private static readonly SemaphoreSlim OnePass = new(1, 1);
    private static readonly object Gate = new();

    // Each held session's failed tries in a row and its last try, in memory: a new process starts them again.
    private static readonly Dictionary<string, (int Failures, DateTimeOffset Last)> Tries = new(StringComparer.Ordinal);

    /// <summary>
    /// A session just finished: written down, then handed back at once. Its checkpoint goes once the finished copy is written
    /// (or kept), and none is written after (release D fix round, part 2): the same id, so a copy that slipped through is answered
    /// <c>kept</c> by the phone's AlreadyKept and written nowhere twice.
    /// </summary>
    public static async Task<HandBackResult> FinishAsync(Context context, BeatSession session)
    {
        var pending = PendingSessions.Shared;
        pending.Finished(session.Id);
        var written = true;
        try
        {
            pending.Put(context, session);
        }
        catch (Exception failure)
        {
            // Sealing or writing failed: the session goes from memory once, and is lost if the phone does not keep it.
            written = false;
            BeatLog.Quiet("BEAT a finished session wouldn’t seal", failure);
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.NotSealed));
        }

        await OnePass.WaitAsync();
        try
        {
            if (written)
            {
                pending.RemoveCheckpoint(context, session.Id);
            }
            var kept = await TryAsync(context, session);
            if (kept && written)
            {
                pending.Remove(context, session.Id);
            }
            else if (kept)
            {
                // Kept from memory with nothing written: the last checkpoint is let go too, or it would come back as a copy.
                pending.RemoveCheckpoint(context, session.Id);
            }
            return kept ? HandBackResult.Kept : HandBackResult.Held;
        }
        finally
        {
            OnePass.Release();
        }
    }

    /// <summary>Tries every held session that the cue makes due; a pass already running covers this cue too.</summary>
    public static async Task RetryAsync(Context context, HandBackCue cue)
    {
        if (!await OnePass.WaitAsync(TimeSpan.Zero))
        {
            return;
        }
        try
        {
            var pending = PendingSessions.Shared;
            Recover(context, pending);
            var held = pending.Held(context);
            var letGo = HandBackPace.LetGo(held);
            foreach (var id in letGo)
            {
                pending.Remove(context, id);
                Forget(id);
            }
            if (letGo.Count > 0)
            {
                BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.LetGo, letGo.Count));
            }

            var tried = 0;
            var now = DateTimeOffset.UtcNow;
            foreach (var id in held.Skip(letGo.Count))
            {
                if (!Due(id, cue, now))
                {
                    continue;
                }
                var read = pending.Open(context, id);
                if (read.Session is not { } session)
                {
                    if (HeldOpenings.LetGo(read.Opening))
                    {
                        pending.Remove(context, id);
                        Forget(id);
                        BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.Unopenable));
                    }
                    else
                    {
                        // The keystore stumbled or isn't unlocked yet: the session stays, and the next cue tries it again.
                        BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.NotOpenedYet));
                    }
                    continue;
                }
                tried++;
                if (await TryAsync(context, session))
                {
                    pending.Remove(context, id);
                }
            }
            if (tried > 0)
            {
                BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.Retried, tried));
            }
            var still = pending.Held(context).Count;
            if (still > 0)
            {
                BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.HeldOnWatch, still));
            }
        }
        catch (Exception failure)
        {
            // The files could not be listed or read: nothing is lost, and the next cue tries again.
            BeatLog.Quiet("BEAT a pass over the held sessions stopped", failure);
        }
        finally
        {
            OnePass.Release();
        }
    }

    // A live session's checkpoints (release D fix round, part 2): one with no live session behind it (the process died
    // mid-session) is held as the stopped session it is and handed back with the rest; one whose session was written down whole
    // is let go. The live session's own is left alone.
    private static void Recover(Context context, PendingSessions pending)
    {
        var recovery = SessionCheckpoints.Recover(pending.Held(context), pending.CheckpointIds(context), LiveSession.Current?.Id);
        foreach (var id in recovery.Discard)
        {
            pending.RemoveCheckpoint(context, id);
        }
        foreach (var id in recovery.Promote)
        {
            pending.Promote(context, id);
        }
        if (recovery.Promote.Count > 0)
        {
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.Recovered, recovery.Promote.Count));
        }
    }

    // One send of one session: true only on Constitution's SessionKept for it, which is when the caller deletes it.
    private static async Task<bool> TryAsync(Context context, BeatSession session)
    {
        var kept = await ConstitutionLink.Shared.HandBackAsync(context, session) is SessionKept answer && answer.Id == session.Id;
        lock (Gate)
        {
            if (kept)
            {
                Tries.Remove(session.Id);
            }
            else
            {
                var failures = Tries.TryGetValue(session.Id, out var before) ? before.Failures : 0;
                Tries[session.Id] = (failures + 1, DateTimeOffset.UtcNow);
            }
        }
        BeatLog.Info(BeatLogLines.Outcome(WatchIdentity.BeatSessionPath, kept ? BeatOutcome.Kept : BeatOutcome.Held));
        return kept;
    }

    private static bool Due(string id, HandBackCue cue, DateTimeOffset now)
    {
        lock (Gate)
        {
            return Tries.TryGetValue(id, out var tried)
                ? HandBackPace.Due(cue, tried.Failures, tried.Last, now)
                : HandBackPace.Due(cue, 0, null, now);
        }
    }

    private static void Forget(string id)
    {
        lock (Gate)
        {
            Tries.Remove(id);
        }
    }
}
