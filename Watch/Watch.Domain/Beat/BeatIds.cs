using System.Security.Cryptography;
using System.Text;

namespace Watch.Domain.Beat;

/// <summary>
/// The ids on Beat's contracts (P14 D1). Constitution names a planned session by a digest of its own key (<c>w</c>, then
/// sixteen hex digits of a SHA-256 over the letter and the key), so the plan's own keys, which name a person and a day, are
/// never what the watch holds, logs or sends back, and the same session keeps the same id from one answer to the next. It is
/// not secrecy: a key's digest can be searched for. The wrist names its own recorded sessions (<see cref="IsAct"/>).
/// </summary>
public static class BeatIds
{
    public const int DigestLength = 16;

    public const int MaxActLength = 64;

    private const char WorkoutLetter = 'w';

    /// <summary>A planned session, by Constitution's own key for it.</summary>
    public static string Workout(string workoutKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{WorkoutLetter}\n{workoutKey}"));
        return WorkoutLetter + Convert.ToHexString(hash)[..DigestLength].ToLowerInvariant();
    }

    public static bool IsWorkout(string? id) =>
        id is { Length: DigestLength + 1 } && id[0] == WorkoutLetter && id.Skip(1).All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    /// <summary>An id the watch chose for a recorded session: 1 to 64 lowercase letters, digits or hyphens.</summary>
    public static bool IsAct(string? id) =>
        id is { Length: > 0 and <= MaxActLength } && id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
}
