using Folio.Domain.Revising;
using Google;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Docs.v1;
using Google.Apis.Docs.v1.Data;
using Google.Apis.Drive.v3;
using Google.Apis.Services;

namespace Folio.Infrastructure.External;

/// <summary>
/// The manuscript in Drive, read and written through the Docs API (the Folio card, boards 5 and 6).
///
/// <para>A write reads the Doc first, places each change in it as it is now (<see cref="Anchor"/>), and sends every
/// change in one batch under the revision it read (<c>requiredRevisionId</c>), so a change typed in the Doc between
/// the read and the write makes Google refuse the batch rather than land it in the wrong place; the write then reads
/// again and tries once more. Nothing is written unless every change is placed.</para>
///
/// <para>The device account's token carries full <c>drive</c>, which the Docs API's writes accept, so no new
/// consent is asked for.</para>
/// </summary>
public sealed class GoogleManuscriptDoc : IManuscriptDoc
{
    private const string ApplicationName = "Folio";
    private const string GoogleDocMime = "application/vnd.google-apps.document";

    // Null on the phone (the library's own HTTP stack); a test passes a fake Google.
    private readonly Google.Apis.Http.IHttpClientFactory? httpClientFactory;

    public GoogleManuscriptDoc()
    {
    }

    public GoogleManuscriptDoc(Google.Apis.Http.IHttpClientFactory httpClientFactory)
    {
        this.httpClientFactory = httpClientFactory;
    }

    public async Task<DocKind> KindAsync(string fileId, string accessToken, CancellationToken cancellationToken)
    {
        using var drive = new DriveService(Initializer(accessToken));
        var request = drive.Files.Get(fileId);
        request.Fields = "mimeType";
        var file = await request.ExecuteAsync(cancellationToken);
        return string.Equals(file.MimeType, GoogleDocMime, StringComparison.OrdinalIgnoreCase) ? DocKind.GoogleDoc : DocKind.File;
    }

    public async Task<DocText> ReadAsync(string fileId, string accessToken, CancellationToken cancellationToken)
    {
        using var docs = new DocsService(Initializer(accessToken));
        var document = await docs.Documents.Get(fileId).ExecuteAsync(cancellationToken);
        var map = DocMap.From(document);
        return new DocText(map.Text, document.RevisionId ?? string.Empty) { Styles = map.Styles };
    }

    public async Task<DocWrite> WriteAsync(
        string fileId, string accessToken, string before, string after, CancellationToken cancellationToken)
    {
        var edits = TextChange.Edits(before, after);
        using var docs = new DocsService(Initializer(accessToken));
        for (var attempt = 1; ; attempt++)
        {
            var document = await docs.Documents.Get(fileId).ExecuteAsync(cancellationToken);
            var map = DocMap.From(document);
            if (edits.Count == 0)
                return new DocWrite(DocWriteOutcome.NothingChanged, 0, map.Text);

            var placed = Anchor.Place(map.Text, before, edits);
            if (placed.Any(edit => edit is null) || map.Requests([.. placed.Select(edit => edit!)]) is not { } requests)
                return new DocWrite(DocWriteOutcome.NotPlaced, 0, map.Text);

            var batch = new BatchUpdateDocumentRequest
            {
                Requests = requests,
                WriteControl = new WriteControl { RequiredRevisionId = document.RevisionId },
            };
            try
            {
                await docs.Documents.BatchUpdate(batch, fileId).ExecuteAsync(cancellationToken);
                return new DocWrite(DocWriteOutcome.Written, edits.Count, TextChange.Apply(map.Text, [.. placed.Select(edit => edit!)]));
            }
            // The Doc moved on between the read and the write: Google refuses the old revision. Read again, once.
            catch (GoogleApiException refused) when (attempt == 1 && refused.HttpStatusCode == System.Net.HttpStatusCode.BadRequest)
            {
            }
        }
    }

    public async Task<(string Id, string Name)> ConvertAsync(string fileId, string accessToken, CancellationToken cancellationToken)
    {
        using var drive = new DriveService(Initializer(accessToken));
        var get = drive.Files.Get(fileId);
        get.Fields = "name,parents";
        var original = await get.ExecuteAsync(cancellationToken);

        var name = Path.GetFileNameWithoutExtension(original.Name ?? "Manuscript");
        var copy = drive.Files.Copy(
            new Google.Apis.Drive.v3.Data.File { Name = name, MimeType = GoogleDocMime, Parents = original.Parents },
            fileId);
        copy.Fields = "id,name";
        var made = await copy.ExecuteAsync(cancellationToken);
        return (made.Id, made.Name ?? name);
    }

    private BaseClientService.Initializer Initializer(string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            throw new ArgumentException("Access token is required.", nameof(accessToken));

        var initializer = new BaseClientService.Initializer
        {
            HttpClientInitializer = GoogleCredential.FromAccessToken(accessToken),
            ApplicationName = ApplicationName,
            GZipEnabled = httpClientFactory is null,
        };
        if (httpClientFactory is not null)
            initializer.HttpClientFactory = httpClientFactory;
        return initializer;
    }
}
