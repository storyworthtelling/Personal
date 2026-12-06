using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>A held session read back: what opening it came to, and the session when it opened (<see cref="HeldOpenings"/>).</summary>
internal sealed record HeldRead(HeldOpening Opening, BeatSession? Session);

/// <summary>
/// The finished sessions waiting for Constitution to keep them (P14 D3, A29): the one Body record the watch holds, and only
/// until the phone says <c>kept</c>. Each is the contract's own encoding (<see cref="BeatCodec"/>), sealed with AES-GCM under a
/// key the platform keystore holds and never hands out (<see cref="WatchIdentity.BeatPendingSealAlias"/>), one file per
/// session in the app's own files (<see cref="WatchIdentity.BeatPendingFolder"/>), so a session outlives the process and a
/// copy of the files without the watch's keystore reads as nothing. A file that can never open (its key gone with a reset of
/// the keystore, or damaged) is reported as unopenable and let go by the caller; one that didn't open for a reason that may pass
/// is kept (<see cref="HeldOpenings"/>). Every call is file work: never on the main thread.
/// </summary>
internal sealed class PendingSessions
{
    private const string Store = "AndroidKeyStore"; // not copy: the platform keystore's provider name
    private const string Transformation = "AES/GCM/NoPadding"; // not copy: the JCA name of the seal's cipher
    private const string Suffix = ".sealed"; // not copy: a file name's ending
    private const int TagBits = 128;

    private static readonly object Gate = new();

    // The sessions handed to the hand-back whole, in memory: a checkpoint of one is never written again (release D fix round,
    // part 2), so a slow checkpoint can't land after the finished session and be handed back as a second, stopped copy.
    private static readonly HashSet<string> FinishedIds = new(StringComparer.Ordinal);

    public static PendingSessions Shared { get; } = new();

    /// <summary>Seals and writes a session down, replacing any copy of the same id.</summary>
    public void Put(Context context, BeatSession session) => Write(context, session, Suffix, false);

    /// <summary>
    /// Seals and writes down a live session's checkpoint (release D fix round, part 2): the session as it would stand were it
    /// stopped now, under its own id and <see cref="WatchIdentity.BeatCheckpointSuffix"/>, so it is never mistaken for a finished
    /// session until the hand-back promotes it. Skipped once the session was finished.
    /// </summary>
    public void PutCheckpoint(Context context, BeatSession checkpoint) => Write(context, checkpoint, WatchIdentity.BeatCheckpointSuffix, true);

    /// <summary>The session is finished and goes to the hand-back whole: no checkpoint of it is written after this.</summary>
    public void Finished(string id)
    {
        lock (Gate)
        {
            FinishedIds.Add(id);
        }
    }

    /// <summary>Every checkpoint's id.</summary>
    public IReadOnlyList<string> CheckpointIds(Context context)
    {
        lock (Gate)
        {
            var folder = Folder(context);
            if (!Directory.Exists(folder))
            {
                return [];
            }
            return Directory.EnumerateFiles(folder, "*" + WatchIdentity.BeatCheckpointSuffix)
                .Select(path => Path.GetFileName(path)[..^WatchIdentity.BeatCheckpointSuffix.Length])
                .Order(StringComparer.Ordinal)
                .ToList();
        }
    }

    /// <summary>
    /// A checkpoint with no live session behind it becomes the held session it is, under the same id, and is handed back as one.
    /// When a finished copy is already held, the checkpoint is let go instead. Called by the hand-back alone.
    /// </summary>
    public void Promote(Context context, string id)
    {
        lock (Gate)
        {
            var checkpoint = Path.Combine(Folder(context), id + WatchIdentity.BeatCheckpointSuffix);
            var held = Path.Combine(Folder(context), id + Suffix);
            if (!File.Exists(checkpoint))
            {
                return;
            }
            if (File.Exists(held))
            {
                File.Delete(checkpoint);
                return;
            }
            File.Move(checkpoint, held);
        }
    }

