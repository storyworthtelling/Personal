using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The Hebrew Old Testament and the Greek New Testament from STEPBible (STEPBible.org, CC BY 4.0). They ask that no copy be
/// put up elsewhere, so the phone fetches its own from them: one of their six files at a time, each holding several books,
/// always the same edition of it.
/// </summary>
public sealed class InterlinearTexts(HttpClient http, string folder, ISeptuagint septuagint, ILogger<InterlinearTexts> logger) : IInterlinearTexts
{
    // not copy: one commit, so the lines stay as they are read here
    private const string Address = "https://raw.githubusercontent.com/STEPBible/STEPBible-Data/5de0a47f35f0fc13dfe1430d104e5db8a4285f9c/Translators%20Amalgamated%20OT%2BNT/";

    // not copy: file names, each with the first and last book it holds
    private static readonly (int From, int To, string Name)[] Files =
    [
        (0, 4, "TAHOT Gen-Deu - Translators Amalgamated Hebrew OT - STEPBible.org CC BY.txt"),
        (5, 16, "TAHOT Jos-Est - Translators Amalgamated Hebrew OT - STEPBible.org CC BY.txt"),
        (17, 21, "TAHOT Job-Sng - Translators Amalgamated Hebrew OT - STEPBible.org CC BY.txt"),
        (22, 38, "TAHOT Isa-Mal - Translators Amalgamated Hebrew OT - STEPBible.org CC BY.txt"),
        (39, 42, "TAGNT Mat-Jhn - Translators Amalgamated Greek NT - STEPBible.org CC-BY.txt"),
        (43, 65, "TAGNT Act-Rev - Translators Amalgamated Greek NT - STEPBible.org CC-BY.txt"),
    ];

    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<InterlinearChapter?> ChapterAsync(int book, int chapter, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        Dictionary<int, IReadOnlyList<InterlinearWord>> words;
        try
        {
            await FetchAsync(book, cancellationToken);
            try
            {
                using var file = File.OpenRead(PathOf(book));
                words = WordFile.Read(file, chapter);
            }
            catch (InvalidDataException)
            {
                // It is fetched again the next time.
                File.Delete(PathOf(book));
                throw;
            }
        }
        finally
        {
            gate.Release();
        }

        if (words.Count == 0)
        {
            return null;
        }

        var isHebrew = book < InterlinearChapter.FirstOfTheNew;
        var greek = isHebrew ? await septuagint.ChapterAsync(book, chapter, cancellationToken) : null;
        return new InterlinearChapter(book, chapter, [.. words.OrderBy(verse => verse.Key).Select(verse =>
            isHebrew ? new InterlinearVerse(verse.Key, verse.Value, greek?.GetValueOrDefault(verse.Key) ?? []) : new InterlinearVerse(verse.Key, [], verse.Value))]);
    }

    public async Task PrepareAsync(int book, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await FetchAsync(book, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("INTERLINEAR text not brought ahead ({Kind})", ex.GetType().Name);
        }
        finally
        {
            gate.Release();
        }
    }

    private string PathOf(int book) => Path.Combine(folder, $"{book:00}.gz"); // not copy: a file name

    private async Task FetchAsync(int book, CancellationToken cancellationToken)
    {
        if (File.Exists(PathOf(book)))
        {
            return;
        }

        var (from, to, name) = Files.First(file => book >= file.From && book <= file.To);
        using var answer = await http.GetAsync(Address + Uri.EscapeDataString(name), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        answer.EnsureSuccessStatusCode();
        using var lines = new StreamReader(await answer.Content.ReadAsStreamAsync(cancellationToken));
        var books = new Dictionary<int, byte[]>();
        var words = new List<SourceWord>();
        while (await lines.ReadLineAsync(cancellationToken) is { } line)
        {
            if (StepBible.Read(line) is not { } word)
            {
                continue;
            }

            if (words.Count > 0 && words[0].Book != word.Book)
            {
                books[words[0].Book] = WordFile.Write(words);
                words.Clear();
            }

            words.Add(word);
        }

        if (words.Count > 0)
        {
            books[words[0].Book] = WordFile.Write(words);
        }

        // One cut short would print a chapter with its end missing.
        if (Enumerable.Range(from, to - from + 1).Any(wanted => !books.ContainsKey(wanted)))
        {
            throw new InvalidDataException("The Bible’s text didn’t come down whole.");
        }

        Directory.CreateDirectory(folder);
        foreach (var (at, packed) in books)
        {
            KeptFile.Write(PathOf(at), packed);
        }

        logger.LogInformation("INTERLINEAR {Books} books brought to the phone, {Size} KB", books.Count, books.Values.Sum(packed => packed.Length) / 1024);
    }
}

/// <summary>Writes a file whole or not at all.</summary>
internal static class KeptFile
{
    public static void Write(string path, byte[] bytes)
    {
        var temporary = path + ".tmp"; // not copy: a file name
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }
}
