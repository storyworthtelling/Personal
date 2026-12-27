using System.Net;
using System.Text;
using Codex.Domain.Charts;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Charts;

/// <summary>Asking Mutopia for a published score (board 14), against pages in the shape it answers with.</summary>
public sealed class MutopiaClientTests : IDisposable
{
    private const string None = "<h2>Music Listing - without preview images</h2><p>Sorry, no matches were found for your search criteria.</p>";

    private readonly List<string> asked = [];
    private readonly string folder = Directory.CreateTempSubdirectory("scores").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task TheScoreAndItsPagesAreFetched()
    {
        var look = await Ask(address => address.Contains("make-table", StringComparison.Ordinal)
            ? Page(Entry("Nocturne", "Op. 9, No. 2", "nocturne"), Entry("Nocturne No. 1", "Op. 9, No. 1", "other"))
            : Pdf());

        Assert.True(look.Asked);
        Assert.Equal("Nocturne", look.Score!.Title);
        Assert.Equal(("F. F. Chopin", "Op. 9, No. 2", "Piano", false), (look.Score.Composer, look.Score.Opus, look.Score.Instruments, look.Score.Arranged));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(look.Pdf!));
        Assert.Equal(1, look.Searches);
        Assert.Contains("Composer=ChopinFF", asked[0]);
        Assert.Contains("searchingfor=9%202", asked[0]);
        Assert.Equal("https://www.mutopiaproject.org/ftp/ChopinFF/O9/nocturne-a4.pdf", asked[^1]);
    }

    [Fact]
    public async Task ItAsksMoreWidelyAndTurnsThePageUntilOneMatches()
    {
        var look = await Ask(address =>
            !address.Contains("make-table", StringComparison.Ordinal) ? Pdf()
            : address.EndsWith("searchingfor=&startat=10", StringComparison.Ordinal) ? Page(Entry("Nocturne", "Op. 9, No. 2", "nocturne"))
            : address.Contains("searchingfor=&", StringComparison.Ordinal) ? Page(Entry("Mazurka", "Op. 7, No. 1", "mazurka")) + "<a href=\"make-table.cgi?startat=10&x\">Next 10</a>"
            : None);
        Assert.Equal("Nocturne", look.Score!.Title);
    }

    [Fact]
    public async Task OneWrittenOutForOtherInstrumentsIsPassedOver() =>
        Assert.Null((await Ask(_ => Page(Entry("Nocturne", "Op. 9, No. 2", "nocturne").Replace("for Piano", "for Transcribed for Trumpet Duet")))).Score);

    [Fact]
    public async Task NoMatchIsAnAnswer()
    {
        var look = await Ask(_ => None);
        Assert.True(look.Asked);
        Assert.Null(look.Score);
    }

    /// <summary>Works in several parts come as a zip, which there is no page to show from.</summary>
    [Fact]
    public async Task OnlyAScoreWithPagesIsOffered() =>
        Assert.Null((await Ask(_ => Page(Entry("Nocturne", "Op. 9, No. 2", "nocturne").Replace("-a4.pdf", "-a4-pdfs.zip")))).Score);

    [Theory]
    [InlineData("https://elsewhere.example.com/nocturne-a4.pdf")]
    [InlineData("http://www.mutopiaproject.org.example.com/nocturne-a4.pdf")]
    public async Task PagesComeFromMutopiaAlone(string address)
    {
        var entry = Entry("Nocturne", "Op. 9, No. 2", "nocturne").Replace("https://www.mutopiaproject.org/ftp/ChopinFF/O9/nocturne-a4.pdf", address);
        Assert.Null((await Ask(_ => Page(entry))).Score);
        Assert.DoesNotContain(address, asked);
    }

    [Fact]
    public async Task WhatIsntAPdfOrCantBeReachedCountsAsNotAsked()
    {
        Assert.False((await Ask(address => address.Contains("make-table", StringComparison.Ordinal) ? Page(Entry("Nocturne", "Op. 9, No. 2", "nocturne")) : "<html>")).Asked);
        Assert.False((await Ask(_ => throw new HttpRequestException("no network"))).Asked);
        Assert.False((await Ask(_ => "<html>Down for repairs</html>")).Asked);
    }

    [Fact]
    public void AFoundScoreIsKeptBesideWhatItIs()
    {
        var kept = new ScoreFiles(folder);
        var score = new PublishedScore("Nocturne", "F. F. Chopin", "Op. 9, No. 2", "Piano", false, new Uri("https://www.mutopiaproject.org/ftp/a-a4.pdf"));
        Assert.False(kept.Has("drive:one/two"));
        Assert.Null(kept.Load("drive:one/two"));

        kept.Save("drive:one/two", score, Encoding.ASCII.GetBytes("%PDF-1.4"));

        Assert.True(kept.Has("drive:one/two"));
        var saved = new ScoreFiles(folder).Load("drive:one/two")!;
        Assert.Equal(score, saved.Score);
        Assert.Equal("%PDF-1.4", File.ReadAllText(saved.Path));

        kept.Forget("drive:one/two");
        Assert.False(kept.Has("drive:one/two"));
        kept.Save("drive:one/two", score, Encoding.ASCII.GetBytes("%PDF-1.4"));

        File.WriteAllText(Directory.GetFiles(folder, "*.json").Single(), "{");
        Assert.Null(kept.Load("drive:one/two")); // looked for again rather than failing for good
    }

    private async Task<ScoreLook> Ask(Func<string, string> answer)
    {
        asked.Clear();
        using var http = new HttpClient(new Answering(address =>
        {
            asked.Add(address);
            return answer(address);
        }));
        var work = WorkName.Of(new Track("one", "Nocturne No. 2 in E-Flat Major, Op. 9 No. 2", "Chopin", "Evening Pieces", "Chopin", 1, 1, "Classical", TimeSpan.FromMinutes(4)))!;
        return await new MutopiaClient(http).FindAsync(work, CancellationToken.None);
    }

    private static string Pdf() => "%PDF-1.4 pages";

    private static string Page(params string[] entries) => "<h2>Music Listing - without preview images</h2>" + string.Concat(entries);

    private static string Entry(string title, string opus, string file) => $"""
        <table class="table-bordered result-table">
        <tr><td>{title}</td><td>by F. F. Chopin (1810&ndash;1849)</td><td>{opus}</td></tr>
        <tr><td>&nbsp;</td><td>for Piano</td><td>1830</td><td>Romantic</td></tr>
        <tr><td></td><td>An edition</td><td><a href="../legal.html#publicdomain">Public Domain</a></td><td><a href="piece-info.cgi?id=1">More Information</a></td><td>2008/01/01</td></tr>
        <tr><td><a href="https://www.mutopiaproject.org/ftp/ChopinFF/O9/{file}-let.pdf">Letter .pdf file</a></td>
        <td><a href="https://www.mutopiaproject.org/ftp/ChopinFF/O9/{file}-a4.pdf">A4 .pdf file</a></td></tr>
        </table>
        """;

    private sealed class Answering(Func<string, string> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request.RequestUri!.AbsoluteUri)), RequestMessage = request });
    }
}
