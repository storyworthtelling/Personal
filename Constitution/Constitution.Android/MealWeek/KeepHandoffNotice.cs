using Android.Content;
using Constitution.Domain.Groceries;
using Constitution.Domain.Meals.Screens;
using Constitution.Settings;
using Storyworthtelling.Diagnostics;
using Codex.Ui;

namespace Constitution.WeeklyMeals;

/// <summary>
/// The head's door to "This week’s groceries are ready" (D90, Phase 2, release 1). The decision is <see cref="KeepHandoff.State"/>; this reads the week the screens
/// show and the Sunday whose list last went to Keep (<see cref="MealWeekServices.KeepSentFile"/>, one line on this phone) and states it on the one board. It is
/// stated after every meal pass, whenever the Meals tab reads its week, and again when a list has gone. Local reads only; nothing here throws past it, since a
/// notice that could not be stated is a missed offer, never a failed pass, and the failure's type is logged.
/// </summary>
public static class KeepHandoffNotice
{
    /// <summary>Reads the week and states the hand-off; for the worker, which has no week in hand.</summary>
    public static void Refresh(Context context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            Refresh(context, MealWeekServices.Source(context).Read(DateTimeOffset.Now));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            HeadDiagnostics.Current?.Quiet(LogSources.Worker, "Keep hand-off not stated", e);
        }
    }

    /// <summary>States the hand-off for a week already read.</summary>
    public static void Refresh(Context context, MealWeekScreenRead read)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(read);
        var sent = SentWeek(context);
        ConnectionNoticeBoard.With(board => KeepHandoff.State(board, read, sent, DateTimeOffset.UtcNow));
    }

    /// <summary>The list for <paramref name="weekStart"/> went to Keep: remembers it and takes the offer away.</summary>
    public static void Sent(Context context, MealWeekScreenRead read, DateOnly weekStart)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            var path = MealWeekServices.KeepSentPathOf(context);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, KeepSentCodec.Encode(weekStart));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not remembered: the offer comes back for a week already sent, which is one tap too many, never a list lost.
            HeadDiagnostics.Current?.Quiet(LogSources.Worker, "Keep hand-off not remembered", e);
        }

        Refresh(context, read);
    }

    private static DateOnly? SentWeek(Context context)
    {
        try
        {
            var path = MealWeekServices.KeepSentPathOf(context);
            return File.Exists(path) ? KeepSentCodec.Decode(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            HeadDiagnostics.Current?.Quiet(LogSources.Worker, "Keep hand-off record unreadable", e);
            return null;
        }
    }
}
