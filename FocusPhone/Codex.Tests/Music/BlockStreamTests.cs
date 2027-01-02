using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

public class BlockStreamTests
{
    private static readonly byte[] Song = [.. Enumerable.Range(0, 1_000).Select(i => (byte)(i * 7))];

    [Fact]
    public void SmallReadsAcrossTheWholeFileAreAFewReadsOfTheSource()
    {
        var source = new Counting(Song);
        using var stream = new BlockStream(source, blockSize: 256);
        var read = new List<byte>();
        var buffer = new byte[10];
        for (int got; (got = stream.Read(buffer, 0, 10)) > 0;)
        {
            read.AddRange(buffer[..got]);
        }

        Assert.Equal(Song, read);
        Assert.Equal(4, source.Seeks);
    }

    [Fact]
    public void AReadAcrossBlocksComesBackWhole()
    {
        using var stream = new BlockStream(new MemoryStream(Song), blockSize: 256);
        stream.Seek(200, SeekOrigin.Begin);
        var buffer = new byte[400];

        Assert.Equal(400, stream.Read(buffer, 0, 400));
        Assert.Equal(Song[200..600], buffer);
    }

    [Fact]
    public void JumpingBetweenTheIndexAtTheEndAndTheMusicFetchesEachOnce()
    {
        var source = new Counting(Song);
        using var stream = new BlockStream(source, blockSize: 256);
        var buffer = new byte[4];
        for (var i = 0; i < 20; i++)
        {
            stream.Seek(i % 2 == 0 ? 900 : i, SeekOrigin.Begin);
            stream.Read(buffer, 0, 4);
        }

        Assert.Equal(2, source.Seeks);
    }

    [Fact]
    public void AnAskBiggerThanABlockIsOneRead()
    {
        var source = new Counting(Song);
        using var stream = new BlockStream(source, blockSize: 100);
        stream.Seek(50, SeekOrigin.Begin);
        var buffer = new byte[2_000];

        Assert.Equal(950, stream.Read(buffer, 0, 2_000));
        Assert.Equal(Song[50..], buffer[..950]);
        Assert.Equal(1, source.Seeks);
        Assert.Equal(1_000, stream.Position);
    }

    [Fact]
    public void WhatAReadThrewIsKept()
    {
        var refused = new DriveReadException(404);
        using var stream = new BlockStream(new Refusing(refused));

        Assert.Throws<DriveReadException>(() => stream.Read(new byte[4], 0, 4));
        Assert.Same(refused, stream.Failure);
    }

    private sealed class Counting(byte[] bytes) : MemoryStream(bytes)
    {
        public int Seeks { get; private set; }

        public override long Seek(long offset, SeekOrigin loc)
        {
            Seeks++;
            return base.Seek(offset, loc);
        }
    }

    private sealed class Refusing(Exception thrown) : MemoryStream(new byte[100])
    {
        public override int Read(byte[] buffer, int offset, int count) => throw thrown;
        public override int Read(Span<byte> buffer) => throw thrown;
    }
}
