using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>A queue of the owner's files and streamed songs, as one.</summary>
public class MixedQueueTests
{
    // File, file, streamed, streamed, file, streamed.
    private static readonly MixedQueue Queue = new([false, false, true, true, false, true]);

    [Fact]
    public void FilesRunToTheNextStreamedSong()
    {
        Assert.Equal([0, 1], Queue.FilesFrom(0));
        Assert.Equal([4], Queue.FilesFrom(4));
        Assert.Empty(Queue.FilesFrom(2));
        Assert.Empty(Queue.FilesFrom(9));
    }

    [Fact]
    public void TheNextStreamedSongIsFound()
    {
        Assert.Equal(2, Queue.NextStreamed(0));
        Assert.Equal(5, Queue.NextStreamed(3));
        Assert.Null(Queue.NextStreamed(5));
    }

    [Fact]
    public void ASongThatWontPlayIsSteppedOverAndThenTheService()
    {
        Assert.Equal(3, Queue.PastTrouble(2, inARow: 1));
        Assert.Equal(4, Queue.PastTrouble(3, inARow: 2));
        Assert.Null(Queue.PastTrouble(5, inARow: 1));
        Assert.Null(Queue.PastTrouble(4, inARow: 2));
        Assert.Null(Queue.PastTrouble(0, MixedQueue.MostTroubles + 1));
    }

    [Fact]
    public void TheFilesPlayAloneWhenNothingStreams()
    {
        var (places, start, same) = Queue.FilesOnly(2);
        Assert.Equal([0, 1, 4], places);
        Assert.Equal(2, start);
        Assert.False(same);
        Assert.True(Queue.FilesOnly(1).SameSong);
        Assert.Empty(new MixedQueue([true]).FilesOnly(0).Places);
        Assert.False(Queue.FilesOnly(5).SameSong);
    }

    [Fact]
    public void AnEditMovesWhatIsBehindIt()
    {
        var added = PlaceShift.Adding(2, 3);
        Assert.Equal((1, 5), (added.Moved(1), added.Moved(2)));
        var removed = PlaceShift.Removing(1, 3);
        Assert.Equal((0, null, null, 1), (removed.Moved(0), removed.Moved(1), removed.Moved(2), removed.Moved(3)));
    }
}
