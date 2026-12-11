using Foreword.Domain.Post;
using Foreword.Infrastructure.Post;
using Xunit;

namespace Foreword.Tests.Post;

public class PostAddedFileTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory().FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private PostAddedFile Open() => new(Path.Combine(folder, "post-added.json"), () => Now);

    [Fact]
    public void WhatPostSentIsWaitingAfterTheAppRestarts()
    {
        Open().Accept([new PostAddedLine("a", "Added: x")]);

        Assert.Equal(["a"], Open().Waiting().Select(line => line.Id));
    }

    [Fact]
    public void APrintedLineStaysPrintedWhenPostSendsItAgain()
    {
        var file = Open();
        file.Accept([new PostAddedLine("a", "Added: x")]);
        file.Printed(["a"]);

        file.Accept([new PostAddedLine("a", "Added: x"), new PostAddedLine("b", "Added: y")]);

        Assert.Equal(["b"], Open().Waiting().Select(line => line.Id));
    }

    [Fact]
    public void AFileThatWillNotReadIsTreatedAsNothingWaiting()
    {
        File.WriteAllText(Path.Combine(folder, "post-added.json"), "{broken");

        Assert.Empty(Open().Waiting());
    }
}