    /// <summary>Deletes a session's checkpoint. Called by the hand-back alone.</summary>
    public void RemoveCheckpoint(Context context, string id)
    {
        lock (Gate)
        {
            var path = Path.Combine(Folder(context), id + WatchIdentity.BeatCheckpointSuffix);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private void Write(Context context, BeatSession session, string suffix, bool checkpoint)
    {
        var plain = BeatCodec.Encode(session);
        var cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(CipherMode.EncryptMode, Key());
        var nonce = cipher.GetIV()!;
        var sealedBytes = cipher.DoFinal(plain)!;

        var file = new byte[1 + nonce.Length + sealedBytes.Length];
        file[0] = (byte)nonce.Length;
        nonce.CopyTo(file, 1);
        sealedBytes.CopyTo(file, 1 + nonce.Length);

        lock (Gate)
        {
            if (checkpoint && FinishedIds.Contains(session.Id))
            {
                return;
            }
            var folder = Folder(context);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, session.Id + suffix);
            var writing = path + ".part";
            File.WriteAllBytes(writing, file);
            File.Move(writing, path, overwrite: true);
        }
    }

    /// <summary>Every held session's id, oldest first.</summary>
    public IReadOnlyList<string> Held(Context context)
    {
        lock (Gate)
        {
            var folder = Folder(context);
            if (!Directory.Exists(folder))
            {
                return [];
            }
            return Directory.EnumerateFiles(folder, "*" + Suffix)
                .Select(path => new FileInfo(path))
                .OrderBy(info => info.LastWriteTimeUtc)
                .ThenBy(info => info.Name, StringComparer.Ordinal)
                .Select(info => info.Name[..^Suffix.Length])
                .Where(BeatIds.IsAct)
                .ToList();
        }
    }

    /// <summary>
    /// A held session, or why not (<see cref="HeldOpenings"/>, release D fix round): unopenable only when its seal refused it, its key
    /// is gone for good, the file is cut short, or it opened and isn't a session; any other failure is <see cref="HeldOpening.NotNow"/>
    /// and the file stays for the next try.
    /// </summary>
    public HeldRead Open(Context context, string id)
    {
        byte[] file;
        lock (Gate)
        {
            var path = Path.Combine(Folder(context), id + Suffix);
            if (!File.Exists(path))
            {
                return new HeldRead(HeldOpening.NotNow, null);
            }
            file = File.ReadAllBytes(path);
        }

        if (file.Length < 2 || file[0] == 0 || file.Length <= 1 + file[0])
        {
            // Cut short: no key will ever open it.
            return new HeldRead(HeldOpening.Unopenable, null);
        }
        try
        {
            var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, Key(), new GCMParameterSpec(TagBits, file[1..(1 + file[0])]));
            var plain = cipher.DoFinal(file[(1 + file[0])..])!;
            var session = BeatCodec.Decode(WatchIdentity.BeatSessionPath, plain).Message as BeatSession;
            return new HeldRead(HeldOpenings.Decoded(session is not null), session);
        }
        catch (Java.Lang.Exception failure)
        {
            // By its type: a refused seal or a key gone for good is let go; a keystore that stumbled is tried again later.
            BeatLog.Quiet("BEAT a held session wouldn’t open", failure);
            return new HeldRead(HeldOpenings.Failed(failure.GetType().Name), null);
        }
    }

    /// <summary>Deletes a held session's file. Called by the hand-back alone (A29).</summary>
    public void Remove(Context context, string id)
    {
        lock (Gate)
        {
            var path = Path.Combine(Folder(context), id + Suffix);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    private static string Folder(Context context) => Path.Combine(context.FilesDir!.AbsolutePath, WatchIdentity.BeatPendingFolder);

    private static IKey Key()
    {
        lock (Gate)
        {
            var store = KeyStore.GetInstance(Store)!;
            store.Load(null);
            if (store.GetKey(WatchIdentity.BeatPendingSealAlias, null) is { } kept)
            {
                return kept;
            }

            var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
            generator.Init(new KeyGenParameterSpec.Builder(WatchIdentity.BeatPendingSealAlias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .Build());
            return generator.GenerateKey()!;
        }
    }
}
