namespace Storyworthtelling.Updates;

/// <summary>How an APK is fetched from the release.</summary>
public static class ApkDownload
{
    /// <summary>
    /// How long one APK may take to arrive whole. A client's ordinary 100 seconds is for a small request; an APK is tens of
    /// megabytes, and on a slow network it needs more. Under WorkManager's ten minutes, so a stalled one still ends in the run.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
}
