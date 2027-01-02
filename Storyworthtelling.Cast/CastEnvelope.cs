using System.Text;

namespace Storyworthtelling.Cast;

/// <summary>
/// One message between Score and a speaker: who from, who to, what about, and JSON. On the wire it is a protobuf
/// (<c>CastMessage</c> in Chromium's cast_channel.proto) behind its length in four bytes, small enough to write by hand.
/// </summary>
internal sealed record CastEnvelope(string From, string To, string About, string Json)
{
    private const int Longest = 1 << 20;

    // Field number and wire type, as protobuf writes them in one byte.
    private const byte Version = 0x08, Source = 0x12, Destination = 0x1A, Namespace = 0x22, PayloadKind = 0x28, Text = 0x32;

    public byte[] Write()
    {
        using var body = new MemoryStream();
        body.Write([Version, 0]);
        Put(body, Source, From);
        Put(body, Destination, To);
        Put(body, Namespace, About);
        body.Write([PayloadKind, 0]);
        Put(body, Text, Json);
        var length = (int)body.Length;
        return [(byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length, .. body.ToArray()];
    }

    /// <summary>The next message, or null once the other end has closed.</summary>
    public static async Task<CastEnvelope?> ReadAsync(Stream stream, CancellationToken cancellation)
    {
        var head = new byte[4];
        if (await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellation) < head.Length)
        {
            return null;
        }

        var length = (head[0] << 24) | (head[1] << 16) | (head[2] << 8) | head[3];
        if (length is < 0 or > Longest)
        {
            throw new InvalidDataException("The speaker sent a message of an impossible length.");
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body, cancellation);
        return Parse(body);
    }

    internal static CastEnvelope Parse(ReadOnlySpan<byte> body)
    {
        string from = string.Empty, to = string.Empty, about = string.Empty, json = string.Empty;
        var at = 0;
        while (at < body.Length)
        {
            var tag = Number(body, ref at);
            switch (tag & 7)
            {
                case 0:
                    Number(body, ref at);
                    break;
                case 2:
                    var length = (int)Number(body, ref at);
                    if (length < 0 || length > body.Length - at)
                    {
                        throw new InvalidDataException("The speaker sent a message cut short.");
                    }

                    var value = body.Slice(at, length);
                    at += length;
                    switch (tag)
                    {
                        case Source: from = Encoding.UTF8.GetString(value); break;
                        case Destination: to = Encoding.UTF8.GetString(value); break;
                        case Namespace: about = Encoding.UTF8.GetString(value); break;
                        case Text: json = Encoding.UTF8.GetString(value); break;
                    }

                    break;
                default:
                    throw new InvalidDataException("The speaker sent a message Score can’t read.");
            }
        }

        return new(from, to, about, json);
    }

    private static void Put(MemoryStream body, byte tag, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        body.WriteByte(tag);
        var left = (uint)bytes.Length;
        while (left >= 0x80)
        {
            body.WriteByte((byte)(left | 0x80));
            left >>= 7;
        }

        body.WriteByte((byte)left);
        body.Write(bytes);
    }

    private static ulong Number(ReadOnlySpan<byte> body, ref int at)
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (at >= body.Length)
            {
                throw new InvalidDataException("The speaker sent a message cut short.");
            }

            var next = body[at++];
            value |= (ulong)(next & 0x7F) << shift;
            if ((next & 0x80) == 0)
            {
                return value;
            }
        }

        throw new InvalidDataException("The speaker sent a number Score can’t read.");
    }
}
