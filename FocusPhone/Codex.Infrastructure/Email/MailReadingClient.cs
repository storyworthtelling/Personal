using Storyworthtelling.Voice.Health;
using Storyworthtelling.Voice.Claude;
using System.Text;
using System.Text.Json;
using Codex.Domain.Post;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;

namespace Codex.Infrastructure.Email;

/// <summary>
/// Asks Claude what a message is, and whether it proposes a date. One call for both,
/// because detection costs nothing extra once the message is being read and two calls for
/// one message would be two bills.
///
/// It is only asked about mail the rules could not place, which keeps most of the owner's
/// correspondence off the network entirely. The whole message goes when it does go — that
/// was the owner's explicit choice, on their own shared key.
///
/// <b>Every failure is silent.</b> No key, a rejected key, a timeout, a garbled reply: all
/// of them return "no idea" rather than throwing, because this runs inside the sync and a
/// sync that dies on a classification stops mail arriving at all. Rules-only is a working
/// Post; no mail is not.
/// </summary>
public sealed class MailReadingClient
{
    private const int MaxTokens = 1500;

    // Bodies are truncated hard. The kind of a message and any date in it are decided in
    // the first screenful; the rest is signature, quoted history and legal boilerplate,
    // which costs tokens and adds nothing.
    private const int MaxBodyChars = 4_000;

    internal const string Instruction =
        "You sort one email or text message for a personal inbox and list every dated occasion it proposes. " +
        "Reply with ONLY a JSON object: {\"kind\":string,\"events\":[{\"title\":string,\"startsOn\":\"YYYY-MM-DD\"," +
        "\"startsAt\":\"HH:MM\",\"endsAt\":\"HH:MM\",\"endsOn\":\"YYYY-MM-DD\",\"location\":string,\"who\":string," +
        "\"repeat\":{\"every\":\"week\"|\"day\",\"days\":[\"MO\",\"TU\",\"WE\",\"TH\",\"FR\",\"SA\",\"SU\"],\"until\":\"YYYY-MM-DD\",\"count\":number}," +
        "\"asks\":[{\"do\":string,\"by\":\"YYYY-MM-DD\"}],\"school\":boolean," +
        "\"confidence\":\"high\"|\"medium\"|\"low\"}]}. " +
        "kind is exactly one of: human, marketing, newsletter, bill, transactional. " +
        "human = written by a person to this person, including a person writing on behalf of a business. " +
        "marketing = promotional. newsletter = a subscribed periodical. bill = a statement, invoice or " +
        "payment request. transactional = a receipt, confirmation, code or notification. " +
        "List an event ONLY if the message proposes a specific dated occasion the recipient would attend or must act on " +
        "(a class, game, practice, service, performance, meeting, deadline); use an empty list otherwise, and never invent a date. " +
        "Give every date as an absolute date, working out words like 'next Tuesday' from the message's own date, which is given. " +
        "Omit startsAt for an all-day occasion, and omit endsAt, endsOn, location and who when the message does not say. " +
        "Use repeat only when the message states a series (weekly practice), with the weekdays it names, and give until or count only if it does. " +
        "who is the person or team the message says it concerns, in the message's own words. " +
        "asks is what the message says a parent must do before the occasion for a child's school, class, team or club: a form or slip to sign and return, " +
        "money to send, something particular to bring or wear. Each do is a short task in plain words that stands on its own ('Sign the museum trip slip', " +
        "'Find a white shirt for the concert'), with no date in it, and by is the day it is due back only if the message says one. " +
        "A slip or a thing to bring belongs in the asks of the occasion it is for, not in an event of its own. Leave asks out when nothing is asked: " +
        "coming along, being on time and saying whether you are coming are not asks. school is true only when a school or daycare sent the message. " +
        "confidence is high only when the date and the time are both stated outright. No prose outside the JSON.";

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;
    private readonly Action<string>? log;

    /// <param name="log">One line per failed call (audit 08 §23): the call, the failure kind, status and request id.</param>
    public MailReadingClient(
        HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? health = null, Action<string>? log = null)
    {
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey, health);
        optionsAccessor = options;
        this.log = log;
    }

    /// <param name="sentOn">The day the message arrived, which relative dates are worked out from (the day it is read, if not given).</param>
    /// <param name="zoneName">The household's time zone, said so a time without one is read as local.</param>
    public async Task<MailReading> ReadAsync(
        string from, string? subject, string? body, CancellationToken cancellation = default,
        DateOnly? sentOn = null, string? zoneName = null)
    {
        var options = optionsAccessor.Value;
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return MailReading.Nothing; // rules only, silently
        }

        try
        {
            var prompt = new StringBuilder()
                .AppendLine($"Message date: {(sentOn ?? DateOnly.FromDateTime(DateTime.Now)):yyyy-MM-dd (dddd)}")
                .AppendLine(string.IsNullOrWhiteSpace(zoneName) ? "Time zone: local" : $"Time zone: {zoneName}")
                .AppendLine($"From: {from}")
                .AppendLine($"Subject: {subject}")
                .AppendLine()
                .Append(Truncate(body))
                .ToString();

            var reply = await claude.SendAsync(
                ClaudeRequest.Plain(options.FastModel, MaxTokens, Instruction, prompt), cancellation);
            var text = reply.Text;

            return MailReading.Parse(text, sentOn);
        }
        catch (Exception e)
        {
            // Deliberately broad. Anything at all going wrong here means "no idea", never
            // a failed sync — mail arriving matters more than mail being sorted. It is said, though.
            log?.Invoke(ClaudeCallLine.Failed("mail-reading", e));
            return MailReading.Failed;
        }
    }

    private static string Truncate(string? body)
    {
        if (string.IsNullOrEmpty(body))
        {
            return string.Empty;
        }
        return body.Length <= MaxBodyChars ? body : body[..MaxBodyChars];
    }
}
