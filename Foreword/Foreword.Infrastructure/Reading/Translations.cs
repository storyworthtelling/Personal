using System.Globalization;
using System.Text.Json;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The owner's translation of the Bible as pen strokes, a sealed Drive file to each book of it, since all of it in one would
/// be read and written whole every morning.
/// </summary>
public sealed class DriveTranslations(Func<int, IDriveTextFile> file, Func<string> passphrase) : ITranslations
{
    private readonly Dictionary<int, SealedList<VerseTranslation>> books = [];

    /// <summary>The address, not a description: a rename leaves the translations behind.</summary>
    public static string FileName(int book) => string.Create(CultureInfo.InvariantCulture, $"storyworthtelling-foreword-translation-{book + 1:00}.json");

    public async Task<TranslationsRead> LoadAsync(int book, CancellationToken cancellationToken)
    {
        var (status, verses) = await Of(book).LoadAsync(cancellationToken);
        return new TranslationsRead(status, verses);
    }

    public async Task KeepAsync(IReadOnlyList<VerseInk> ink, CancellationToken cancellationToken)
    {
        foreach (var book in ink.GroupBy(verse => verse.Book))
        {
            await Of(book.Key).ChangeAsync(kept => VerseTranslation.With(kept, book), cancellationToken);
        }
    }

    public Task ChangeAsync(int book, Func<VerseTranslation, VerseTranslation> change, CancellationToken cancellationToken) =>
        Of(book).ChangeAsync(kept =>
        {
            var after = kept.Select(change).ToList();
            return after.Zip(kept).All(pair => ReferenceEquals(pair.First, pair.Second)) ? kept : after;
        }, cancellationToken);

    private SealedList<VerseTranslation> Of(int book)
    {
        lock (books)
        {
            return books.TryGetValue(book, out var held) ? held : books[book] = new SealedList<VerseTranslation>(
                file(book), passphrase, "The translations", verses => TranslationsCodec.Write(book, verses), TranslationsCodec.Read, TranslationsCodec.IsNewer);
        }
    }
}

/// <summary>A book's translations as they are written in Drive. The names here are what is on Drive and may not change.</summary>
public static class TranslationsCodec
{
    private const int NewestFormat = 2;
    private const string DateShape = "yyyy-MM-dd"; // not copy: a date's shape

    // not copy: the file's own names
    private sealed record File(int V, int Book, List<Verse> Verses);

    private sealed record Verse(int Chapter, int Number, bool NotFinished, List<Day> Days, Typed? Typed = null);

    private sealed record Typed(string Words, int[][] Unsure, int Strokes, bool ByHand);

    private sealed record Day(string Date, List<PenNotesCodec.Stroke> Strokes);

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Write(int book, IEnumerable<VerseTranslation> verses) => JsonSerializer.Serialize(new File(NewestFormat, book, [.. verses.Select(verse => new Verse(
        verse.Chapter, verse.Verse, verse.NotFinished, [.. verse.Days.Select(day => new Day(day.Date.ToString(DateShape, CultureInfo.InvariantCulture), [.. day.Strokes.Select(PenNotesCodec.Stroke.Of)]))],
        verse.Typed is { } typed ? new Typed(typed.Words, [.. typed.Unsure.Select(word => new[] { word.Start, word.Length })], typed.Strokes, typed.ByHand) : null))]), Options);

    public static bool IsNewer(string json) => PenNotesCodec.IsNewer(json, NewestFormat);

    /// <exception cref="FormatException">It isn't the translations. It is the only copy, so it is never taken for none.</exception>
    public static IReadOnlyList<VerseTranslation> Read(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<File>(json, Options);
            return file is null ? throw new FormatException("The translations file is blank.") : [.. file.Verses.Select(verse => new VerseTranslation(
                verse.Chapter, verse.Number, [.. verse.Days.Select(day => new VerseInk(file.Book, verse.Chapter, verse.Number, DateOnly.ParseExact(day.Date, DateShape, CultureInfo.InvariantCulture), [.. day.Strokes.Select(stroke => stroke.Open())]))], verse.NotFinished)
                {
                    Typed = verse.Typed is { } typed ? new TypedVerse(typed.Words, [.. typed.Unsure.Select(word => new WordSpan(word[0], word[1]))], typed.Strokes, typed.ByHand) : null,
                })];
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException or IndexOutOfRangeException)
        {
            // Without the message, which could hold a piece of the file.
            throw new FormatException($"The translations file couldn’t be read ({ex.GetType().Name}).");
        }
    }
}
