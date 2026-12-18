using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Pulp.Domain.Core;
using Pulp.Domain.Ratings;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Health;

namespace Pulp.Infrastructure.Catalogue;

/// <summary>What a guess is asked about: the title alone, never who wants to watch it.</summary>
public sealed record RatingQuestion(string Name, int? Year, TitleKind Kind);

/// <summary>How a guess went, for the diagnostics line; only <see cref="Guessed"/> carries a rating.</summary>
public enum RatingGuessOutcome
{
    Guessed,
    NoIdea,
    NoKey,
    Rejected,
    Unavailable,
}

public sealed record RatingGuess(ContentRating Rating, RatingGuessOutcome Outcome);

/// <summary>The fallback when no published rating was found (D374).</summary>
public interface IRatingGuesser
{
    Task<RatingGuess> GuessAsync(RatingQuestion question, CancellationToken cancellationToken);
}

/// <summary>
/// Claude's guess at a title's US rating (D374), on the fast tier with the shared vault key read live.
/// It sends the title's name, year and kind and nothing about the household. The answer is read into
/// Pulp's two systems and marked a guess; anything else, and every failure, is unrated (which hides the
/// title from a child, D128), never a throw. Only a refused key is reported to credential health.
/// </summary>
public sealed class ClaudeRatingGuesser : IRatingGuesser
{
    /// <summary>The shared Claude key's credential id.</summary>
    public const string CredentialId = "claude";

    private const int MaxTokens = 60;

    private const string Instruction =
        "You give the official United States content rating of a released film or TV series. For a film, " +
        "use its MPA rating (G, PG, PG-13, R, NC-17). For a series, use its TV Parental Guidelines rating " +
        "(TV-Y, TV-Y7, TV-G, TV-PG, TV-14, TV-MA). If you do not know the title or are unsure of its rating, " +
        "answer with an empty string rather than guess wildly. Respond with ONLY a JSON object: {\"rating\":string}."; // not copy: a model instruction

    private readonly ClaudeMessagesClient claude;
    private readonly IOptions<VoiceOptions> optionsAccessor;

    public ClaudeRatingGuesser(HttpClient httpClient, IOptions<VoiceOptions> options, ICredentialHealthSink? healthSink = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        optionsAccessor = options;
        claude = new ClaudeMessagesClient(httpClient, () => options.Value.ApiKey?.Trim(), healthSink);
    }

    public async Task<RatingGuess> GuessAsync(RatingQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (string.IsNullOrWhiteSpace(optionsAccessor.Value.ApiKey))
        {
            return new RatingGuess(ContentRating.Unrated, RatingGuessOutcome.NoKey);
        }

        var user =
            $"TITLE: {question.Name}\n" +
            $"YEAR: {(question.Year is { } year ? year.ToString(CultureInfo.InvariantCulture) : "unknown")}\n" +
            $"KIND: {(question.Kind == TitleKind.Film ? "film" : "show")}"; // not copy: a model prompt

        ClaudeReply reply;
        try
        {
            reply = await claude.SendAsync(ClaudeRequest.Plain(optionsAccessor.Value.FastModel, MaxTokens, Instruction, user), cancellationToken);
        }
        catch (ClaudeRequestException exception) when (exception.Failure == ClaudeFailure.KeyRejected)
        {
            return new RatingGuess(ContentRating.Unrated, RatingGuessOutcome.Rejected);
        }
        catch (HttpRequestException)
        {
            return new RatingGuess(ContentRating.Unrated, RatingGuessOutcome.Unavailable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new RatingGuess(ContentRating.Unrated, RatingGuessOutcome.Unavailable);
        }
        catch (JsonException)
        {
            return new RatingGuess(ContentRating.Unrated, RatingGuessOutcome.NoIdea);
        }

        var rating = Read(reply.Text).AsGuess();
        return new RatingGuess(rating, rating.IsRated ? RatingGuessOutcome.Guessed : RatingGuessOutcome.NoIdea);
    }

    private static ContentRating Read(string text)
    {
        var start = text.IndexOf('{', StringComparison.Ordinal);
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return ContentRating.Unrated;
        }

        try
        {
            using var document = JsonDocument.Parse(text[start..(end + 1)]);
            return ContentRating.Parse(document.RootElement.Text("rating"));
        }
        catch (JsonException)
        {
            return ContentRating.Unrated;
        }
    }
}
