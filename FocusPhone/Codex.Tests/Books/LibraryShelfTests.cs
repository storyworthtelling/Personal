using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class LibraryShelfTests
{
    [Fact]
    public void AGenreThenTheSeriesOrTheAuthor()
    {
        var shared = new BookCard("The Harbor Winter", "Mara Lind", "Historical fiction", "The Saltmarsh Books", SharedSeries: true, Volume: 2);

        Assert.Equal(["Library", "Historical fiction", "The Saltmarsh Books"], LibraryShelf.Folders(shared));
        Assert.Equal("2 · The Harbor Winter · Mara Lind", LibraryShelf.NameOf(shared));

        var own = new BookCard("A House in Three Weathers", "Tobias Quill", "");
        Assert.Equal(["Library", "Unsorted", "Quill, Tobias"], LibraryShelf.Folders(own));
        Assert.Equal("A House in Three Weathers", LibraryShelf.NameOf(own));
        Assert.Equal(["Library", "Bibles"], LibraryShelf.Folders(new BookCard("Study Bible", "", "Bibles")));
    }

    [Fact]
    public void ASeriesStandsInItsOrder()
    {
        var rows = LibraryShelf.Rows([new("a", "10 · The Thaw · Ivo Brandt", "Fiction", "Saltmarsh"), new("b", "2 · The Harbor Winter · Mara Lind", "Fiction", "Saltmarsh"), new("c", "Study Bible", "Bibles", "")], "b");

        Assert.Equal([(0, "Bibles"), (2, "Study Bible"), (0, "Fiction"), (1, "Saltmarsh"), (2, "2 · The Harbor Winter · Mara Lind"), (2, "10 · The Thaw · Ivo Brandt")],
            rows.Select(row => (row.Depth, row.Text)));
        Assert.Equal("2 · The Harbor Winter · Mara Lind", Assert.Single(rows, row => row.JustIn).Text);
    }
}
