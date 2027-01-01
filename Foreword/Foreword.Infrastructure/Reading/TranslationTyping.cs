using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// Has the owner's translation read into text, each verse once and again only when more is written on it. Words the owner
/// typed are never written over by a reading that began before them. Its log lines are counts only.
/// </summary>
public sealed class TranslationTyping(ITranslations translations, ITranslationReader reader, ILogger<TranslationTyping> logger)
{
    internal const int AtATime = 8;

    // The morning and the phone's screen would otherwise pay for the same verses twice.
    private readonly SemaphoreSlim gate = new(1, 1);

    public bool IsReady => reader.IsReady;

    /// <summary>How many verses of the book were read. Throws when a call or Drive fails; what was read by then is kept.</summary>
    public async Task<int> ReadAsync(int book, CancellationToken cancellationToken)
    {
        if (!reader.IsReady)
        {
            return 0;
        }

        await gate.WaitAsync(cancellationToken);
        try
        {
            var done = 0;
            var left = (await translations.LoadAsync(book, cancellationToken)).Verses.Where(verse => !verse.IsRead).ToList();
            foreach (var some in left.Chunk(AtATime))
            {
                var read = await reader.ReadAsync([.. some.Select(verse => new HandwrittenVerse(
                    PenPlaces.Verse(book, verse.Chapter, verse.Verse), TranslationPictures.Of(verse), verse.Typed is { ByHand: true } typed ? typed.Words : null))], cancellationToken);
                var made = some.Index().Where(each => read.ContainsKey(each.Index)).ToDictionary(each => (each.Item.Chapter, each.Item.Verse), each => (From: each.Item, To: read[each.Index]));
                await translations.ChangeAsync(book, verse => made.TryGetValue((verse.Chapter, verse.Verse), out var words) && Same(verse.Typed, words.From.Typed)
                    ? verse with { Typed = new TypedVerse(words.To.Words, words.To.Unsure, words.From.Strokes.Count(), words.From.Typed is { ByHand: true }) }
                    : verse, cancellationToken);
                done += made.Count;
                logger.LogInformation("TRANSLATION READ {Verses} verses, {Words} to check", made.Count, made.Values.Sum(words => words.To.Unsure.Count));
            }

            return done;
        }
        finally
        {
            gate.Release();
        }
    }

    private static bool Same(TypedVerse? one, TypedVerse? other) => one?.Words == other?.Words && one?.Strokes == other?.Strokes && one?.ByHand == other?.ByHand;
}
