using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Storyworthtelling.Things;

/// <summary>The commands this app uses of the many a Tuya device knows.</summary>
internal static class TuyaCommand
{
    public const uint StartSession = 3;
    public const uint SessionAnswer = 4;
    public const uint FinishSession = 5;
    public const uint Control = 7;
    public const uint Status = 8;
    public const uint Query = 10;
    public const uint ControlNew = 13;
    public const uint QueryNew = 16;
}

/// <summary>One message to or from a Tuya device, opened.</summary>
internal sealed record TuyaFrame(uint Sequence, uint Command, byte[] Payload, uint Code = 0);

/// <summary>
/// How a Tuya device's messages are wrapped. Three ways are in use: up to 3.3 the words are encrypted and the frame ends in a
/// checksum; 3.4 encrypts the header too and ends in a keyed hash; 3.5 has a frame of its own, sealed with GCM.
/// </summary>
internal static class TuyaWire
{
    private const uint OldStart = 0x000055AA;
    private const uint OldEnd = 0x0000AA55;
    private const uint NewStart = 0x00006699;
    private const uint NewEnd = 0x00009966;
    private const int OldHeader = 16;
    private const int NewHeader = 18;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    /// <summary>More than any plug or light says; a length past it is a broken stream, not a message.</summary>
    private const int MostPayload = 64 * 1024;

    /// <summary>Queries and the session's own messages go without the version in front.</summary>
    private static bool SaysVersion(uint command) => command is TuyaCommand.Control or TuyaCommand.ControlNew or TuyaCommand.Status;

    public static byte[] Pack(string version, byte[] key, uint sequence, uint command, ReadOnlySpan<byte> words, byte[]? nonce = null)
    {
        var named = SaysVersion(command) ? [.. VersionHeader(version), .. words] : words.ToArray();
        return version switch
        {
            "3.5" => PackNew(key, sequence, command, named, nonce ?? RandomNumberGenerator.GetBytes(NonceSize)),
            "3.4" => PackOld(sequence, command, Encrypt(key, named), key),
            _ => PackOld(sequence, command,
                SaysVersion(command) ? [.. VersionHeader(version), .. Encrypt(key, words)] : Encrypt(key, words), null),
        };
    }

    /// <summary>How long the message at the front of <paramref name="bytes"/> is, or null until enough of it is here.</summary>
    public static int? Length(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < NewHeader)
        {
            return null;
        }

