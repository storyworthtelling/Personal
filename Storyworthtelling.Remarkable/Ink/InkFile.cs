using System.Buffers.Binary;
using System.Text;

namespace Storyworthtelling.Remarkable.Ink;

/// <summary>
/// The ink on a page couldn't be read or placed. It is said rather than passed over: the page without its ink reads as one
/// nobody wrote on. The message names shapes and counts only, never anything written.
/// </summary>
public sealed class InkUnreadableException(string message, Exception? inner = null) : Exception(message, inner);

public readonly record struct InkColor(byte R, byte G, byte B);

public readonly record struct InkPoint(float X, float Y);

/// <summary>One stroke, in the tablet's units: x from the middle of the page, y from its top.</summary>
public sealed record InkStroke(IReadOnlyList<InkPoint> Points, float Width, InkColor Color, bool IsHighlighter);

/// <summary>A stretch of printed words marked with the highlighter, which the tablet keeps as boxes rather than a stroke.</summary>
public sealed record InkHighlight(double X, double Y, double Width, double Height, InkColor Color);

public sealed record InkPage(IReadOnlyList<InkStroke> Strokes, IReadOnlyList<InkHighlight> Highlights);

/// <summary>
/// A page's ink file (<c>.rm</c>, version 6, what every current tablet writes): a header, then blocks, of which only strokes
/// and highlights are read. The layout is the published one (the rmscene and rmapi projects). Strict about what it does
/// read: a block cut short, or a field where another was expected, refuses the whole file.
/// </summary>
public static class InkFile
{
    private const string Header = "reMarkable .lines file, version=6";
    private const int HeaderLength = 43;
    private const byte HighlightBlock = 3;
    private const byte StrokeBlock = 5;
    private const byte HighlightValue = 1;
    private const byte StrokeValue = 3;

    // The low four bits of a field's tag say what follows it.
    private const uint Id = 0xF;
    private const uint Length = 0xC;
    private const uint EightBytes = 0x8;
    private const uint FourBytes = 0x4;

    public static InkPage Read(byte[] file)
    {
        if (file.Length < HeaderLength || !Encoding.ASCII.GetString(file, 0, HeaderLength).StartsWith(Header, StringComparison.Ordinal))
        {
            throw new InkUnreadableException("the ink file is not version 6");
        }

        var strokes = new List<InkStroke>();
        var highlights = new List<InkHighlight>();
        var cursor = new Cursor(file, HeaderLength, file.Length);
        while (!cursor.AtEnd)
        {
            var length = cursor.Count();
            cursor.Skip(2); // unused, and the oldest version that can read it
            var version = cursor.Byte();
            var type = cursor.Byte();
            var block = cursor.Part(length);
            if (type == StrokeBlock && ReadStroke(block, version) is { } stroke)
            {
                strokes.Add(stroke);
            }
            else if (type == HighlightBlock)
            {
                highlights.AddRange(ReadHighlights(block));
            }
        }

        return new InkPage(strokes, highlights);
    }

    // What a block holds, after the ids that place it among the others; null once it has been erased.
    private static Cursor? Value(Cursor block, byte kind)
    {
        for (uint index = 1; index <= 4; index++)
        {
            block.Expect(index, Id);
            block.SkipId();
        }

        block.Expect(5, FourBytes);
        if (block.UInt32() > 0 || !block.TryTag(6, Length))
        {
            return null;
        }

        var value = block.Part(block.Count());
        return value.Byte() == kind ? value : null;
    }

    private static InkStroke? ReadStroke(Cursor block, byte version)
    {
        if (Value(block, StrokeValue) is not { } value)
        {
            return null;
        }

        value.Expect(1, FourBytes);
        var tool = value.UInt32();
        value.Expect(2, FourBytes);
        var color = value.UInt32();
        value.Expect(3, EightBytes); // thickness
        value.Skip(8);
        value.Expect(4, FourBytes); // starting length
        value.Skip(4);
        value.Expect(5, Length);
        var data = value.Part(value.Count());

        var points = new List<InkPoint>();
        var widths = 0f;
        while (!data.AtEnd)
        {
            points.Add(new InkPoint(data.Single(), data.Single()));
            if (version >= 2)
            {
                data.Skip(2); // speed
                widths += data.UInt16() / 4f;
                data.Skip(2); // direction, pressure
            }
            else
            {
                data.Skip(8); // speed, direction
                widths += data.Single();
                data.Skip(4); // pressure
            }
        }

        value.Expect(6, Id);
        value.SkipId();
        if (value.TryTag(7, Id))
        {
            value.SkipId();
        }

        var own = value.TryTag(8, FourBytes) ? value.UInt32() : (uint?)null;
        var isEraser = tool is 6 or 8;
        return isEraser || points.Count == 0
            ? null
            : new InkStroke(points, widths / points.Count, ColorOf(color, own), IsHighlighter: tool is 5 or 18 or 23);
    }

