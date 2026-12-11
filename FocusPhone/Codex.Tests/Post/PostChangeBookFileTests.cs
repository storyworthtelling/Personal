using Xunit;
using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;

namespace Codex.Tests.Post;

public class PostChangeBookFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void NoFileIsAnEmptyReadableBook()
    {
        var file = new PostChangeBookFile(Path.Combine(directory, "book.json"));
        var book = file.Load(out var readable);
        Assert.True(readable);
        Assert.Equal(PostChangeBook.Empty, book);
    }

    [Fact]
    public void ASavedBookReadsBack()
    {
        var file = new PostChangeBookFile(Path.Combine(directory, "book.json"));
        var book = PostChangeBook.Empty.MarkSeen("m1", new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        file.Save(book);
        var back = file.Load(out var readable);
        Assert.True(readable);
        Assert.True(back.WasSeen("m1"));
    }

    [Fact]
    public void AnUnreadableFileIsNotWrittenOver()
    {
        var path = Path.Combine(directory, "book.json");
        File.WriteAllText(path, "{not json");
        var file = new PostChangeBookFile(path);
        file.Load(out var readable);
        Assert.False(readable);
        Assert.Throws<InvalidOperationException>(() => file.Save(PostChangeBook.Empty));
        Assert.Equal("{not json", File.ReadAllText(path));
    }
}
