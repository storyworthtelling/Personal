using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The Septuagint in Rahlfs' edition, word by word, from the Accord project (github.com/accordbible), which is free for
/// personal use and rests on the University of Pennsylvania's text, whose keepers ask each reader for a declaration. So it is
/// never in the repository or in the app: the owner sends the declaration, and it is fetched once to their phone and kept in
/// their own Drive. Its verses are laid against an English Bible's by the project's own table.
/// </summary>
public sealed partial class Septuagint(HttpClient http, string folder, IDriveTextFile drive, ILogger<Septuagint> logger) : ISeptuagint
{
    /// <summary>The address, not a description: a rename leaves the text behind.</summary>
    public const string FileName = "storyworthtelling-foreword-septuagint.txt";

    /// <summary>Where the declaration is, for the owner to read and send.</summary>
    public const string Declaration = "http://ccat.sas.upenn.edu/gopher/text/religion/biblical/lxxmorph/0-user-declaration.txt";

    // not copy: addresses, each at one commit
    private const string Text = "https://raw.githubusercontent.com/accordbible/accord-rahlfs-septuagint/3c8e9912ee000c7b23706d4e6f44095d3d09a99b/ARLXX-Int.bible.zip";
    private const string Verses = "https://raw.githubusercontent.com/accordbible/mapping-hebrew-bible-greek-septuagint/65ec904ec1c8d5b6c0ed8fa98112f48b772a86f1/intermediates/stage1b_verse_pairs.tsv";

    private const string Heading = "septuagint 1"; // not copy: the file's own first line

    private static readonly int Books = InterlinearChapter.FirstOfTheNew;

    private readonly SemaphoreSlim gate = new(1, 1);
    private bool looked;

    public async Task<IReadOnlyDictionary<int, IReadOnlyList<InterlinearWord>>?> ChapterAsync(int book, int chapter, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!await IsHereAsync(cancellationToken))
            {
                return null;
            }

