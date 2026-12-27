using System.Net;
using Storyworthtelling.Voice.Secrets;
using Xunit;
using MemoryDrive = Storyworthtelling.Voice.Tests.Secrets.SealedDriveFileTests.MemoryDrive;

namespace Storyworthtelling.Voice.Tests.Secrets;

/// <summary>
/// A sealed file's backup failed every day with only "Drive could not read the file" in the log: the downloader's
/// own failure rides inside that IOException, and the detail named only the outer exception, so the cause (a refused
/// token, a server error, a timeout) never reached the log (log loop, week of 2026-12-20). The detail now names the
/// inner exceptions' types and any HTTP status, never their messages.
/// </summary>
public class SealedFailureCauseTests
{
    private const string Key = "invented passphrase for tests";

    private static IOException Wrapped(Exception inner) => new("Drive could not read the file.", inner);

    [Fact]
    public async Task AnUnreachableReadNamesTheCauseAndItsStatus()
    {
        var drive = new MemoryDrive
        {
            Content = VaultEnvelope.Write("{}", Key),
            FailReads = true,
            ReadFailure = Wrapped(new HttpRequestException("invented inner words", null, HttpStatusCode.ServiceUnavailable)),
        };

        var read = await new SealedDriveFile(drive).ReadAsync(Key, default);

        Assert.Equal(SealedReadStatus.Unreachable, read.Status);
        Assert.Contains("HttpRequestException", read.Detail);
        Assert.Contains("503", read.Detail);
        Assert.DoesNotContain("invented inner words", read.Detail);
    }

    [Fact]
    public async Task AGoogleRefusalIsNamedByItsStatus()
    {
        var drive = new MemoryDrive
        {
            Content = VaultEnvelope.Write("{}", Key),
            FailReads = true,
            ReadFailure = Wrapped(new Google.GoogleApiException("drive", "invented refusal") { HttpStatusCode = HttpStatusCode.Forbidden }),
        };

        var read = await new SealedDriveFile(drive).ReadAsync(Key, default);

        Assert.Contains("GoogleApiException", read.Detail);
        Assert.Contains("403", read.Detail);
        Assert.DoesNotContain("invented refusal", read.Detail);
    }

    [Fact]
    public async Task AWriteThatCannotBeReadBackNamesTheCause()
    {
        var drive = new MemoryDrive();
        var file = new SealedDriveFile(drive);
        var read = await file.ReadAsync(Key, default);
        drive.FailReadsAfterWrite = true;
        drive.ReadFailure = Wrapped(new TaskCanceledException("invented timeout"));

        var written = await file.WriteAsync("{}", Key, read, SealedWriteOptions.Default, default);

        Assert.Equal(SealedWriteOutcome.Unverified, written.Outcome);
        Assert.Contains("TaskCanceledException", written.Detail);
        Assert.IsType<TaskCanceledException>(written.Error?.InnerException);
        Assert.DoesNotContain("invented timeout", written.Detail);
    }
}
