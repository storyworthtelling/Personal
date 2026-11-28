using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Apps;

/// <summary>The bookmarks are refreshed often enough that a cleared notification does not linger.</summary>
public class BookmarkRefreshTests
{
    [Fact]
    public void TheHomeScreenAsksOftenEnoughToSeeACleared()
    {
        Assert.InRange(BookmarkRefresh.IntervalMs, 5_000, 60_000);
    }
}
