namespace Codex.Infrastructure.Music;

/// <summary>A file in Drive as a listing gives it: its name, the app properties Score put on it, and its MD5.</summary>
public sealed record MarkedFile(string Id, string? Name, IDictionary<string, string>? Marks, string? Md5);

/// <summary>A plain folder in My Drive that Score keeps one kind of file in, each carrying app properties saying what it is.</summary>
public interface IMarkedFolder
{
    Task<IReadOnlyList<MarkedFile>> ListAsync(CancellationToken cancellationToken);

    Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken);

    Task CreateAsync(string name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken);

    /// <summary>Writes over a file in place, keeping its name when none is given.</summary>
    Task ReplaceAsync(string id, string? name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken);
}
