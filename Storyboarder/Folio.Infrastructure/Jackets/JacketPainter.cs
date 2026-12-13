using Folio.Domain.External;
using Folio.Domain.Jackets;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Jackets;

/// <summary>A painted jacket, whether its title is lettered on it, and how many pictures it took.</summary>
public sealed record PaintedJacket(byte[] Image, bool Lettered, int Pictures);

/// <summary>
/// Paints a book's jacket the way its genre dresses its jackets, with the title lettered on it (owner's
/// ruling, Phase 2, release 1, from the approved mock-up): Claude writes the brief from the book's frame,
/// the jacket model paints and letters it, and Claude reads the lettering back. A misspelt jacket is
/// thrown away and painted again; after <see cref="JacketLettering.Tries"/> misses the jacket is painted
/// wordless and the shelf, the desk and the report set the title themselves. A refusal or a failed call
/// is the caller's, as it always was.
/// </summary>
public sealed class JacketPainter(IClaudeAnalysisClient claude, IGeminiImageClient gemini, ILogger? logger = null)
{
    public async Task<PaintedJacket> PaintAsync(
        string title, string genre, string logline, string synopsis, CancellationToken cancellationToken)
    {
        var brief = JacketBrief.OrPlain(
            await claude.WriteJacketBrief(title, genre, logline, synopsis, cancellationToken), genre, logline);

        for (var attempt = 1; attempt <= JacketLettering.Tries; attempt++)
        {
            var jacket = await gemini.GenerateJacket(title, brief, lettered: true, cancellationToken);
            var lettering = await claude.ReadJacketLettering(jacket, cancellationToken);
            if (JacketLettering.Reads(title, lettering))
            {
                logger?.LogInformation("JACKET lettered on try {Attempt}", attempt);
                return new PaintedJacket(jacket, Lettered: true, Pictures: attempt);
            }
            // Never the title or what was read: only that it missed.
            logger?.LogWarning("JACKET lettering misread on try {Attempt}", attempt);
        }

        var wordless = await gemini.GenerateJacket(title, brief, lettered: false, cancellationToken);
        logger?.LogWarning("JACKET painted wordless after {Tries} misread letterings", JacketLettering.Tries);
        return new PaintedJacket(wordless, Lettered: false, Pictures: JacketLettering.Tries + 1);
    }
}
