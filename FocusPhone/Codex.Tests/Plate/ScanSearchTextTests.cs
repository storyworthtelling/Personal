using System.Text;
using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// The words read off a scan's pages, sent to Drive as the file's indexable text so a Drive search finds the scan
/// (Phase 2, release 1). Drive takes at most 128 KB of it.
/// </summary>
public class ScanSearchTextTests
{
    [Fact]
    public void PagesAreJoinedInOrderAndEmptyPagesAreLeftOut()
    {
        Assert.Equal("Invoice 12\n\nPaid in full", ScanSearchText.Join(["  Invoice 12 ", null, "", "Paid in full"]));
    }

    [Fact]
    public void NoWordsAtAllIsNoText()
    {
        Assert.Null(ScanSearchText.Join([null, " ", ""]));
    }

    [Fact]
    public void TheTextIsCutToWhatDriveTakesWithoutSplittingACharacter()
    {
        var page = string.Concat(Enumerable.Repeat("é😀", 40_000));

        var text = ScanSearchText.Join([page])!;

        Assert.True(Encoding.UTF8.GetByteCount(text) <= ScanSearchText.MaxBytes);
        Assert.False(char.IsHighSurrogate(text[^1]));
        Assert.StartsWith("é😀é😀", text, StringComparison.Ordinal);
    }
}
