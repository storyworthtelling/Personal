using System.Text.Json;
using System.Text.RegularExpressions;

namespace Index.Domain.External;

/// <summary>
/// How a Hosted Link session went, read from /link/token/get in Plaid's own codes and words only: how many sessions,
/// whether the latest finished, its exit status and error code, the events it went through and the last view it
/// showed. Never a name, id, message or address, so the line can go in the uploaded log. Log loop, week of
/// 2026-12-20: a bank connection that never finished left nothing to say where it stopped.
/// </summary>
public sealed partial record PlaidLinkProgress(
    int Sessions, bool Finished, string? ExitStatus, string? ErrorType, string? ErrorCode,
    IReadOnlyList<string> Events, string? LastView)
{
    public static readonly PlaidLinkProgress None = new(0, false, null, null, null, [], null);

    private const int MaxEvents = 20;

    public static PlaidLinkProgress Read(JsonElement root)
    {
        if (!root.TryGetProperty("link_sessions", out var sessions) || sessions.ValueKind != JsonValueKind.Array ||
            sessions.GetArrayLength() == 0)
        {
            return None;
        }

        var latest = sessions[sessions.GetArrayLength() - 1];
        var finished = Text(latest, "finished_at") is not null;
        var exit = latest.TryGetProperty("on_exit", out var onExit) && onExit.ValueKind == JsonValueKind.Object ? onExit
            : latest.TryGetProperty("exit", out var plainExit) && plainExit.ValueKind == JsonValueKind.Object ? plainExit
            : (JsonElement?)null;

        string? status = null, errorType = null, errorCode = null;
        if (exit is { } ended)
        {
            finished = true;
            if (ended.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
                status = Code(Text(metadata, "status"));
            if (ended.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
            {
                errorType = Code(Text(error, "error_type"));
                errorCode = Code(Text(error, "error_code"));
            }
        }

        var events = new List<string>();
        string? lastView = null;
        if (latest.TryGetProperty("events", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (events.Count < MaxEvents)
                    events.Add(Code(Text(item, "event_name")) ?? "?");
                if (item.TryGetProperty("event_metadata", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                    Code(Text(meta, "view_name")) is { } view)
                {
                    lastView = view;
                }
            }
        }

        return new PlaidLinkProgress(sessions.GetArrayLength(), finished, status, errorType, errorCode, events, lastView);
    }

    public string Line()
    {
        if (Sessions == 0)
            return "no session yet";

        var parts = new List<string>
        {
            Sessions == 1 ? "1 session" : $"{Sessions} sessions",
            Finished ? "latest finished" : "latest not finished",
        };
        if (ExitStatus is not null)
            parts.Add($"exit status {ExitStatus}");
        if (ErrorType is not null || ErrorCode is not null)
            parts.Add($"error {string.Join(' ', new[] { ErrorType, ErrorCode }.Where(c => c is not null))}");
        if (Events.Count > 0)
            parts.Add($"events {string.Join(", ", Events)}");
        if (LastView is not null)
            parts.Add($"last view {LastView}");
        return string.Join("; ", parts);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // Plaid's codes and statuses are words of letters and underscores; anything else may be a name and is left out.
    private static string? Code(string? value) =>
        value is not null && CodeShape().IsMatch(value) ? value : null;

    [GeneratedRegex("^[A-Za-z_]{1,64}$")]
    private static partial Regex CodeShape();
}
