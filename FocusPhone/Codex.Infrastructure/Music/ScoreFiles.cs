using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Codex.Domain.Charts;

namespace Codex.Infrastructure.Music;

/// <summary>A published score kept on the phone, and where its pages are.</summary>
public sealed record SavedScore(PublishedScore Score, string Path);

/// <summary>The published scores found so far, one PDF a song with a note of what it is beside it.</summary>
public sealed class ScoreFiles(string folder)
{
    public bool Has(string songId) => File.Exists(Note(songId)) && File.Exists(Pages(songId));

    public SavedScore? Load(string songId)
    {
        try
        {
            return Has(songId) && JsonSerializer.Deserialize<PublishedScore>(File.ReadAllText(Note(songId))) is { Title: not null } score
                ? new SavedScore(score, Pages(songId))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The pages first: the note is what says they are all there.</summary>
    public SavedScore Save(string songId, PublishedScore score, byte[] pdf)
    {
        Directory.CreateDirectory(folder);
        File.Delete(Note(songId));
        File.WriteAllBytes(Pages(songId), pdf);
        File.WriteAllText(Note(songId), JsonSerializer.Serialize(score));
        return new SavedScore(score, Pages(songId));
    }

    /// <summary>Lets go of one that won't open, so it is looked for again.</summary>
    public void Forget(string songId)
    {
        File.Delete(Note(songId));
        File.Delete(Pages(songId));
    }

    private string Note(string songId) => Path.Combine(folder, Name(songId) + ".json");

    private string Pages(string songId) => Path.Combine(folder, Name(songId) + ".pdf");

    // A song's id can hold a slash or a colon.
    private static string Name(string songId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(songId)))[..24];
}
