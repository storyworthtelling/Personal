using Foreword.Domain.Interfaces;
using Foreword.Domain.Post;

namespace Foreword.Infrastructure.Post;

/// <summary>
/// The list of what Post added, on this phone. The receiver fills it as Post sends; the morning reads what is waiting and says
/// what it printed. A file that will not read counts as empty: the worst that costs is a line printed twice.
/// </summary>
public sealed class PostAddedFile(string path, Func<DateTimeOffset> clock) : IPostAddedLines
{
    private readonly object gate = new();

    public void Accept(IReadOnlyList<PostAddedLine> lines) => Accept(PostAddedSources.Post, lines);

    public void Accept(string source, IReadOnlyList<PostAddedLine> lines) => Change(book => book.Accept(source, lines, clock()));

    public IReadOnlyList<PostAddedLine> Waiting()
    {
        lock (gate)
        {
            return Load().Pending;
        }
    }

    public void Shown(DateOnly date, IReadOnlyList<string> undoableIds) => Change(book => book.Shown(date, undoableIds));

    public ShownPostLines? ShownOn(DateOnly date)
    {
        lock (gate)
        {
            return Load().ShownOn(date);
        }
    }

    public void ReadBack() => Change(book => book.ReadBack());

    public void Printed(IEnumerable<string> ids) => Change(book => book.Printed(ids, clock()));

    private void Change(Func<PostAddedBook, PostAddedBook> edit)
    {
        lock (gate)
        {
            var book = edit(Load()).Prune(clock());
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, PostAddedBookCodec.Encode(book));
            File.Move(temporary, path, overwrite: true);
        }
    }

    private PostAddedBook Load() => File.Exists(path) ? PostAddedBookCodec.Decode(File.ReadAllText(path)) : PostAddedBook.Empty;
}
