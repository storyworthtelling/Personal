using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Codex.Infrastructure.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>A long file to and from Drive over a connection that drops, and what the log is told of it.</summary>
public sealed class DriveTransferTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("transfer").FullName;
    private readonly FakeDrive drive = new();
    private readonly List<(bool Problem, string Line)> log = [];
    private readonly List<TransferState> told = [];
    private readonly List<TimeSpan> waits = [];

    private string To => Path.Combine(folder, "scan.pdf");
    private string SessionFile => Path.Combine(folder, "upload", "one.txt");

    private DriveTransfer Transfer() => new(
        _ => Task.FromResult(new HttpClient(drive, disposeHandler: false)),
        (problem, line) => log.Add((problem, line)),
        (wait, _) => { waits.Add(wait); return Task.CompletedTask; });

    private Task Download(CancellationToken stop = default) => Transfer().DownloadAsync("file-1", To, told.Add, stop);

    private Task Upload(CancellationToken stop = default) => Transfer().UploadAsync(
        "{\"name\":\"Scan.pdf\"}", new MemoryStream(drive.Content), new UploadSession(SessionFile), told.Add, stop);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task AFileComesDownWholeAndSaysHowFarItHasCome()
    {
        await Download();

        Assert.Equal(drive.Content, File.ReadAllBytes(To));
        Assert.Equal(["scan.pdf"], Directory.GetFiles(folder).Select(Path.GetFileName));
        Assert.Equal(new TransferState(drive.Content.Length, drive.Content.Length), told[^1]);
        Assert.Contains(told, state => state.Done > 0 && state.Done < state.Total);
        Assert.StartsWith("TRANSFER from Drive begins: 9766 KB, 0 KB already here", log[0].Line);
        Assert.StartsWith("TRANSFER from Drive done: 9766 KB in ", log[^1].Line);
        Assert.All(log, line => Assert.False(line.Problem));
    }

    [Fact]
    public async Task ADroppedDownloadGoesOnFromWhereItStopped()
    {
        drive.DropDownloadsAfter.Enqueue(3_000_000);
        drive.DropDownloadsAfter.Enqueue(2_000_000);

        await Download();

        Assert.Equal(drive.Content, File.ReadAllBytes(To));
        Assert.Equal([0, 3_000_000, 5_000_000], drive.AskedFrom);
        Assert.Contains(told, state => state is { Waiting: true, Done: 3_000_000 });
        Assert.Equal(2, log.Count(line => line.Problem));
        Assert.Contains(log, line => line.Problem && line.Line.StartsWith("TRANSFER from Drive stopped at 2930 of 9766 KB (", StringComparison.Ordinal)
            && line.Line.EndsWith("trying again in 2 s", StringComparison.Ordinal));
        Assert.EndsWith("2 interruptions", log[^1].Line);
    }

    [Fact]
    public async Task ADownloadAndroidCutShortGoesOnWhenPlateOpensAgain()
    {
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Transfer().DownloadAsync("file-1", To, state =>
        {
            if (state.Done > 4_000_000)
            {
                stop.Cancel();
            }
        }, stop.Token));
        Assert.False(File.Exists(To));
        log.Clear();

        await Download();

        Assert.Equal(drive.Content, File.ReadAllBytes(To));
        Assert.True(drive.AskedFrom[^1] > 4_000_000);
        Assert.DoesNotContain(", 0 KB already here", log[0].Line);
    }

    [Fact]
    public async Task PartOfAnOlderCopyOfTheFileIsNotAddedTo()
    {
        drive.DropDownloadsAfter.Enqueue(3_000_000);
        using (var stop = new CancellationTokenSource())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Transfer().DownloadAsync("file-1", To, state =>
            {
                if (state.Waiting)
                {
                    stop.Cancel();
                }
            }, stop.Token));
        }
        drive.Content = FakeDrive.Made(6_000_000, seed: 9);

        await Download();

        Assert.Equal(drive.Content, File.ReadAllBytes(To));
        Assert.Equal(["scan.pdf"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task AFileThatArrivesDamagedIsFetchedOnceMoreThenSaid()
    {
        drive.Damaged = true;

        await Assert.ThrowsAsync<InvalidDataException>(() => Download());

        Assert.Equal([0, 0], drive.AskedFrom);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Contains("gave up", log[^1].Line);
    }

    [Fact]
    public async Task AConnectionThatNeverComesBackIsGivenUpAndSaid()
    {
        drive.Offline = true;

        await Assert.ThrowsAsync<HttpRequestException>(() => Download());

        Assert.Equal([2, 5, 15, 30, 60], waits.Select(wait => (int)wait.TotalSeconds));
        Assert.True(log[^1].Problem);
        Assert.StartsWith("TRANSFER from Drive gave up at 0 KB", log[^1].Line);
        Assert.Contains("HttpRequestException", log[^1].Line);
    }

    [Fact]
    public async Task ProgressStartsTheWaitsAgain()
    {
        for (var drop = 0; drop < 8; drop++)
        {
            drive.DropDownloadsAfter.Enqueue(1_000_000);
        }

        await Download();

        Assert.Equal(drive.Content, File.ReadAllBytes(To));
        Assert.All(waits, wait => Assert.Equal(2, wait.TotalSeconds));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "notFound")]
    [InlineData(HttpStatusCode.Forbidden, "insufficientFilePermissions")]
    public async Task ARefusalTryingAgainCannotMendIsSaidAtOnce(HttpStatusCode status, string reason)
    {
        drive.Refusals.Enqueue((status, reason));

        var refused = await Assert.ThrowsAsync<DriveRefusedException>(() => Download());

        Assert.Empty(waits);
        Assert.Equal((status, reason), (refused.StatusCode, refused.Reason));
        Assert.Contains($"{(int)status} {reason}", log[^1].Line);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "authError")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "backendError")]
    [InlineData(HttpStatusCode.Forbidden, "userRateLimitExceeded")]
    public async Task ARefusalThatPassesIsTriedAgain(HttpStatusCode status, string reason)
    {
        drive.Refusals.Enqueue((status, reason));

        await Download();

        Assert.Single(waits);
        Assert.Equal(drive.Content, File.ReadAllBytes(To));
    }

    [Fact]
    public async Task AScanGoesUpInPiecesAndItsSessionIsForgotten()
    {
        await Upload();

        Assert.Equal(drive.Content, drive.Uploaded.ToArray());
        Assert.Equal(1, drive.Sessions);
        Assert.Equal("{\"name\":\"Scan.pdf\"}", drive.Metadata);
        Assert.False(File.Exists(SessionFile));
        Assert.StartsWith("TRANSFER to Drive done: 9766 KB in ", log[^1].Line);
    }

    [Fact]
    public async Task ADroppedUploadGoesOnFromWhatDriveHolds()
    {
        drive.DropUploadsAt.Enqueue(DriveTransfer.Piece);

        await Upload();

        Assert.Equal(drive.Content, drive.Uploaded.ToArray());
        Assert.Equal(1, drive.Sessions);
        Assert.Single(log, line => line.Problem);
    }

    [Fact]
    public async Task AnUploadAndroidCutShortGoesOnInItsSession()
    {
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Transfer().UploadAsync(
            "{}", new MemoryStream(drive.Content), new UploadSession(SessionFile), state =>
            {
                if (state.Done >= DriveTransfer.Piece)
                {
                    stop.Cancel();
                }
            }, stop.Token));
        Assert.Equal(DriveTransfer.Piece, drive.Uploaded.Count);

        await Upload();

        Assert.Equal(drive.Content, drive.Uploaded.ToArray());
        Assert.Equal(1, drive.Sessions);
    }

    [Fact]
    public async Task ASessionDriveHasForgottenIsStartedAgain()
    {
        drive.DropUploadsAt.Enqueue(DriveTransfer.Piece);
        drive.ForgetSessionOnDrop = true;

        await Upload();

        Assert.Equal(drive.Content, drive.Uploaded.ToArray());
        Assert.Equal(2, drive.Sessions);
    }

    [Fact]
    public async Task AnAnswerLostAfterTheLastPieceIsNotSentAgain()
    {
        drive.LoseTheLastAnswer = true;

        await Upload();

        Assert.Equal(drive.Content, drive.Uploaded.ToArray());
        Assert.Equal(1, drive.Sessions);
    }

    [Fact]
    public async Task AFullDriveIsSaidAtOnce()
    {
        drive.Refusals.Enqueue((HttpStatusCode.Forbidden, "storageQuotaExceeded"));

        var refused = await Assert.ThrowsAsync<DriveRefusedException>(() => Upload());

        Assert.True(refused.IsFull);
        Assert.Empty(waits);
    }

    [Fact]
    public async Task TheLogNeverHoldsAnAddressOrAName()
    {
        drive.DropDownloadsAfter.Enqueue(1_000_000);
        drive.DropUploadsAt.Enqueue(DriveTransfer.Piece);

        await Download();
        await Upload();

        Assert.All(log, line =>
        {
            Assert.DoesNotContain("://", line.Line, StringComparison.Ordinal);
            Assert.DoesNotContain("file-1", line.Line);
            Assert.DoesNotContain("session-", line.Line);
            Assert.DoesNotContain("Scan.pdf", line.Line);
        });
    }

    /// <summary>As much of Drive as a transfer meets.</summary>
    private sealed class FakeDrive : HttpMessageHandler
    {
        public byte[] Content { get; set; } = Made(10_000_000, seed: 4);
        public Queue<int> DropDownloadsAfter { get; } = new();
        public Queue<long> DropUploadsAt { get; } = new();
        public Queue<(HttpStatusCode Status, string Reason)> Refusals { get; } = new();
        public List<long> AskedFrom { get; } = [];
        public List<byte> Uploaded { get; } = [];
        public int Sessions { get; private set; }
        public string? Metadata { get; private set; }
        public bool Offline { get; set; }
        public bool Damaged { get; set; }
        public bool ForgetSessionOnDrop { get; set; }
        public bool LoseTheLastAnswer { get; set; }
        private bool forgotten;

        public static byte[] Made(int length, int seed)
        {
            var bytes = new byte[length];
            new Random(seed).NextBytes(bytes);
            return bytes;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (Offline)
            {
                throw new HttpRequestException("Unable to resolve host \"www.googleapis.com\"");
            }
            if (Refusals.TryDequeue(out var refusal))
            {
                return new HttpResponseMessage(refusal.Status)
                {
                    Content = new StringContent("{\"error\":{\"errors\":[{\"reason\":\"" + refusal.Reason + "\"}],\"message\":\"about file-1\"}}"),
                };
            }

            var address = request.RequestUri!.ToString();
            if (request.Method == HttpMethod.Post)
            {
                Assert.Contains("uploadType=resumable", address);
                Metadata = await request.Content!.ReadAsStringAsync(stop);
                (Sessions, forgotten) = (Sessions + 1, false);
                Uploaded.Clear();
                var started = new HttpResponseMessage(HttpStatusCode.OK);
                started.Headers.Location = new Uri($"https://www.googleapis.com/upload/session-{Sessions}");
                return started;
            }
            if (request.Method == HttpMethod.Put)
            {
                return await Put(request, stop);
            }
            if (!address.Contains("alt=media", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{{\"size\":\"{Content.Length}\",\"md5Checksum\":\"{Convert.ToHexStringLower(MD5.HashData(Content))}\"}}"),
                };
            }

            var from = request.Headers.Range?.Ranges.Single().From ?? 0;
            AskedFrom.Add(from);
            var rest = Content[(int)from..];
            if (Damaged)
            {
                rest[0] ^= 1;
            }
            Stream body = new MemoryStream(rest);
            if (DropDownloadsAfter.TryDequeue(out var after))
            {
                body = new Dropping(rest, after);
            }
            var answer = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new StreamContent(body) };
            if (from > 0)
            {
                answer.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, Content.Length - 1, Content.Length);
            }
            return answer;
        }

        private async Task<HttpResponseMessage> Put(HttpRequestMessage request, CancellationToken stop)
        {
            if (forgotten)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }
            var range = request.Content!.Headers.ContentRange!;
            Assert.Equal(Content.Length, range.Length);
            if (range.From is { } from)
            {
                if (DropUploadsAt.TryPeek(out var at) && from >= at)
                {
                    DropUploadsAt.Dequeue();
                    forgotten = ForgetSessionOnDrop;
                    throw new HttpRequestException("Connection reset");
                }
                Assert.Equal(Uploaded.Count, from);
                Uploaded.AddRange(await request.Content.ReadAsByteArrayAsync(stop));
            }
            if (Uploaded.Count == Content.Length)
            {
                if (LoseTheLastAnswer)
                {
                    LoseTheLastAnswer = false;
                    throw new HttpRequestException("Connection reset");
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":\"made\"}") };
            }
            var more = new HttpResponseMessage(HttpStatusCode.PermanentRedirect);
            if (Uploaded.Count > 0)
            {
                more.Headers.TryAddWithoutValidation("Range", $"bytes=0-{Uploaded.Count - 1}");
            }
            return more;
        }

        private sealed class Dropping(byte[] bytes, int after) : MemoryStream(bytes)
        {
            public override ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken stop = default)
            {
                if (Position >= after)
                {
                    throw new IOException("timeout");
                }
                return base.ReadAsync(into[..(int)Math.Min(into.Length, after - Position)], stop);
            }
        }
    }
}
