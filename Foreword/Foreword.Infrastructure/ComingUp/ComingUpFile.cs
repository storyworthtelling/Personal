using Foreword.Domain.ComingUp;
using Foreword.Domain.Interfaces;

namespace Foreword.Infrastructure.ComingUp;

/// <summary>What is coming up and what has been said, in one file on the phone.</summary>
public sealed class ComingUpFile(string path) : IComingUpLines
{
    public const string FileName = "coming-up.json"; // not copy: a file on the phone

    private readonly object gate = new();

    public ComingUpBook Book
    {
        get
        {
            lock (gate)
            {
                return Load();
            }
        }
    }

    public void Change(Func<ComingUpBook, ComingUpBook> edit)
    {
        lock (gate)
        {
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, edit(Load()).Write());
            File.Move(temporary, path, overwrite: true);
        }
    }

    public IReadOnlyList<ComingUpLine> For(DateOnly today, int most) => Book.Lines(today, most);

    public void Said(IReadOnlyList<ComingUpLine> lines, DateOnly today) => Change(book => book.Said(lines, today));

    private ComingUpBook Load() => File.Exists(path) ? ComingUpBook.Read(File.ReadAllText(path)) : ComingUpBook.Empty;
}
