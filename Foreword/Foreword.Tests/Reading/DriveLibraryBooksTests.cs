using System.Net;
using System.Text;
using System.Web;
using Codex.Domain.Books;
using Foreword.Infrastructure.Reading;
using Google.Apis.Drive.v3;
using Google.Apis.Http;
using Google.Apis.Services;
using Storyworthtelling.Voice;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The Library is found by its mark and its books by theirs, so the owner may move either.</summary>
public class DriveLibraryBooksTests
{
    [Fact]
    public async Task ABookMovedOutOfAMovedLibraryIsStillListedOnce()
    {
        var drive = new Answers(query =>
            query.Contains($"key='{DriveFolders.MarkKey}' and value='{LibraryShelf.FolderMark}'", StringComparison.Ordinal) ? """{"id":"library"}"""
            : query.Contains("'library' in parents", StringComparison.Ordinal) ? """{"id":"genre","name":"Commentary","mimeType":"application/vnd.google-apps.folder","parents":["library"]}"""
            : query.Contains("'genre' in parents", StringComparison.Ordinal) ? """{"id":"kept","name":"Kept.epub","mimeType":"application/epub+zip","parents":["genre"],"md5Checksum":"1"}"""
            : query.Contains($"key='{LibraryShelf.BookKey}'", StringComparison.Ordinal)
                ? """{"id":"kept","name":"Kept.epub","md5Checksum":"1"},{"id":"moved","name":"Moved.epub","md5Checksum":"2","properties":{"swtGenre":"Bibles","swtShelf":"Quill, Tobias"}}"""
            : "");

        var books = await new DriveLibraryBooks(_ => Task.FromResult(drive.Service())).ListAsync(CancellationToken.None);

        Assert.Equal(
            [new LibraryFile("kept", "Kept", "Commentary", "", "1"), new LibraryFile("moved", "Moved", "Bibles", "Quill, Tobias", "2")],
            books);
        Assert.DoesNotContain(drive.Queries, query => query.Contains("'root'", StringComparison.Ordinal));
    }

    private sealed class Answers(Func<string, string> files) : HttpMessageHandler
    {
        public List<string> Queries { get; } = [];

        public DriveService Service() => new(new BaseClientService.Initializer { HttpClientFactory = new Factory(this), GZipEnabled = false });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            var query = HttpUtility.ParseQueryString(request.RequestUri!.Query)["q"]!;
            Queries.Add(query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"files\":[{files(query)}]}}", Encoding.UTF8, "application/json"),
            });
        }

        private sealed class Factory(Answers answers) : HttpClientFactory
        {
            protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => answers;
        }
    }
}
