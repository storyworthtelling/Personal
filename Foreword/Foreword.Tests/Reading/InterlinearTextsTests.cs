using System.IO.Compression;
using System.Net;
using System.Text;
using Foreword.Infrastructure.Reading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Storyworthtelling.Voice;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The Hebrew, the Greek and the Septuagint, from their own files to a chapter's verses.</summary>
public sealed class InterlinearTextsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"interlinear-{Guid.NewGuid():n}");
    private readonly Web web = new();
    private readonly Drive drive = new();

    public InterlinearTextsTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class Web : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri));
            var file = Files.FirstOrDefault(file => Asked[^1].Contains(file.Key, StringComparison.Ordinal)).Value;
            return Task.FromResult(file is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) });
        }
    }

    private sealed class Drive : IDriveTextFile
    {
        public string? Kept { get; set; }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Kept);

        public Task WriteAsync(string content, CancellationToken cancellationToken)
        {
            Kept = content;
            return Task.CompletedTask;
        }
    }

    private Septuagint Greek(string under = "one") => new(new HttpClient(web), Path.Combine(folder, under), drive, NullLogger<Septuagint>.Instance);

    private InterlinearTexts Texts(Septuagint? greek = null) => new(new HttpClient(web), Path.Combine(folder, "step"), greek ?? Greek(), NullLogger<InterlinearTexts>.Instance);

    private static string Hebrew(string at, string word, string english) => $"{at}#01=L\t{word}\tda.var\t{english}\t\tHNcmsa\t\t\t\t\t\t{{H1=דָּבָר=word}}\t\t\t\t\t";

    private void TheLaw(params string[] books) => web.Files["TAHOT Gen-Deu"] = Encoding.UTF8.GetBytes(
        "Heading lines come first\n\n" + string.Join('\n', books.SelectMany(book => new[] { Hebrew($"{book}.1.1", "דָּבָר", "a word"), Hebrew($"{book}.1.2", "דָּבָר", "another"), Hebrew($"{book}.2.1", "דָּבָר", "next") })));

    private static readonly string[] Law = ["Gen", "Exo", "Lev", "Num", "Deu"];

    [Fact]
    public async Task AFileIsFetchedOnceAndEveryBookInItIsKept()
    {
        TheLaw(Law);
        var texts = Texts();

        var genesis = await texts.ChapterAsync(0, 1, CancellationToken.None);
        var exodus = await texts.ChapterAsync(1, 2, CancellationToken.None);

        Assert.Equal([1, 2], genesis!.Verses.Select(verse => verse.Verse));
        Assert.Equal("another", genesis.Verses[1].Hebrew.Single().English);
        Assert.Empty(genesis.Verses[0].Greek);
        Assert.Equal("Hebrew", genesis.Languages);
        Assert.Equal("next", exodus!.Verses.Single().Hebrew.Single().English);
        Assert.Single(web.Asked);
    }

    [Fact]
    public async Task ATextCutShortIsNeverKept()
    {
        TheLaw("Gen", "Exo");

        await Assert.ThrowsAsync<InvalidDataException>(() => Texts().ChapterAsync(0, 1, CancellationToken.None));
        TheLaw(Law);

        Assert.NotNull(await Texts().ChapterAsync(0, 1, CancellationToken.None));
    }

    [Fact]
    public async Task LookingAheadNeverThrows()
    {
        await Texts().PrepareAsync(0, CancellationToken.None);

        Assert.Single(web.Asked);
    }

    // Each of the 39 books has a chapter of two verses. The second book's first verse is said by two of the Septuagint's.
    private void TheGreek()
    {
        web.Files["stage1b_verse_pairs.tsv"] = Encoding.UTF8.GetBytes("HebrewRef\tGreekRef\tLink\tSim\n" + string.Concat(Enumerable.Range(1, 39).Select(book =>
            $"{book}:1:1\t{book}:1:1\tidentity\t1\n" + (book == 2 ? "2:1:1\t2:1:2\texception\t1\n" : "") + $"{book}:1:2\t\tnothing\t0\n")) + "\t27:3:24\tgr_only\t\n");
        var path = Path.Combine(folder, "made.db");
        using (var made = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            made.Open();
            Run("CREATE TABLE Bible (Book INT, Chapter INT, Scripture TEXT)");
            foreach (var book in Enumerable.Range(1, 39))
            {
                Run($"INSERT INTO Bible VALUES ({book}, 1, '<verse><vid id=\"v{book}.1.1\" onclick=\"luV(1)\">1</vid> {Div("λόγος", $"word {book}")}</verse><verse><vid id=\"v{book}.1.2\">2</vid> {Div("φῶς", "light")}</verse>')");
            }

            void Run(string sql)
            {
                using var ask = made.CreateCommand();
                ask.CommandText = sql;
                ask.ExecuteNonQuery();
            }
        }

        using var zip = new MemoryStream();
        using (var packed = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            packed.CreateEntryFromFile(path, "ARLXX-Int.bible");
        }

        web.Files["ARLXX-Int.bible.zip"] = zip.ToArray();

        static string Div(string word, string english) => $"<div><wform><grk id=\"wl1\">{word}<pm>.</pm></grk></wform><br><wsbl>logos</wsbl><br><ref><wlex><grk>{word}</grk></wlex></ref><br><ref><wmorph>N.NSM</wmorph></ref><br><wgloss>{english}</wgloss><br><wtrans>-</wtrans></div>";
    }

    [Fact]
    public async Task TheSeptuagintIsLaidByTheVersesOfAnEnglishBible()
    {
        TheLaw(Law);
        TheGreek();
        var greek = Greek();
        Assert.False(await greek.IsReadyAsync(CancellationToken.None));

        await greek.FetchAsync(Path.Combine(folder, "work"), CancellationToken.None);
        var exodus = await Texts(greek).ChapterAsync(1, 1, CancellationToken.None);

        Assert.True(await greek.IsReadyAsync(CancellationToken.None));
        Assert.Equal(["word 2", "light"], exodus!.Verses[0].Greek.Select(word => word.English));
        Assert.Equal("λόγος.", exodus.Verses[0].Greek[0].Text);
        Assert.Equal("noun nom sm", exodus.Verses[0].Greek[0].Grammar);
        Assert.Empty(exodus.Verses[1].Greek);
        Assert.Equal("Hebrew and Septuagint", exodus.Languages);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(folder, "work")));
    }

    [Fact]
    public async Task APhoneAfterThisOneTakesItFromDrive()
    {
        TheGreek();
        await Greek().FetchAsync(Path.Combine(folder, "work"), CancellationToken.None);
        web.Files.Clear();

        Assert.Equal("word 1", (await Greek("another phone").ChapterAsync(0, 1, CancellationToken.None))![1].Single().English);
    }

    [Fact]
    public async Task WithoutItThereIsNoneAndNothingIsFetched()
    {
        Assert.Null(await Greek().ChapterAsync(0, 1, CancellationToken.None));
        Assert.Empty(web.Asked);
    }
}
