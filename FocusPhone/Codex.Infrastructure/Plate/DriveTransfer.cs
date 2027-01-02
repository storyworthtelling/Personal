using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Codex.Domain.Diagnostics;

namespace Codex.Infrastructure.Plate;

/// <summary>How far a file has come, in bytes. The total is 0 until Drive has said it.</summary>
/// <param name="Waiting">Set while the connection is down and the next try is waited for.</param>
public readonly record struct TransferState(long Done, long Total, bool Waiting = false);

/// <summary>Drive answered and said no. The message names the status and Drive's own one-word reason, nothing else.</summary>
public sealed class DriveRefusedException(HttpStatusCode status, string? reason)
    : HttpRequestException($"Drive answered {(int)status} {reason}".TrimEnd(), null, status)
{
    public string? Reason { get; } = reason;

    public bool IsFull => Reason is "storageQuotaExceeded";

    /// <summary>Whether the same request may be taken later. A 401 is a token that ran out: the next try brings a fresh one.</summary>
    public bool MayPass => StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
        || (int)StatusCode! >= 500 || Reason is "rateLimitExceeded" or "userRateLimitExceeded";
}

/// <summary>The phone couldn't keep what came. Not the network's doing, so it isn't tried again.</summary>
public sealed class PhoneStorageException(IOException inner) : IOException(inner.Message, inner);

/// <summary>
/// Where Drive is taking an upload, kept in a file so a Plate that Android closed goes on with it. The address lets
/// anyone add to the upload, so it never reaches a log.
/// </summary>
public sealed class UploadSession(string path)
{
    public string? Read(long length) =>
        File.Exists(path) && File.ReadAllText(path).Split('\n') is [var size, var address]
        && size == length.ToString(CultureInfo.InvariantCulture) ? address : null;

    public void Keep(long length, string address)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Create(CultureInfo.InvariantCulture, $"{length}\n{address}"));
    }

    public void Forget()
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}

