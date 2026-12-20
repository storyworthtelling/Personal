using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Storyworthtelling.Diagnostics;

namespace Storyworthtelling.Remarkable;

/// <summary>
/// What the reMarkable cloud actually said when it refused a call, for the log (the owner's request: "log the actual
/// replies"). The routes have never been confirmed against the live cloud, so a refusal carries what a fix needs: the
/// method, the route with every id and hash left out, the status and the server's own reason, the reply's header names
/// (with the values of the diagnostic ones), and the body cut at <see cref="MaxBody"/> characters. Anything shaped like a
/// hash, a token or an email address is redacted, and nothing of the request but its method and route is read, so its
/// Authorization header, the device token and a document's title can never reach a line.
/// </summary>
public static partial class RemarkableReply
{
    /// <summary>How much of a reply's body is kept, after redaction.</summary>
    public const int MaxBody = 500;

    private const int MaxRead = 16 * 1024;
    private const int MaxHeaderValue = 120;

    // Words in a header's name that mean its value is, or may be, a credential: its name is said, its value never.
    private static readonly string[] Secretive = ["auth", "token", "cookie", "key", "secret", "session", "signature", "credential", "password"];

    /// <summary>A route with every id and hash left out: <c>/sync/v3/files/{hash}</c>, <c>/doc/v2/files/{id}</c>.</summary>
    public static string Route(string path)
    {
        var parts = path.Split('/');
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            if (part.Length == 0)
            {
                continue;
            }

            if (part.Length >= 32 && part.All(char.IsAsciiHexDigit))
            {
                parts[index] = "{hash}";
            }
            else if (Guid.TryParse(part, out _) || (index > 0 && parts[index - 1] == "files"))
            {
                parts[index] = "{id}";
            }
        }

        return string.Join('/', parts);
    }

    /// <summary>
    /// Text with anything that could identify the owner or open their account replaced: tokens, bearer credentials,
    /// email addresses, ids and hashes. Line breaks become spaces, and the marks that split a recorded error
    /// (<see cref="PlainError.LogOnlyMark"/>, the chain's arrow) are taken out so the reply cannot be read as a cause.
    /// </summary>
    public static string Redact(string text)
    {
        var redacted = Jwt().Replace(text, "{token}");
        redacted = Bearer().Replace(redacted, "Bearer {token}");
        redacted = Email().Replace(redacted, "{email}");
        redacted = Uuid().Replace(redacted, "{id}");
        redacted = LongHex().Replace(redacted, "{hash}");
        redacted = redacted.Replace(PlainError.LogOnlyMark.Trim(), "|").Replace("←", "<-");
        return Spaces().Replace(redacted, " ").Trim();
    }

    /// <summary>
    /// One refused call: <c>HTTP 400 Bad Request [GET /sync/v3/files/{hash}] headers{content-type: text/plain, date}
    /// body "…"</c>. <paramref name="body"/> is the reply's body as read (null when it could not be); each of
    /// <paramref name="secrets"/> (the device token, which need not look like a token) is taken out before anything else.
    /// </summary>
    public static string Describe(HttpResponseMessage response, string? body, params string[] secrets)
    {
        var status = (int)response.StatusCode;
        var reason = Redact(Scrub(response.ReasonPhrase ?? Reason(response.StatusCode), secrets));
        return $"HTTP {status} {reason} [{Call(response)}] headers{{{Headers(response, secrets)}}} body {Body(body is null ? null : Scrub(body, secrets))}";
    }

    /// <summary>Reads the body (best effort, never past a cap) and describes the reply.</summary>
    public static async Task<string> ReadAsync(HttpResponseMessage response, CancellationToken cancellation = default, params string[] secrets)
    {
        string? body;
        try
        {
            body = await ReadCapped(response, cancellation);
        }
        catch (Exception unread) when (unread is not OperationCanceledException)
        {
            // A reply that cannot be read still has its status, route and headers; its body is simply "unreadable".
            body = null;
        }

        return Describe(response, body, secrets);
    }

    /// <summary>
    /// The exception a refused call throws: the status first (what callers act on and what <see cref="PlainError"/>
    /// reads), then the reply, which only the log sees.
    /// </summary>
    public static HttpRequestException Refused(string head, HttpResponseMessage response, string reply) =>
        new($"{head}: {(int)response.StatusCode} ({response.StatusCode}){PlainError.LogOnlyMark}reply {reply}", null, response.StatusCode);

    private static async Task<string> ReadCapped(HttpResponseMessage response, CancellationToken cancellation)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        var buffer = new byte[MaxRead];
        var filled = 0;
        int read;
        while (filled < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(filled), cancellation)) > 0)
        {
            filled += read;
        }

        return Encoding.UTF8.GetString(buffer, 0, filled);
    }

    private static string Call(HttpResponseMessage response)
    {
        var request = response.RequestMessage;
        var call = request?.RequestUri is null ? "unknown call" : $"{request.Method.Method} {Route(request.RequestUri.AbsolutePath)}";
        var allow = response.Content.Headers.Allow;
        return allow.Count > 0
            ? $"{call}; allows {string.Join(", ", allow.Select(method => new string(method.Where(char.IsAsciiLetter).ToArray())))}"
            : call;
    }

    private static string Headers(HttpResponseMessage response, string[] secrets)
    {
        var headers = response.Headers.Concat(response.Content.Headers)
            .Select(header => (Name: header.Key.ToLowerInvariant(), header.Value))
            .Where(header => header.Name != "allow")
            .Select(header => IsSafe(header.Name) ? $"{header.Name}: {Cap(Redact(Scrub(string.Join(", ", header.Value), secrets)), MaxHeaderValue)}" : header.Name);
        return string.Join(", ", headers);
    }

    private static bool IsSafe(string name) =>
        (name is "content-type" or "content-length" || name.StartsWith("rm-", StringComparison.Ordinal) || name.StartsWith("x-", StringComparison.Ordinal))
        && !Secretive.Any(word => name.Contains(word, StringComparison.Ordinal));

    private static string Body(string? body)
    {
        if (body is null)
        {
            return "unreadable";
        }

        var redacted = Redact(body);
        return redacted.Length == 0 ? "empty" : $"\"{Cap(redacted, MaxBody)}\"";
    }

    private static string Scrub(string text, string[] secrets) =>
        secrets.Where(secret => !string.IsNullOrWhiteSpace(secret)).Aggregate(text, (scrubbed, secret) => scrubbed.Replace(secret, "{secret}", StringComparison.Ordinal));

    private static string Cap(string text, int length) => text.Length <= length ? text : string.Concat(text.AsSpan(0, length), "…");

    // "MethodNotAllowed" → "Method Not Allowed", for a reply that came without a reason phrase.
    private static string Reason(HttpStatusCode status) => CapitalWords().Replace(status.ToString(), " $1");

    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]{4,}\.[A-Za-z0-9_-]{4,}\.[A-Za-z0-9_-]*")]
    private static partial Regex Jwt();

    [GeneratedRegex(@"(?i)bearer\s+[A-Za-z0-9._~+/=-]+")]
    private static partial Regex Bearer();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Uuid();

    [GeneratedRegex(@"[0-9a-fA-F]{32,}")]
    private static partial Regex LongHex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"(?<=[a-z])([A-Z])")]
    private static partial Regex CapitalWords();
}