    private static IEnumerable<InkHighlight> ReadHighlights(Cursor block)
    {
        if (Value(block, HighlightValue) is not { } value)
        {
            return [];
        }

        // Where the words start and how many there are: only older files say.
        for (uint index = 2; index <= 3; index++)
        {
            if (value.TryTag(index, FourBytes))
            {
                value.Skip(4);
            }
        }

        value.Expect(4, FourBytes);
        var color = value.UInt32();
        value.Expect(5, Length); // the words themselves, which the page already prints
        value.Skip(value.Count());
        value.Expect(6, Length);
        var data = value.Part(value.Count());
        var boxes = new List<(double X, double Y, double Width, double Height)>();
        for (var left = data.VarUInt(); left > 0; left--)
        {
            boxes.Add((data.Double(), data.Double(), data.Double(), data.Double()));
        }

        var shade = ColorOf(color, value.TryTag(10, FourBytes) ? value.UInt32() : null);
        return boxes.Select(box => new InkHighlight(box.X, box.Y, box.Width, box.Height, shade));
    }

    // A color it does not know is drawn in black: a mark in the wrong color is still a mark.
    private static InkColor ColorOf(uint id, uint? own) => own is { } packed
        ? new InkColor((byte)(packed >> 16), (byte)(packed >> 8), (byte)packed)
        : id switch
        {
            1 => new InkColor(144, 144, 144),
            2 => new InkColor(255, 255, 255),
            3 or 9 => new InkColor(251, 247, 25),
            4 => new InkColor(0, 255, 0),
            5 => new InkColor(255, 192, 203),
            6 => new InkColor(78, 105, 201),
            7 => new InkColor(179, 62, 57),
            8 => new InkColor(125, 125, 125),
            10 => new InkColor(161, 216, 125),
            11 => new InkColor(139, 208, 229),
            12 => new InkColor(183, 130, 205),
            13 => new InkColor(247, 232, 81),
            _ => new InkColor(0, 0, 0),
        };

    // A stretch of the file read from its front; reading past its end refuses the file.
    private sealed class Cursor(byte[] file, int start, int end)
    {
        private int position = start;

        public bool AtEnd => position >= end;

        public void Skip(int count) => Take(count);

        public Cursor Part(int length)
        {
            Take(length);
            return new Cursor(file, position - length, position);
        }

        public byte Byte() => Take(1)[0];

        public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

        public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

        public float Single() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

        public double Double() => BinaryPrimitives.ReadDoubleLittleEndian(Take(8));

        public int Count() => UInt32() is var count && count <= int.MaxValue ? (int)count : throw Cut();

        public uint VarUInt()
        {
            uint value = 0;
            for (var shift = 0; shift < 35; shift += 7)
            {
                var part = Byte();
                value |= (uint)(part & 0x7F) << shift;
                if ((part & 0x80) == 0)
                {
                    return value;
                }
            }

            throw new InkUnreadableException("the ink file holds a number that never ends");
        }

        public void SkipId()
        {
            Skip(1);
            // The second half of an id can be longer than 32 bits, and its value is never needed.
            while ((Byte() & 0x80) != 0)
            {
            }
        }

        public bool TryTag(uint index, uint kind)
        {
            if (AtEnd)
            {
                return false;
            }

            var before = position;
            if (VarUInt() == ((index << 4) | kind))
            {
                return true;
            }

            position = before;
            return false;
        }

        public void Expect(uint index, uint kind)
        {
            if (!TryTag(index, kind))
            {
                throw new InkUnreadableException($"the ink file has no field {index} where one was expected");
            }
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || count > end - position)
            {
                throw Cut();
            }

            position += count;
            return file.AsSpan(position - count, count);
        }

        private static InkUnreadableException Cut() => new("the ink file is cut short");
    }
}