/// <summary>
/// Takes a large file to or from Drive over a connection that may drop: it goes on from the last byte that landed, in
/// the same run or after Plate has been closed, and says in the log where it stopped and why.
/// </summary>
/// <param name="open">A client signed in to Drive, asked for at each try so a token that ran out is replaced.</param>
/// <param name="log">A line for the log, and whether it is a problem.</param>
/// <param name="pause">Waits; a test's own doesn't.</param>
public sealed partial class DriveTransfer(
    Func<CancellationToken, Task<HttpClient>> open, Action<bool, string> log, Func<TimeSpan, CancellationToken, Task>? pause = null)
{
    /// <summary>What is sent at a time. Drive asks for a multiple of 256 KB, and each has to land within the client's timeout.</summary>
    public const int Piece = 4 * 1024 * 1024;

    private const string Files = "https://www.googleapis.com/drive/v3/files";
    private const string Uploads = "https://www.googleapis.com/upload/drive/v3/files?uploadType=resumable&fields=id";
    private const string PartEnding = ".part"; // not copy: a file ending

    // Waited after each try in a row that brought nothing. One more such try gives up.
    private static readonly int[] Waits = [2, 5, 15, 30, 60];

    private readonly Func<TimeSpan, CancellationToken, Task> pause = pause ?? Task.Delay;

    /// <summary>Brings a file down. What is at <paramref name="to"/> is only ever the whole of it.</summary>
    public async Task DownloadAsync(string id, string to, Action<TransferState> told, CancellationToken stop)
    {
        var run = new Run("from Drive", told, log);
        var address = $"{Files}/{Uri.EscapeDataString(id)}";
        var damaged = false;
        await KeepTryingAsync(run, async http =>
        {
            var (length, sum) = await AboutAsync(http, address, stop);
            // Named for what it is part of, so a file changed in Drive meanwhile is never added to the old one.
            var part = $"{to}.{sum ?? length.ToString(CultureInfo.InvariantCulture)}{PartEnding}";
            ForgetOtherParts(to, part);
            run.Begin(File.Exists(part) ? new FileInfo(part).Length : 0, length);
            if (run.Done < length)
            {
                await FetchAsync(http, address, part, run, stop);
            }
            if (!Matches(part, length, sum))
            {
                File.Delete(part);
                run.Back(0);
                throw new InvalidDataException(damaged ? "The file came down damaged twice." : "The file came down damaged.");
            }
            File.Move(part, to, overwrite: true);
        }, failure =>
        {
            if (failure is not InvalidDataException)
            {
                return true;
            }
            var first = !damaged;
            damaged = true;
            return first;
        }, stop);
    }

    /// <summary>Sends a file up as what <paramref name="metadata"/> says it is, a Drive file as JSON.</summary>
    /// <param name="pdf">Read again from wherever Drive has got to, so it has to seek.</param>
    public async Task UploadAsync(string metadata, Stream pdf, UploadSession session, Action<TransferState> told, CancellationToken stop)
    {
        var run = new Run("to Drive", told, log);
        var length = pdf.Length;
        await KeepTryingAsync(run, async http =>
        {
            var address = session.Read(length);
            long? held = address is null ? null : await SendAsync(http, address, null, 0, length, session, stop);
            if (address is null || held is null)
            {
                address = await StartAsync(http, metadata, length, stop);
                session.Keep(length, address);
                held = 0;
            }
            run.Begin(held.Value, length);
            var buffer = new byte[Piece];
            while (run.Done < length)
            {
                pdf.Position = run.Done;
                var size = await pdf.ReadAtLeastAsync(buffer, (int)Math.Min(Piece, length - run.Done), throwOnEndOfStream: true, stop);
                var now = await SendAsync(http, address, buffer.AsMemory(0, size), run.Done, length, session, stop)
                    ?? throw new IOException("Drive let go of the upload.");
                if (now <= run.Done)
                {
                    throw new IOException("Drive kept nothing of the last piece.");
                }
                run.Reached(now);
            }
            session.Forget();
        }, _ => true, stop);
    }

    private async Task KeepTryingAsync(Run run, Func<HttpClient, Task> attempt, Func<Exception, bool> again, CancellationToken stop)
    {
        for (var stuck = 0; ;)
        {
            stop.ThrowIfCancellationRequested();
            var from = run.Done;
            try
            {
                using var http = await open(stop);
                await attempt(http);
                run.Finished();
                return;
            }
            catch (Exception failure) when (!stop.IsCancellationRequested)
            {
                stuck = run.Done > from ? 1 : stuck + 1;
                if (stuck > Waits.Length || failure is PhoneStorageException or DriveRefusedException { MayPass: false } || !again(failure) || !MayMend(failure))
                {
                    run.GaveUp(Word(failure));
                    throw;
                }
                var wait = TimeSpan.FromSeconds(Waits[stuck - 1]);
                run.Dropped(Word(failure), wait);
                await pause(wait, stop);
            }
        }
    }

    // A sign-in that needs the owner (an InvalidOperationException) isn't mended by waiting. Everything else here is the network, and is bounded.
    private static bool MayMend(Exception failure) =>
        failure is not (InvalidOperationException or FileNotFoundException);

    private static async Task<(long Length, string? Sum)> AboutAsync(HttpClient http, string address, CancellationToken stop)
    {
        using var answer = await http.GetAsync($"{address}?fields=size,md5Checksum", stop);
        await RefusedAsync(answer, stop);
        using var about = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(stop));
        var size = about.RootElement.TryGetProperty("size", out var said) ? said.GetString() : null;
        return (long.Parse(size ?? throw new InvalidDataException("Drive didn’t say how large the file is."), CultureInfo.InvariantCulture),
            about.RootElement.TryGetProperty("md5Checksum", out var sum) ? sum.GetString() : null);
    }

    private static async Task FetchAsync(HttpClient http, string address, string part, Run run, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, $"{address}?alt=media");
        if (run.Done > 0)
        {
            ask.Headers.Range = new RangeHeaderValue(run.Done, null);
        }
        using var answer = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop);
        if (answer.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            File.Delete(part);
            run.Back(0);
            throw new IOException("Drive has nothing after what is here.");
        }
        await RefusedAsync(answer, stop);
        if (answer.StatusCode != HttpStatusCode.PartialContent || answer.Content.Headers.ContentRange?.From != run.Done)
        {
            // All of it from the start, whatever was asked for.
            run.Back(0);
        }

        await using var from = await answer.Content.ReadAsStreamAsync(stop);
        await using var into = Kept(() => new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write));
        Kept(() => { into.SetLength(run.Done); return into.Seek(0, SeekOrigin.End); });
        var buffer = new byte[128 * 1024];
        while (await from.ReadAsync(buffer, stop) is > 0 and var size)
        {
            Kept(() => { into.Write(buffer, 0, size); into.Flush(); return size; });
            run.Reached(run.Done + size);
            stop.ThrowIfCancellationRequested();
        }
        if (run.Done < run.Total)
        {
            throw new IOException("Drive stopped before the end.");
        }
    }

    private static T Kept<T>(Func<T> write)
    {
        try
        {
            return write();
        }
        catch (IOException failure)
        {
            throw new PhoneStorageException(failure);
        }
    }

    private static bool Matches(string part, long length, string? sum)
    {
        using var file = File.OpenRead(part);
        return file.Length == length && (sum is null || string.Equals(Convert.ToHexString(MD5.HashData(file)), sum, StringComparison.OrdinalIgnoreCase));
    }

    private static void ForgetOtherParts(string to, string part)
    {
        foreach (var other in Directory.GetFiles(Path.GetDirectoryName(to)!, $"{Path.GetFileName(to)}*{PartEnding}").Where(other => other != part))
        {
            File.Delete(other);
        }
    }

    private static async Task<string> StartAsync(HttpClient http, string metadata, long length, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, Uploads)
        {
            Content = new StringContent(metadata, Encoding.UTF8, "application/json"),
        };
        ask.Headers.Add("X-Upload-Content-Type", "application/pdf");
        ask.Headers.Add("X-Upload-Content-Length", length.ToString(CultureInfo.InvariantCulture));
        using var answer = await http.SendAsync(ask, stop);
        await RefusedAsync(answer, stop);
        return answer.Headers.Location?.ToString() ?? throw new IOException("Drive didn’t say where to send the file.");
    }

    // Sends a piece, or asks how much is there when there is none to send. Returns how much Drive holds, or null when
    // it no longer knows the upload, which it forgets after a week.
    private static async Task<long?> SendAsync(
        HttpClient http, string address, ReadOnlyMemory<byte>? piece, long from, long length, UploadSession session, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Put, address) { Content = new ReadOnlyMemoryContent(piece ?? ReadOnlyMemory<byte>.Empty) };
        ask.Content.Headers.ContentRange = piece is { } sent ? new ContentRangeHeaderValue(from, from + sent.Length - 1, length) : new ContentRangeHeaderValue(length);
        using var answer = await http.SendAsync(ask, stop);
        if (answer.IsSuccessStatusCode)
        {
            return length;
        }
        if (answer.StatusCode == HttpStatusCode.PermanentRedirect)
        {
            return answer.Headers.TryGetValues("Range", out var held) && held.First().Split('-') is [_, var last]
                ? long.Parse(last, CultureInfo.InvariantCulture) + 1 : 0;
        }
        if (answer.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            session.Forget();
            return null;
        }
        await RefusedAsync(answer, stop);
        return null;
    }

    private static async Task RefusedAsync(HttpResponseMessage answer, CancellationToken stop)
    {
        if (!answer.IsSuccessStatusCode)
        {
            var reason = ReasonIn().Match(await answer.Content.ReadAsStringAsync(stop));
            throw new DriveRefusedException(answer.StatusCode, reason.Success ? reason.Groups[1].Value : null);
        }
    }

    // Drive's reasons are single words of its own ("storageQuotaExceeded"); the message beside one can name the file.
    [GeneratedRegex("\"reason\"\\s*:\\s*\"([A-Za-z_]{1,60})\"")]
    private static partial Regex ReasonIn();

    // Types only, or Drive's own status and reason: a message can hold an address.
    private static string Word(Exception failure)
    {
        if (failure is DriveRefusedException refused)
        {
            return $"{(int)refused.StatusCode!} {refused.Reason}".TrimEnd();
        }
        var types = new List<string>();
        for (var at = failure; at is not null; at = at.InnerException)
        {
            types.Add(at.GetType().Name);
        }
        return string.Join(" < ", types);
    }

    // One file's way, and what it says of itself.
    private sealed class Run(string way, Action<TransferState> told, Action<bool, string> log)
    {
        private const int Steps = 100;
        private const int Quarters = 4;
        private readonly Stopwatch took = Stopwatch.StartNew();
        private bool begun;
        private int drops;
        private long here;

        public long Done { get; private set; }

        public long Total { get; private set; }

        public void Begin(long done, long total)
        {
            (Done, Total) = (done, total);
            if (!begun)
            {
                (begun, here) = (true, done);
                log(false, PlateLogLines.TransferBegins(way, done, total));
            }
            told(new TransferState(Done, Total));
        }

        public void Back(long to) => Done = to;

        public void Reached(long done)
        {
            var before = Done;
            Done = done;
            if (done == Total || done * Steps / Total != before * Steps / Total)
            {
                told(new TransferState(Done, Total));
            }
            if (done < Total && done * Quarters / Total != before * Quarters / Total)
            {
                log(false, PlateLogLines.TransferReached(way, done, Total, took.Elapsed));
            }
        }

        public void Dropped(string why, TimeSpan wait)
        {
            drops++;
            log(true, PlateLogLines.TransferStopped(way, Done, Total, why, wait));
            told(new TransferState(Done, Total, Waiting: true));
        }

        public void GaveUp(string why) => log(true, PlateLogLines.TransferGaveUp(way, Done, Total, why, drops, took.Elapsed));

        public void Finished() => log(false, PlateLogLines.TransferDone(way, Total, here, took.Elapsed, drops));
    }
}
