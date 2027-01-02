namespace Storyworthtelling.Remarkable;

/// <summary>
/// The limits every app's delivery shares (audit 01 §11). They lived in Folio alone: the others would read a
/// 173 MB report into memory (the Android HTTP stack keeps a second copy), run out, and send it again.
/// </summary>
public static class RemarkableLimits
{
    /// <summary>The most any app sends (owner's request, Jan 2027; it was the documented figure below).</summary>
    public const long MaxBytes = 300_000_000;

    /// <summary>
    /// What reMarkable documents for its web app and USB. Its own phone and desktop apps take more, and nothing says what the
    /// route used here does, so a larger file is tried and the cloud's own refusal is final.
    /// </summary>
    public const long DocumentedBytes = 100_000_000;

    /// <summary>The client timeout for every head: a large document over a phone's radio outlasts the 100-second default.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    /// <summary>The client timeout for one file: the whole of it is one request.</summary>
    public static TimeSpan TimeoutFor(long bytes) => bytes > DocumentedBytes ? TimeSpan.FromMinutes(30) : Timeout;

    /// <summary>Whether to send a file again after this many failures. Each try of a very large one costs all of it in data.</summary>
    public static bool WorthAnotherTry(long bytes, int failures) => bytes <= DocumentedBytes || failures < 2;

    /// <summary>The refusal for a file of this size, or null when the tablet takes it. Call it before reading the file.</summary>
    public static RemarkableRefusedException? TooLarge(long bytes) =>
        bytes > MaxBytes ? new RemarkableRefusedException(RemarkableRefusal.TooLarge, bytes) : null;
}

/// <summary>Why a document will not reach the tablet however often it is sent.</summary>
public enum RemarkableRefusal
{
    TooLarge,
    OutOfMemory,

    /// <summary>The cloud itself said the file is too large (HTTP 413).</summary>
    CloudTooLarge,
}

/// <summary>
/// A delivery that is final, not a failure to retry: the same file is the same size, and in the same heap it runs
/// out of memory again, filling the heap further each time first. Callers settle without the tablet and keep
/// <see cref="Sentence"/> for the owner.
/// </summary>
public sealed class RemarkableRefusedException(RemarkableRefusal reason, long bytes, Exception? inner = null)
    : Exception(Describe(reason, bytes), inner)
{
    public RemarkableRefusal Reason { get; } = reason;
    public long Bytes { get; } = bytes;

    /// <summary>The reason in plain words, without a leading capital or a full stop, so a caller can frame it.</summary>
    public string Sentence => Describe(Reason, Bytes);

    private static string Describe(RemarkableRefusal reason, long bytes) => reason switch
    {
        RemarkableRefusal.TooLarge =>
            $"the PDF is {bytes / 1_000_000.0:0} MB, over the tablet’s {RemarkableLimits.MaxBytes / 1_000_000.0:0} MB limit",
        RemarkableRefusal.CloudTooLarge => $"the reMarkable’s cloud won’t take a PDF this large ({bytes / 1_000_000.0:0} MB)",
        _ => $"the phone ran out of memory sending it ({bytes / 1_000_000.0:0} MB)",
    };
}