            using var file = File.OpenRead(PathOf(book));
            return WordFile.Read(file, chapter);
        }
        catch (InvalidDataException)
        {
            File.Delete(PathOf(book));
            looked = false;
            logger.LogWarning("SEPTUAGINT a book on the phone was damaged; it is taken from Drive again");
            return null;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Whether it is on the phone, or in Drive from a phone before this one.</summary>
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            return await IsHereAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Fetches it, once the owner has sent the declaration. Throws when it can't be had whole.</summary>
    /// <param name="working">A folder that is emptied afterward: the text comes as a file of some 250 MB.</param>
    public async Task FetchAsync(string working, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        var (zip, unpacked) = (Path.Combine(working, "septuagint.zip"), Path.Combine(working, "septuagint.db")); // not copy: file names
        try
        {
            var pairs = Pairs(await http.GetStringAsync(Verses, cancellationToken));
            Directory.CreateDirectory(working);
            using (var answer = await http.GetAsync(Text, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                answer.EnsureSuccessStatusCode();
                using var to = File.Create(zip);
                await answer.Content.CopyToAsync(to, cancellationToken);
            }

            using (var packed = ZipFile.OpenRead(zip))
            {
                packed.Entries.Single().ExtractToFile(unpacked, overwrite: true);
            }

            File.Delete(zip);
            var books = await Task.Run(() => Laid(unpacked, pairs, cancellationToken), cancellationToken);
            Keep(books);
            logger.LogInformation("SEPTUAGINT {Books} books brought to the phone, {Size} KB", books.Count, books.Sum(book => book.Length) / 1024);
            // On the phone is enough to print from; a phone after this one reads it from Drive.
            await drive.WriteAsync(Packed(books), cancellationToken);
        }
        finally
        {
            File.Delete(zip);
            File.Delete(unpacked);
            gate.Release();
        }
    }

    private string PathOf(int book) => Path.Combine(folder, $"lxx-{book:00}.gz"); // not copy: a file name

    private async Task<bool> IsHereAsync(CancellationToken cancellationToken)
    {
        bool OnThePhone() => Enumerable.Range(0, Books).All(book => File.Exists(PathOf(book)));
        if (OnThePhone())
        {
            return true;
        }

        if (looked)
        {
            return false;
        }

        try
        {
            if (await drive.ReadAsync(cancellationToken) is { Length: > 0 } kept && Unpacked(kept) is { } books)
            {
                Keep(books);
                logger.LogInformation("SEPTUAGINT taken from Drive");
            }

            looked = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("SEPTUAGINT Drive couldn’t be asked ({Kind})", ex.GetType().Name);
        }

        return OnThePhone();
    }

    private void Keep(IReadOnlyList<byte[]> books)
    {
        Directory.CreateDirectory(folder);
        for (var book = 0; book < books.Count; book++)
        {
            KeptFile.Write(PathOf(book), books[book]);
        }
    }

    private static string Packed(IEnumerable<byte[]> books) => string.Join('\n', books.Select(Convert.ToBase64String).Prepend(Heading));

    private static List<byte[]>? Unpacked(string kept)
    {
        var lines = kept.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        try
        {
            return lines.Length == Books + 1 && lines[0] == Heading ? [.. lines.Skip(1).Select(Convert.FromBase64String)] : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private readonly record struct Place(int Book, int Chapter, int Verse);

    // "19:3:1 ⇥ 19:3:2": a verse of an English Bible and one of the Septuagint's that says it. Books count from 1.
    private static List<(Place English, Place Greek)> Pairs(string table)
    {
        static Place? At(string said) => said.Split(':') is [var book, var chapter, var verse]
            && int.TryParse(book, CultureInfo.InvariantCulture, out var b) && int.TryParse(chapter, CultureInfo.InvariantCulture, out var c) && int.TryParse(verse, CultureInfo.InvariantCulture, out var v) ? new Place(b, c, v) : null;
        return [.. table.Split('\n').Select(line => line.Split('\t')).Where(parts => parts.Length > 1)
            .Select(parts => (English: At(parts[0]), Greek: At(parts[1].Trim()))).Where(pair => pair.English is not null && pair.Greek is not null)
            .Select(pair => (pair.English!.Value, pair.Greek!.Value))];
    }

    private static List<byte[]> Laid(string path, List<(Place English, Place Greek)> pairs, CancellationToken cancellationToken)
    {
        using var text = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        text.Open();
        var chapters = new Dictionary<(int Book, int Chapter), Dictionary<int, List<InterlinearWord>>>();
        var books = new List<byte[]>();
        foreach (var book in Enumerable.Range(0, Books))
        {
            cancellationToken.ThrowIfCancellationRequested();
            chapters.Clear();
            var words = new List<SourceWord>();
            foreach (var (english, greek) in pairs.Where(pair => pair.English.Book == book + 1))
            {
                if (!chapters.TryGetValue((greek.Book, greek.Chapter), out var chapter))
                {
                    chapters[(greek.Book, greek.Chapter)] = chapter = ChapterOf(text, greek.Book, greek.Chapter);
                }

                words.AddRange(chapter.GetValueOrDefault(greek.Verse, []).Select(word => new SourceWord(book, english.Chapter, english.Verse, word)));
            }

            if (words.Count == 0)
            {
                throw new InvalidDataException("The Septuagint didn’t come down whole.");
            }

            books.Add(WordFile.Write(words));
        }

        return books;
    }

    private static Dictionary<int, List<InterlinearWord>> ChapterOf(SqliteConnection text, int book, int chapter)
    {
        using var ask = text.CreateCommand();
        ask.CommandText = "SELECT Scripture FROM Bible WHERE Book = $book AND Chapter = $chapter"; // not copy: a query
        ask.Parameters.AddWithValue("$book", book);
        ask.Parameters.AddWithValue("$chapter", chapter);
        var verses = new Dictionary<int, List<InterlinearWord>>();
        if (ask.ExecuteScalar() is not string page)
        {
            return verses;
        }

        foreach (var verse in page.Split("<vid id=\"").Skip(1)) // not copy: the file's own mark
        {
            if (VerseNumber().Match(verse) is { Success: true } at)
            {
                verses[int.Parse(at.Groups[1].Value, CultureInfo.InvariantCulture)] = [.. Word().Matches(verse).Select(word => new InterlinearWord(
                    Said(word, "text"), Said(word, "sound"), Said(word, "english"), Said(word, "lemma"), GreekGrammar.Say(Said(word, "grammar"))))];
            }
        }

        return verses;
    }

    private static string Said(Match word, string part) => WebUtility.HtmlDecode(Tag().Replace(word.Groups[part].Value, "")).Replace('\'', '’').Trim().Normalize(NormalizationForm.FormC);

    [GeneratedRegex(@"^v\d+\.\d+\.(\d+)""")]
    private static partial Regex VerseNumber();

    [GeneratedRegex(@"<wform>(?<text>.*?)</wform>.*?<wsbl>(?<sound>.*?)</wsbl>.*?<wlex>(?<lemma>.*?)</wlex>.*?<wmorph>(?<grammar>.*?)</wmorph>.*?<wgloss>(?<english>.*?)</wgloss>")]
    private static partial Regex Word();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();
}
