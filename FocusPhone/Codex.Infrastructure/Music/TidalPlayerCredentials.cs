using System.Text;
using System.Text.Json;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>
/// What Score hands TIDAL's player when it asks for credentials. The player streams a whole track only for
/// credentials at the user's level, which it judges by the user id they carry, so the id is found wherever it is:
/// the token reply, the one kept at sign-in, else the access token's own <c>uid</c> claim.
/// </summary>
public static class TidalPlayerCredentials
{
    /// <summary>The scopes sign-in asked for, which the portal granted with the token.</summary>
    public static IReadOnlyList<string> Scopes { get; } =
        TidalSignIn.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public static string? UserId(TidalTokenPollResult poll, string? storedUserId)
    {
        if (!string.IsNullOrWhiteSpace(poll.UserId))
        {
            return poll.UserId;
        }

        if (!string.IsNullOrWhiteSpace(storedUserId))
        {
            return storedUserId;
        }

        return FromToken(poll.AccessToken);
    }

    /// <summary>
    /// A fresh token only once TIDAL refused the one it had (it then says why in a sub-status); otherwise the kept
    /// token serves, since the player asks before every track.
    /// </summary>
    public static bool Fresh(string? apiErrorSubStatus) => !string.IsNullOrEmpty(apiErrorSubStatus);

    // The level only: a user id is the account's, so it never reaches the log.
    public static string Line(string? userId) =>
        string.IsNullOrWhiteSpace(userId)
            ? "TIDAL CREDENTIALS client level: no user id" // not copy: a log line
            : "TIDAL CREDENTIALS user level"; // not copy: a log line

    private static string? FromToken(string? accessToken)
    {
        var parts = accessToken?.Split('.');
        if (parts is not { Length: 3 })
        {
            return null;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
            using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            if (!json.RootElement.TryGetProperty("uid", out var uid))
            {
                return null;
            }

            return uid.ValueKind switch
            {
                JsonValueKind.Number => uid.GetRawText(),
                JsonValueKind.String when !string.IsNullOrWhiteSpace(uid.GetString()) => uid.GetString(),
                _ => null,
            };
        }
        catch (Exception failure) when (failure is FormatException or JsonException or ArgumentException)
        {
            // Not a token this can read: no user id rather than a guess.
            return null;
        }
    }
}
