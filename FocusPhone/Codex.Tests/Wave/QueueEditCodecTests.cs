using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;

namespace Codex.Tests.Wave;

/// <summary>The edit Score keeps beside a queue (P14 C2): it round-trips, and nothing or garble is no edit.</summary>
public class QueueEditCodecTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 16, 20, 0, 123, TimeSpan.Zero);

    [Fact]
    public void AnEditRoundTrips()
    {
        var edit = new QueueEdit(12, WaveSide.Watch, T0, ["1FieldNotesFileAbc", "tidal:12345", "lf-42"]);

        var read = QueueEditCodec.Decode(QueueEditCodec.Encode(edit))!;

        Assert.Equal((edit.Revision, edit.By, edit.At), (read.Revision, read.By, read.At));
        Assert.Equal(edit.Order, read.Order);
    }

    [Fact]
    public void AnEmptyEditRoundTrips()
    {
        var read = QueueEditCodec.Decode(QueueEditCodec.Encode(new QueueEdit(0, WaveSide.Phone, DateTimeOffset.UnixEpoch, [])))!;

        Assert.Equal(0, read.Revision);
        Assert.Empty(read.Order);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"revision":-1,"by":"phone","at":0,"order":[]}""")]
    [InlineData("""{"revision":1,"by":"tablet","at":0,"order":[]}""")]
    [InlineData("""{"revision":1,"by":"phone","at":0}""")]
    [InlineData("""{"revision":1,"by":"phone","at":0,"order":[1]}""")]
    public void NothingOrGarbleIsNoEdit(string? json)
    {
        Assert.Null(QueueEditCodec.Decode(json));
    }
}
