using Storyworthtelling.Voice;

namespace Foreword.Tests.Chores;

/// <summary>A Drive file held in memory, for tests of the shared files.</summary>
internal sealed class FakeDrive : IDriveTextFile
{
    public string? Content { get; private set; }

    public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

    public Task WriteAsync(string content, CancellationToken cancellationToken)
    {
        Content = content;
        return Task.CompletedTask;
    }
}
