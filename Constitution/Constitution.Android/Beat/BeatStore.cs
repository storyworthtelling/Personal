using Android.Content;
using Constitution.Infrastructure.Beat;

namespace Constitution.Beat;

/// <summary>Where the wrist's kept sessions live (P14 D2): one file in the app's no-backup folder, so Auto Backup never carries it off.</summary>
internal static class BeatStore
{
    /// <summary>The kept sessions' file name. Frozen: a rename leaves the sessions already kept unread.</summary>
    public const string FileName = "beat-sessions.json";  // not copy: a file name

    public static IBeatSessionStore Of(Context context)
    {
        var appContext = context.ApplicationContext ?? context;
        var root = appContext.NoBackupFilesDir?.AbsolutePath
            ?? throw new InvalidOperationException("The app has no private files folder to keep the wrist’s sessions in.");
        return new FileBeatSessions(Path.Combine(root, FileName));
    }
}
