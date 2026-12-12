using Foreword.Domain.Brief;
using Foreword.Domain.Interfaces;

namespace Foreword.Infrastructure.Post;

/// <summary>
/// Post's newsletters on this phone (Phase 2, release 1). The receiver fills it as Post hands them over; the morning reads
/// what is waiting and says what it printed. A file that will not read is an empty shelf.
/// </summary>
public sealed class NewsletterFile(string path, Func<DateTimeOffset> clock) : INewsletters
{
    private static readonly object Gate = new();

    /// <summary>Keeps one newsletter (once by its id; one printed already is not kept again).</summary>
    public void Accept(Newsletter letter) => Change(shelf => shelf.Accept(letter, clock()));

    public IReadOnlyList<Newsletter> Waiting()
    {
        lock (Gate)
        {
            return Load().Prune(clock()).Waiting;
        }
    }

    public void Printed(IEnumerable<string> ids) => Change(shelf => shelf.Printed(ids, clock()));

    private void Change(Func<NewsletterShelf, NewsletterShelf> edit)
    {
        lock (Gate)
        {
            var shelf = edit(Load()).Prune(clock());
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, NewsletterShelfCodec.Encode(shelf));
            File.Move(temporary, path, overwrite: true);
        }
    }

    private NewsletterShelf Load() => File.Exists(path) ? NewsletterShelfCodec.Decode(File.ReadAllText(path)) : NewsletterShelf.Empty;
}
