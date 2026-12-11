using Xunit;
using Codex.Domain.Post;

namespace Codex.Tests.Post;

public class PostAddedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 20, 0, 0, TimeSpan.FromHours(-5));

    private static EventSnapshot Snap(string title, DateTimeOffset start) => new(title, false, start, start.AddHours(1), null, null);

    private static ChangeEntry Entry(string id, ChangeKind kind, EventSnapshot after, EventSnapshot? before = null, TimeSpan? ago = null, bool undone = false) =>
        new(id, Now - (ago ?? TimeSpan.FromHours(1)), kind, "cal", "ev-" + id, "src", before, after, undone);

    private static PostChangeBook Book(params ChangeEntry[] entries) => entries.Aggregate(PostChangeBook.Empty, (book, entry) => book.Record(entry));

    [Fact]
    public void ACreatedEventIsListedWithItsDay()
    {
        var lines = PostAddedDigest.From(Book(Entry("a", ChangeKind.Created, Snap("Piano recital", new(2026, 12, 16, 18, 0, 0, TimeSpan.FromHours(-5))))), Now);

        Assert.Equal([new AddedLine("a", "Added: Piano recital, Wed Dec 16, 6:00 pm")], lines);
    }

    [Fact]
    public void AChangedEventSaysWhatItWasAndWhatItIs()
    {
        var before = Snap("Practice", new(2026, 12, 12, 16, 0, 0, TimeSpan.FromHours(-5)));
        var after = Snap("Practice", new(2026, 12, 13, 9, 30, 0, TimeSpan.FromHours(-5)));

        var lines = PostAddedDigest.From(Book(Entry("b", ChangeKind.Updated, after, before)), Now);

        Assert.Equal("Changed: Practice, was Sat Dec 12, 4:00 pm, now Sun Dec 13, 9:30 am", Assert.Single(lines).Text);
    }

    [Fact]
    public void AnAllDayEventHasNoTime()
    {
        var snap = new EventSnapshot("Picture day", true, new(2026, 12, 15, 0, 0, 0, TimeSpan.FromHours(-5)), new(2026, 12, 16, 0, 0, 0, TimeSpan.FromHours(-5)), null, null);

        Assert.Equal("Added: Picture day, Tue Dec 15", Assert.Single(PostAddedDigest.From(Book(Entry("c", ChangeKind.Created, snap)), Now)).Text);
    }

    [Fact]
    public void UndoneAndOldChangesAreLeftOut()
    {
        var snap = Snap("x", Now.AddDays(3));
        var book = Book(
            Entry("undone", ChangeKind.Created, snap, undone: true),
            Entry("old", ChangeKind.Created, snap, ago: PostAddedDigest.Window + TimeSpan.FromHours(1)),
            Entry("kept", ChangeKind.Created, snap));

        Assert.Equal(["kept"], PostAddedDigest.From(book, Now).Select(line => line.Id));
    }

    [Fact]
    public void ALongListKeepsTheNewestAndEachLineIsCut()
    {
        var entries = Enumerable.Range(0, PostAddedContract.MaxLines + 5)
            .Select(index => Entry("e" + index, ChangeKind.Created, Snap(new string('x', 300), Now.AddDays(2)), ago: TimeSpan.FromMinutes(100 - index)))
            .ToArray();

        var lines = PostAddedDigest.From(Book(entries), Now);

        Assert.Equal(PostAddedContract.MaxLines, lines.Count);
        Assert.Equal("e" + (PostAddedContract.MaxLines + 4), lines[^1].Id);
        Assert.All(lines, line => Assert.True(line.Text.Length <= PostAddedContract.MaxText));
    }

    [Fact]
    public void TheFingerprintMovesOnlyWhenTheListDoes()
    {
        var a = new[] { new AddedLine("a", "Added: x") };

        Assert.Equal(PostAddedDigest.Fingerprint(a), PostAddedDigest.Fingerprint([new AddedLine("a", "Added: x")]));
        Assert.NotEqual(PostAddedDigest.Fingerprint(a), PostAddedDigest.Fingerprint([]));
    }

    [Fact]
    public void TheContractNamesForewordsFrozenPackage()
    {
        Assert.Equal("com.storyworthtelling.dailyloader", PostAddedContract.Package);
        Assert.StartsWith(PostAddedContract.Package + ".", PostAddedContract.Receiver);
        Assert.EndsWith(".RECEIVE_POST_ADDED", PostAddedContract.Permission);
    }
}

public class PostUndoRequestTests
{
    [Fact]
    public void BlankRepeatedAndOverlongIdsAreDroppedAndTheListIsCapped()
    {
        var ids = new[] { "a", " ", "a", new string('x', 200) }.Concat(Enumerable.Range(0, 50).Select(index => "i" + index)).ToArray();

        var clean = PostUndoRequest.Clean(ids);

        Assert.Equal("a", clean[0]);
        Assert.DoesNotContain(clean, id => id.Length > PostUndoRequest.MaxIdLength || string.IsNullOrWhiteSpace(id));
        Assert.Equal(clean.Distinct().Count(), clean.Count);
        Assert.True(clean.Count <= PostUndoRequest.MostIds);
    }

    [Fact]
    public void TheContractNamesPostsOwnReceiverUnderASignaturePermission()
    {
        Assert.Equal("com.storyworthtelling.focusphone.communication", PostUndoContract.Package);
        Assert.StartsWith(PostUndoContract.Package + ".", PostUndoContract.Receiver);
        Assert.EndsWith(".RECEIVE_POST_UNDO", PostUndoContract.Permission);
    }
}
