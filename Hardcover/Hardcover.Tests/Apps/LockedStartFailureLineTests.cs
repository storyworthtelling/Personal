using Hardcover.Domain.Apps;
using Xunit;

namespace Hardcover.Tests.Apps;

/// <summary>The line logged when a locked session fails to start: the target package and the failure's shape, never its message.</summary>
public class LockedStartFailureLineTests
{
    [Fact]
    public void NamesThePackageAndTheTypeChainButNotTheMessage()
    {
        var failure = new InvalidOperationException("outer secret words", new TimeoutException("inner secret words"));

        var line = LockedStartFailureLine.Build("com.example.player", failure);

        Assert.Contains("com.example.player", line);
        Assert.Contains("System.InvalidOperationException < System.TimeoutException", line);
        Assert.DoesNotContain("secret words", line);
    }

    [Fact]
    public void StillSaysWhatHappensNext()
    {
        var line = LockedStartFailureLine.Build("com.example.player", new InvalidOperationException("x"));

        Assert.StartsWith("Starting the locked session failed, so it is being undone", line);
    }
}