        var start = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        var length = start switch
        {
            OldStart => OldHeader + (long)BinaryPrimitives.ReadUInt32BigEndian(bytes[12..]),
            NewStart => NewHeader + (long)BinaryPrimitives.ReadUInt32BigEndian(bytes[14..]) + sizeof(uint),
            _ => throw new InvalidDataException("This isn’t a Tuya message."),
        };
        return length <= MostPayload ? (int)length : throw new InvalidDataException("A Tuya message claims to be too long.");
    }

    /// <summary>Opens a whole message from a device, or null when the key doesn't fit it.</summary>
    public static TuyaFrame? Open(string version, byte[] key, ReadOnlySpan<byte> bytes)
    {
        try
        {
            return BinaryPrimitives.ReadUInt32BigEndian(bytes) == NewStart ? OpenNew(key, bytes) : OpenOld(version, key, bytes);
        }
        catch (Exception broken) when (broken is CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    public static byte[] Encrypt(byte[] key, ReadOnlySpan<byte> words)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptEcb(words, PaddingMode.PKCS7);
    }

    public static byte[] Decrypt(byte[] key, ReadOnlySpan<byte> words)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptEcb(words, PaddingMode.PKCS7);
    }

    /// <summary>The key both ends use once each has sent its half.</summary>
    public static byte[] SessionKey(string version, byte[] key, ReadOnlySpan<byte> mine, ReadOnlySpan<byte> theirs)
    {
        var mixed = new byte[16];
        for (var at = 0; at < mixed.Length; at++)
        {
            mixed[at] = (byte)(mine[at] ^ theirs[at]);
        }

        if (version == "3.5")
        {
            var sealedKey = new byte[16];
            using var gcm = new AesGcm(key, TagSize);
            gcm.Encrypt(mine[..NonceSize], mixed, sealedKey, new byte[TagSize]);
            return sealedKey;
        }

        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptEcb(mixed, PaddingMode.None);
    }

    private static byte[] VersionHeader(string version) => [.. System.Text.Encoding.ASCII.GetBytes(version), .. new byte[12]];

    private static byte[] PackOld(uint sequence, uint command, byte[] body, byte[]? hashKey)
    {
        var tail = (hashKey is null ? sizeof(uint) : HMACSHA256.HashSizeInBytes) + sizeof(uint);
        var bytes = new byte[OldHeader + body.Length + tail];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, OldStart);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), command);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), (uint)(body.Length + tail));
        body.CopyTo(bytes, OldHeader);
        var said = bytes.AsSpan(0, OldHeader + body.Length);
        if (hashKey is null)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(said.Length), Checksum(said));
        }
        else
        {
            HMACSHA256.HashData(hashKey, said).CopyTo(bytes, said.Length);
        }

        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(bytes.Length - 4), OldEnd);
        return bytes;
    }

    internal static byte[] PackNew(byte[] key, uint sequence, uint command, byte[] words, byte[] nonce)
    {
        var bytes = new byte[NewHeader + NonceSize + words.Length + TagSize + sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, NewStart);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(6), sequence);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(10), command);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(14), (uint)(NonceSize + words.Length + TagSize));
        nonce.CopyTo(bytes, NewHeader);
        var body = NewHeader + NonceSize;
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, words, bytes.AsSpan(body, words.Length), bytes.AsSpan(body + words.Length, TagSize), bytes.AsSpan(4, NewHeader - 4));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(bytes.Length - 4), NewEnd);
        return bytes;
    }

    private static TuyaFrame? OpenOld(string version, byte[] key, ReadOnlySpan<byte> bytes)
    {
        var hashed = version == "3.4";
        var tail = (hashed ? HMACSHA256.HashSizeInBytes : sizeof(uint)) + sizeof(uint);
        if (bytes.Length < OldHeader + sizeof(uint) + tail)
        {
            return null;
        }

        var said = bytes[..^tail];
        var right = hashed
            ? CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, said), bytes[said.Length..^4])
            : BinaryPrimitives.ReadUInt32BigEndian(bytes[said.Length..]) == Checksum(said);
        if (!right)
        {
            return null;
        }

        var body = said[(OldHeader + sizeof(uint))..];
        if (!hashed)
        {
            body = WithoutVersion(body);
        }

        var words = body.Length == 0 ? [] : body[0] == (byte)'{' ? body.ToArray() : Decrypt(key, body);
        return new TuyaFrame(
            BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]),
            WithoutVersion(words).ToArray(),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[OldHeader..]));
    }

    private static TuyaFrame? OpenNew(byte[] key, ReadOnlySpan<byte> bytes)
    {
        var body = bytes[NewHeader..^4];
        if (body.Length < NonceSize + TagSize)
        {
            return null;
        }

        var words = new byte[body.Length - NonceSize - TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Decrypt(body[..NonceSize], body[NonceSize..^TagSize], body[^TagSize..], words, bytes[4..NewHeader]);

        // A device's answer leads with a code of four bytes; what is sent to one doesn't.
        ReadOnlySpan<byte> rest = words;
        uint code = 0;
        if (rest.Length >= sizeof(uint) && rest[0] == 0 && rest[1] == 0)
        {
            code = BinaryPrimitives.ReadUInt32BigEndian(rest);
            rest = rest[sizeof(uint)..];
        }

        return new TuyaFrame(
            BinaryPrimitives.ReadUInt32BigEndian(bytes[6..]),
            BinaryPrimitives.ReadUInt32BigEndian(bytes[10..]),
            WithoutVersion(rest).ToArray(),
            code);
    }

    private static ReadOnlySpan<byte> WithoutVersion(ReadOnlySpan<byte> words) =>
        words.Length >= 15 && words[0] == (byte)'3' && words[1] == (byte)'.' ? words[15..] : words;

    internal static uint Checksum(ReadOnlySpan<byte> bytes)
    {
        var sum = uint.MaxValue;
        foreach (var one in bytes)
        {
            sum ^= one;
            for (var bit = 0; bit < 8; bit++)
            {
                sum = (sum & 1) == 0 ? sum >> 1 : (sum >> 1) ^ 0xEDB88320;
            }
        }

        return ~sum;
    }
}
