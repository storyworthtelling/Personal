using Constitution.Domain.Notices;
using Constitution.Settings;
using Constitution.Infrastructure.Workouts;

namespace Constitution.Waiting;

/// <summary>
/// The dog-ear side of a weekly run (the workout week, the meal pass). A run that stops on a fault raises one Problem notice under its own cause, and
/// the next run that finishes clears it. A busy gate is not a fault: another run holds the calendars, and the next one tries again.
/// </summary>
internal static class RunFailures
{
    public static void Failed(Exception failure, string cause)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure is RunGateBusyException)
        {
            return;
        }

        ConnectionNoticeBoard.With(board => board.Raise(NoticeKind.RunFailed, cause, DateTimeOffset.UtcNow));
    }

    public static void Finished(string cause) => ConnectionNoticeBoard.With(board => board.Resolve(cause));
}
