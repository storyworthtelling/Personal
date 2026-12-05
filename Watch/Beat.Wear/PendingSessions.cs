using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The finished sessions waiting for Constitution to keep them (P14 D3, A29): the one Body record the watch holds, and only
/// until the phone says <c>kept</c>. Each is the contract's own encoding (<see cref="BeatCodec"/>), sealed with AES-GCM under a
/// key the platform keystore holds and never hands out (<see cref="WatchIdentity.BeatPendingSealAlias"/>), one file per
/// session in the app's own files (<see cref="WatchIdentity.BeatPendingFolder"/>), so a session outlives the process and a
/// copy of the files without the watch's keystore reads as nothing. A file that will not open (its key gone with a reset of
/// the keystore, or damaged) is reported as unopenable and let go by the caller. Every call is file work: never on the main
/// thread.
/// </summary>
internal sealed class PendingSessions
{
    private const string Store = "AndroidKeyStore"; // not copy: the platform keystore's provider name
    private const string Transformation = "AES/GCM/NoPadding"; // not copy: the JCA name of the seal's cipher
    private const string Suffix = ".sealed"; // not copy: a file name's ending
    private const int TagBits = 128;

    private static readonly object Gate = new();

    public static PendingSessions Shared { get; } = new();

    /// <summary>Seals and writes a session down, replacing any copy of the same id.</summary>
    public void Put(Context context, BeatSession session)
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
            var folder = Folder(context);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, session.Id + Suffix);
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

    /// <summary>A held session, or null when it will not open or read.</summary>
    public BeatSession? Open(Context context, string id)
    {
        byte[] file;
        lock (Gate)
        {
            var path = Path.Combine(Folder(context), id + Suffix);
            if (!File.Exists(path))
            {
                return null;
            }
            file = File.ReadAllBytes(path);
        }

        if (file.Length < 2 || file[0] == 0 || file.Length <= 1 + file[0])
        {
            return null;
        }
        try
        {
            var cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, Key(), new GCMParameterSpec(TagBits, file[1..(1 + file[0])]));
            var plain = cipher.DoFinal(file[(1 + file[0])..])!;
            return BeatCodec.Decode(WatchIdentity.BeatSessionPath, plain).Message as BeatSession;
        }
        catch (Java.Lang.Exception failure)
        {
            // The key no longer opens it (a keystore reset) or the file is damaged: the caller lets it go.
            BeatLog.Quiet("BEAT a held session wouldn’t open", failure);
            return null;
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
