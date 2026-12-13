namespace Folio.Domain.Cost;

/// <summary>What one model charges, in dollars per million tokens.</summary>
public sealed record ModelRate(decimal Input, decimal CacheWrite, decimal CacheRead, decimal Output);

/// <summary>
/// The published list prices of the models Folio calls, so a draft's spend line can say what the draft
/// cost. A five-minute cache write is a quarter more than fresh input; the batch tier is half of every
/// token and every picture. A model not listed here is counted and left unpriced rather than guessed.
/// Prices change: when a model or its price does, this table is the one place to change.
/// </summary>
public static class ModelPrices
{
    private static readonly Dictionary<string, ModelRate> Rates = new(StringComparer.OrdinalIgnoreCase)
    {
        ["claude-opus-5-5"] = new(4m, 5m, 0.2m, 20m),
        ["claude-sonnet-5-5"] = new(2m, 2.5m, 0.1m, 10m),
        ["claude-haiku-5-5"] = new(0.1m, 0.125m, 0.01m, 0.5m),
    };

    /// <summary>One picture from the Gemini image model at its standard rate.</summary>
    public const decimal Picture = 0.039m;

    /// <summary>One jacket from the jacket model (gemini-3-pro-image), which can letter a title.</summary>
    public const decimal JacketPicture = 0.134m;

    public const decimal BatchShare = 0.5m;

    /// <summary>What a draft is meant to cost at most (the owner's aim for Folio, Phase 2).</summary>
    public const decimal DraftAim = 2m;

    public static ModelRate? For(string model) => Rates.GetValueOrDefault(model);
}
