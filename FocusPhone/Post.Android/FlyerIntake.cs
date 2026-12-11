using Android.Content;
using Codex.Domain.Post;
using Codex.Infrastructure.Email;

namespace Post;

/// <summary>
/// Flyer photos shared to Post, read at the next sync and put through the same event pipeline as mail. A photo that cannot be read, or
/// whose date is missing, becomes an ask the owner answers by typing (<see cref="AnswerAsync"/>); nothing is sent to anyone and
/// nothing shows outside Post. The log lines are counts only: a flyer's words never reach the log.
/// </summary>
internal static class FlyerIntake
{
    public static FlyerQueueFile Files(Context context) =>
        new(Path.Combine(context.FilesDir!.AbsolutePath, "flyers"));

    /// <summary>What is waiting on the owner, read from the phone with no network.</summary>
    public static IReadOnlyList<QueuedFlyer> Asks(Context context)
    {
        try
        {
            return Files(context).Load()?.Asks.ToList() ?? [];
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Flyers", "Could not read the flyers that are waiting", e);
            return [];
        }
    }

    public static async Task RunAsync(Context context, FlyerReadingClient? reader, PostEvents? events, DateTimeOffset now)
    {
        try
        {
            var files = Files(context);
            var queue = files.Load();
            if (queue is null)
            {
                PostDiagnostics.LogWarning("Flyers", "The flyer list won’t read, so flyers wait until it does");
                return;
            }

            var pruned = queue.Prune(now, out var gone);
            foreach (var id in gone)
            {
                files.DeletePhoto(id);
            }

            queue = pruned;
            if (reader is null || events is null)
            {
                if (gone.Count > 0)
                {
                    files.Save(queue);
                }

                return;
            }

            int placed = 0, asked = 0, failed = 0;
            foreach (var flyer in queue.Unread.ToList())
            {
                var photo = files.PhotoPath(flyer.Id);
                if (!File.Exists(photo))
                {
                    queue = queue.Done(flyer.Id);
                    continue;
                }

                var reading = await reader.ReadAsync(
                    Convert.ToBase64String(File.ReadAllBytes(photo)),
                    DateOnly.FromDateTime(flyer.Received.ToLocalTime().DateTime), events.ZoneName);
                if (reading.CallFailed)
                {
                    queue = queue.Failed(flyer.Id);
                    failed++;
                    files.Save(queue);
                    break; // a refused key or an empty balance refuses every photo the same way
                }

                var result = reading.Events.Count > 0 ? await events.ApplyFlyerAsync("flyer:" + flyer.Id, reading.Events) : EventsPlaced.Settled;
                if (result == EventsPlaced.No)
                {
                    queue = queue.Failed(flyer.Id);
                    failed++;
                }
                else if (reading.Unclear is { } note)
                {
                    queue = queue.Unclear(flyer.Id, note);
                    asked++;
                }
                else
                {
                    queue = queue.Done(flyer.Id);
                    files.DeletePhoto(flyer.Id);
                    placed++;
                }

                files.Save(queue);
            }

            files.Save(queue);
            if (placed + asked + failed > 0)
            {
                PostDiagnostics.LogInfo("Flyers", $"FLYERS read: {placed} settled, {asked} waiting on a date, {failed} to try again");
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Flyers", "Could not read the shared flyers", e);
        }
    }

    /// <summary>The owner types what a flyer's note could not say. Returns null when it was taken, or a sentence saying why not.</summary>
    public static async Task<string?> AnswerAsync(Context context, string id, string typed)
    {
        var text = typed.Trim();
        if (text.Length == 0)
        {
            return "Type the date and place first, or throw the flyer away.";
        }

        try
        {
            var files = Files(context);
            var queue = files.Load();
            var flyer = queue?.Flyers.FirstOrDefault(candidate => candidate.Id == id);
            if (queue is null || flyer is null)
            {
                return null; // already dealt with
            }

            var (reader, _) = await PostSync.ReadingClientsAsync();
            var events = await PostEvents.OpenAsync(context);
            if (reader is null || events is null)
            {
                return "Post can’t reach the calendar or the reader right now. Try again in a moment.";
            }

            var note = flyer.Note ?? "a flyer";
            var reading = await reader.ReadAsync(
                "flyer", note, FlyerReading.AnswerText(note, text), default,
                DateOnly.FromDateTime(DateTime.Now), events.ZoneName);
            if (reading.Events.Count == 0)
            {
                return reading.CallFailed
                    ? "Post couldn’t read that just now. Try again in a moment."
                    : "Post couldn’t find a date in that. Add the day and the time.";
            }

            if (await events.ApplyFlyerAsync($"flyer:{id}:answer", reading.Events) == EventsPlaced.No)
            {
                return "Post couldn’t put that on a calendar. The flyer is kept; try again later.";
            }

            files.Save(queue.Done(id));
            files.DeletePhoto(id);
            return null;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Flyers", "Could not take what was typed for a flyer", e);
            return "That didn’t go through. The flyer is kept; try again later.";
        }
    }

    public static void Discard(Context context, string id)
    {
        try
        {
            var files = Files(context);
            if (files.Load() is { } queue)
            {
                files.Save(queue.Done(id));
                files.DeletePhoto(id);
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Flyers", "Could not throw a flyer away", e);
        }
    }
}
