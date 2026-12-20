using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.Calendar;

/// <summary>
/// Claude's half of the month's picture, on the fast tier with the vault's shared key: the month's
/// entries in, a few plain subjects out. Every failure is no subjects, and the month is painted from
/// its season alone.
/// </summary>
public sealed class ClaudeMonthSubjects(HttpClient http, IOptions<AnthropicOptions> options, ICredentialHealthSink? health = null) : IMonthSubjectReader
{
    private readonly ClaudeMessagesClient claude = new(http, () => options.Value.ApiKey, health);

    public async Task<IReadOnlyList<string>> Read(DateOnly today, IReadOnlyList<string> titles, CancellationToken cancellationToken)
    {
        if (titles.Count == 0 || string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            return [];
        }

        try
        {
            var reply = await claude.SendAsync(
                ClaudeRequest.Plain(ClaudeModels.Fast, 300, MonthSubjects.Instruction, MonthSubjects.Ask(today, titles)), cancellationToken);
            return MonthSubjects.Parse(reply.Text);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            return [];
        }
    }
}

/// <summary>
/// Gemini's half: paints the prompt with the vault's shared Gemini key, sent in a header and never
/// the address, as Flyleaf's bookends are. A failure is no picture and a plain reason.
/// </summary>
public sealed class GeminiMonthPainter(HttpClient http, Func<string?> apiKey, ICredentialHealthSink? health = null) : IMonthPainter
{
    public const string Model = "gemini-3-pro-image";

    private const string Url = $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent";

    public async Task<MonthPainting> Paint(string prompt, CancellationToken cancellationToken)
    {
        var key = apiKey();
        if (string.IsNullOrWhiteSpace(key))
        {
            return MonthPainting.Refused("no Gemini key in the vault");
        }

        var payload = new JsonObject
        {
            ["contents"] = new JsonArray(new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = prompt }) }),
            ["generationConfig"] = new JsonObject
            {
                ["responseModalities"] = new JsonArray("IMAGE"),
                ["imageConfig"] = new JsonObject { ["aspectRatio"] = "3:2" },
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
                    return MonthPainting.Refused("Gemini refused the key");
                }

                return MonthPainting.Refused($"Gemini is busy ({status})");
            }

            health?.MarkOk(SharedCredentialIds.Gemini);
            return Picture(body) is { } picture ? MonthPainting.Of(picture) : MonthPainting.Refused("Gemini sent no picture");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            return MonthPainting.Refused(exception is TaskCanceledException ? "Gemini took too long" : "Gemini couldn’t be reached");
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
