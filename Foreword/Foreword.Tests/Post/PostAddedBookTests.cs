using Foreword.Domain.Post;
using Xunit;

namespace Foreword.Tests.Post;

public class PostAddedBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    private static IReadOnlyList<PostAddedLine> Lines(params string[] ids) => ids.Select(id => new PostAddedLine(id, "Added: " + id)).ToList();

    [Fact]
    public void WhatPostSendsWaitsForTheMorning()
    {
        var book = PostAddedBook.Empty.Accept(Lines("a", "b"), Now);

        Assert.Equal(["a", "b"], book.Pending.Select(line => line.Id));
    }

    [Fact]
    public void ANewListReplacesTheLastSoAnUndoneChangeDisappears()
    {
        var book = PostAddedBook.Empty.Accept(Lines("a", "b"), Now).Accept(Lines("b"), Now);

        Assert.Equal(["b"], book.Pending.Select(line => line.Id));
    }

    [Fact]
    public void APrintedLineIsNotPrintedAgainWhenPostSendsItAgain()
    {
        var book = PostAddedBook.Empty.Accept(Lines("a", "b"), Now).Printed(["a"], Now).Accept(Lines("a", "b", "c"), Now);

        Assert.Equal(["b", "c"], book.Pending.Select(line => line.Id));
    }

    [Fact]
    public void PrintedIdsAreForgottenAfterAMonth()
    {
        var book = PostAddedBook.Empty.Printed(["a"], Now).Prune(Now + PostAddedBook.KeepPrinted + TimeSpan.FromDays(1)).Accept(Lines("a"), Now);

        Assert.Single(book.Pending);
    }

    [Fact]
    public void EachSendersListReplacesOnlyItsOwn()
    {
        var book = PostAddedBook.Empty
            .Accept(PostAddedSources.Post, Lines("a"), Now)
            .Accept(PostAddedSources.Index, [new PostAddedLine("x", "Balance updated: Car loan, was 5, now 4")], Now)
            .Accept(PostAddedSources.Post, Lines("b"), Now);

        Assert.Equal(["x", "b"], book.Pending.Select(line => line.Id).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(2, book.Pending.Count);
    }

    [Fact]
    public void OnlyTheTwoKnownSendersAreKnown()
    {
        Assert.True(PostAddedSources.Known("post"));
        Assert.True(PostAddedSources.Known("index"));
        Assert.False(PostAddedSources.Known("other"));
        Assert.False(PostAddedSources.Known(null));
    }

    [Fact]
    public void ABookSurvivesItsOwnCodecAndAnUnreadableOneIsEmpty()
    {
        var book = PostAddedBook.Empty.Accept(Lines("a"), Now).Printed(["z"], Now);

        var back = PostAddedBookCodec.Decode(PostAddedBookCodec.Encode(book));

        Assert.Equal(["a"], back.Pending.Select(line => line.Id));
        Assert.Empty(PostAddedBookCodec.Decode("{not json").Pending);
        Assert.Empty(PostAddedBookCodec.Decode(null).Pending);
    }

    [Fact]
    public void ALongListIsCappedAndLongTextIsCut()
    {
        var many = Enumerable.Range(0, 60).Select(index => new PostAddedLine("i" + index, new string('x', 500))).ToList();

        var book = PostAddedBook.Empty.Accept(many, Now);

        Assert.Equal(PostAddedBook.MostPending, book.Pending.Count);
        Assert.All(book.Pending, line => Assert.True(line.Text.Length <= PostAddedBook.MostText));
    }
}
