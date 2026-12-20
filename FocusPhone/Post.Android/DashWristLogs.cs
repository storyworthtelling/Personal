using Codex.Infrastructure.Wave;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Watch.Domain;
using Watch.Domain.Dash.Logs;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Post;

/// <summary>
/// Dash's lines from the wrist (Release 2, as Score takes Wave's): read on Dash's own log path, every line checked again
/// here (<see cref="WristLogIntake"/>), and what is kept written into Post's log under <see cref="LogSources.Dash"/>, so it
/// rides Post's outbox to the weekly loop. Never answered, so a batch that doesn't land is simply lost. It lives outside
/// Post's Dash folder because its lines are the wrist's, already held to DashLogLines there and checked again here.
/// </summary>
internal static class DashWristLogs
{
    public static void Write(byte[]? bytes)
    {
        var taken = WristLogIntake.Take(DashLogCodec.Decode(WatchIdentity.DashLogPath, bytes));
        if (taken.Refusal != ContractRefusal.None)
        {
            HeadLog.Warn(LogSources.Dash, WristLogIntake.RefusedFrom(LogSources.Dash, taken.Refusal));
            return;
        }
        foreach (var line in taken.Lines)
        {
            if (line.Level == WristLevel.Warn)
            {
                HeadLog.Warn(LogSources.Dash, WristLogIntake.Line(line));
            }
            else
            {
                HeadLog.Info(LogSources.Dash, WristLogIntake.Line(line));
            }
        }
        if (taken.DroppedOnWrist > 0 || taken.Refused > 0)
        {
            HeadLog.Warn(LogSources.Dash, WristLogIntake.LostFrom(LogSources.Dash, taken.DroppedOnWrist, taken.Refused));
        }
    }
}
