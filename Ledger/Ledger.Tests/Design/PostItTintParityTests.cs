using Index.Domain.Design;
using Xunit;

namespace Ledger.Tests.Design;

/// <summary>Index's post-it tint and the suite's shared one (Foreword's notes) are one rule.</summary>
public class PostItTintParityTests
{
    [Theory]
    [InlineData("#0A5AA8")]
    [InlineData("#F76B1C")]
    [InlineData("#1F8A3B")]
    [InlineData("#6D2E9C")]
    [InlineData(null)]
    public void IndexAndTheSuiteTintAlike(string? source)
    {
        var index = PostItTint.From(source);
        Assert.Equal(index, Storyworthtelling.Paper.PostItTints.From(source));
        Assert.Equal(PostItTint.Edge(index), Storyworthtelling.Paper.PostItTints.Edge(index), StringComparer.OrdinalIgnoreCase);
    }
}
