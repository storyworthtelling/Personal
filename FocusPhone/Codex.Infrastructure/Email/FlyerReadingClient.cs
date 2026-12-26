using Codex.Domain.Post;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Codex.Infrastructure.Email;

/// <summary>
/// Reads a photographed flyer for the occasions it announces, with the same event shape the mail reading uses so one pipeline
/// writes them. The photo goes to Claude as it is given (already shrunk on the phone); nothing is kept by the model.
/// A failed call answers <see cref="FlyerReading.Failed"/>, never an exception: the photo stays queued and is read again next sync.
/// </summary>
public sealed class FlyerReadingClient
{
    private const int MaxTokens = 1500;

    internal const string Instruction =
        "You read one photographed flyer, poster or notice for a family's calendar and list every dated occasion it announces. " +
        "Reply with ONLY a JSON object: {\"events\":[{\"title\":string,\"startsOn\":\"YYYY-MM-DD\",\"startsAt\":\"HH:MM\",\"endsAt\":\"HH:MM\"," +
        "\"endsOn\":\"YYYY-MM-DD\",\"location\":string,\"who\":string,\"repeat\":{\"every\":\"week\"|\"day\",\"days\":[\"MO\",\"TU\",\"WE\",\"TH\",\"FR\",\"SA\",\"SU\"]," +
        "\"until\":\"YYYY-MM-DD\",\"count\":number}," +
        "\"asks\":[{\"do\":string,\"by\":\"YYYY-MM-DD\"}],\"school\":boolean," +
        "\"confidence\":\"high\"|\"medium\"|\"low\"}],\"unclear\":string|null}. " +
        "Give every date as an absolute date; a date with no year is the next one on or after the photo's own date, which is given. " +
        "Omit startsAt for an all-day occasion, and omit endsAt, endsOn, location and who when the flyer does not say. " +
        "who is the person, class, school or team the flyer names. Use repeat only for a series the flyer states. " +
        "asks is what the flyer says a parent must do before the occasion for a child's school, class, team or club: a form or slip to sign and return, " +
        "money to send, something particular to bring or wear. Each do is a short task in plain words that stands on its own ('Sign the museum trip slip', " +
        "'Find a white shirt for the concert'), with no date in it, and by is the day it is due back only if the flyer says one. " +
        "A slip or a thing to bring belongs in the asks of the occasion it is for, not in an event of its own. Leave asks out when nothing is asked: " +
        "coming along, being on time and saying whether you are coming are not asks. school is true only when a school or daycare holds the occasion. " +
        "confidence is high only when the date and the time are both plainly legible. Never guess a date you cannot read. " +
        "If an occasion is announced but its date cannot be read or is missing, leave it out of events and describe it in unclear " +
        "in a few words (what it is and what is missing); otherwise unclear is null. If the photo is not a flyer, events is empty and unclear is null. No prose outside the JSON.";

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;
    private readonly Action<string>? log;

    public FlyerReadingClient(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
    {
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey, health);
        optionsAccessor = options;
        this.log = log;
    }

    public bool HasKey => claude.HasKey;

    /// <param name="photoBase64">The photo as base64 of a JPEG.</param>
    public async Task<FlyerReading> ReadAsync(
        string photoBase64, DateOnly takenOn, string? zoneName, CancellationToken cancellation = default)
    {
        var options = optionsAccessor.Value;
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return FlyerReading.Failed;
        }

        try
        {
            var context = $"Photo date: {takenOn:yyyy-MM-dd (dddd)}\n{(string.IsNullOrWhiteSpace(zoneName) ? "Time zone: local" : $"Time zone: {zoneName}")}";
            var request = new ClaudeRequest(
                options.Model, MaxTokens, [ClaudeBlock.Text(Instruction)],
                [ClaudeBlock.Image("image/jpeg", photoBase64), ClaudeBlock.Text(context)]);
            var reply = await claude.SendAsync(request, cancellation);
            return FlyerReading.Parse(reply.Text, takenOn);
        }
        catch (Exception e)
        {
            log?.Invoke(ClaudeCallLine.Failed("flyer-reading", e));
            return FlyerReading.Failed;
        }
    }
}
