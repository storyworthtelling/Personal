namespace Codex.Infrastructure.Music;

/// <summary>
/// A seekable stream read a block at a time and the last few blocks kept. Android's audio extractor asks for a couple of
/// kilobytes at once, and each ask of a Drive file is its own request; this makes a song a handful of requests instead of
/// hundreds. <see cref="Failure"/> keeps what a read threw, since the extractor swallows it.
/// </summary>
public sealed class BlockStream(Stream inner, int blockSize = 256 * 1024, int kept = 6) : Stream
{
    private readonly LinkedList<(long Index, byte[] Bytes)> blocks = new();
    private long position;

    public Exception? Failure { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => inner.Length;

    public override long Position
    {
        get => position;
        set => position = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        // An ask bigger than a block, such as a cover inside a file's tags, is one read of its own rather than several blocks.
        if (count > blockSize && position < Length)
        {
            return Straight(buffer, offset, (int)Math.Min(count, Length - position));
        }

        var total = 0;
        while (total < count && position < Length)
        {
            var block = Block(position / blockSize);
            var from = (int)(position % blockSize);
            var take = Math.Min(count - total, block.Length - from);
            if (take <= 0)
            {
                break;
            }
            Array.Copy(block, from, buffer, offset + total, take);
            total += take;
            position += take;
        }
        return total;
    }

    private int Straight(byte[] buffer, int offset, int count)
    {
        try
        {
            inner.Seek(position, SeekOrigin.Begin);
            inner.ReadExactly(buffer, offset, count);
        }
        catch (Exception e)
        {
            Failure = e;
            throw;
        }

        position += count;
        return count;
    }

    private byte[] Block(long index)
    {
        for (var node = blocks.First; node is not null; node = node.Next)
        {
            if (node.Value.Index == index)
            {
                blocks.Remove(node);
                blocks.AddFirst(node);
                return node.Value.Bytes;
            }
        }

        var start = index * blockSize;
        var bytes = new byte[(int)Math.Min(blockSize, Length - start)];
        try
        {
            inner.Seek(start, SeekOrigin.Begin);
            inner.ReadExactly(bytes);
        }
        catch (Exception e)
        {
            Failure = e;
            throw;
        }

        blocks.AddFirst((index, bytes));
        if (blocks.Count > kept)
        {
            blocks.RemoveLast();
        }
        return bytes;
    }

    public override long Seek(long offset, SeekOrigin origin) => position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => position + offset,
        _ => Length + offset,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
