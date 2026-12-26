using Foreword.Domain.ComingUp;

namespace Foreword.Infrastructure.ComingUp;

/// <summary>Post's latest list of what mail and flyers ask for, on this phone. Each list replaces the one before it.</summary>
public sealed class PostAsksFile(string path)
{
    public const string FileName = "post-asks.json"; // not copy: a file on the phone

    public IReadOnlyList<PostAsk> Asks() => File.Exists(path) ? PostAsks.Read(File.ReadAllText(path)) ?? [] : [];

    public void Replace(IReadOnlyList<PostAsk> asks)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, PostAsks.Write(asks));
        File.Move(temporary, path, overwrite: true);
    }
}
