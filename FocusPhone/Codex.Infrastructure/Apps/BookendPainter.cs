using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Codex.Domain.Apps;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Apps;

/// <summary>
/// Paints a shelf's bookend with Gemini from the owner's approved prompt (<see cref="BookendPaintPrompt"/>),
/// with the shared Gemini key from the vault read live and sent in a header, never the address. Any
/// failure is a null painting and one line naming the outcome (never the shelf or the key), so the shelf
/// keeps its drawn glyph.
/// </summary>
public sealed class BookendPaintClient(
    HttpClient http, Func<string?> apiKey, ICredentialHealthSink? health = null, Action<string>? log = null)
{
    public const string Model = "gemini-3-pro-image";

    private const string Url = $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent";

    public async Task<byte[]?> PaintAsync(string shelfName, CancellationToken cancellationToken)
    {
        var key = apiKey();
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var payload = new JsonObject
        {
            ["contents"] = new JsonArray(new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = BookendPaintPrompt.For(shelfName) }),
            }),
            ["generationConfig"] = new JsonObject
            {
                ["responseModalities"] = new JsonArray("IMAGE"),
                ["imageConfig"] = new JsonObject { ["aspectRatio"] = "2:3" },
            },
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("x-goog-api-key", key);
            using var response = await http.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                if (AuthFailure.IsHttpCredentialRejection(status, body))
                {
                    health?.MarkFailing(SharedCredentialIds.Gemini, $"{status} {response.StatusCode}");
                }
                log?.Invoke($"BOOKEND paint refused: {status}");
                return null;
            }

            health?.MarkOk(SharedCredentialIds.Gemini);
            var picture = Picture(body);
            if (picture is null)
            {
                log?.Invoke("BOOKEND paint returned no picture");
            }
            return picture;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            log?.Invoke($"BOOKEND paint failed: {e.GetType().Name}");
            return null;
        }
    }

    private static byte[]? Picture(string body)
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("candidates", out var candidates) || candidates.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        foreach (var candidate in candidates.EnumerateArray())
        {
            if (!candidate.TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts))
            {
                continue;
            }
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("inlineData", out var inline) && inline.TryGetProperty("data", out var data))
                {
                    return Convert.FromBase64String(data.GetString() ?? string.Empty);
                }
            }
        }
        return null;
    }
}

/// <summary>
/// Claude's look at a painted bookend (<see cref="BookendVerdict"/>): shown the picture, asked only about
/// the bookend as a whole. A call that can't be made, or a reply that can't be read, fails the painting,
/// so nothing unchecked goes on the shelf.
/// </summary>
public sealed class BookendFrameJudge(
    HttpClient http, Func<string?> apiKey, string model, ICredentialHealthSink? health = null, Action<string>? log = null)
{
    private readonly ClaudeMessagesClient claude = new(http, apiKey, health);

    public async Task<BookendVerdict> JudgeAsync(byte[] png, CancellationToken cancellationToken)
    {
        if (!claude.HasKey)
        {
            return BookendVerdict.Read(null);
        }
        try
        {
            var reply = await claude.SendAsync(
                new ClaudeRequest(model, 200, [ClaudeBlock.Text(BookendVerdict.Instruction)],
                    [ClaudeBlock.Image("image/png", Convert.ToBase64String(png)), ClaudeBlock.Text("Check this bookend.")]),
                cancellationToken);
            return BookendVerdict.Read(reply.Text);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log?.Invoke(ClaudeCallLine.Failed("bookend-check", e));
            return BookendVerdict.Read(null);
        }
    }
}
