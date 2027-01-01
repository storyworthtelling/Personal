namespace Codex.Domain.Music;

/// <summary>
/// A music queue of the owner's files and streamed songs together (the owner's ruling, Jan 2027: a playlist of both plays as
/// one). Two players share it, so what matters is where each one's songs stop and the other's begin.
/// </summary>
public sealed class MixedQueue(IReadOnlyList<bool> streamed)
{
    /// <summary>How long before a file is wanted it is opened, so it sounds at once.</summary>
    public static readonly TimeSpan FileReadyBefore = TimeSpan.FromSeconds(30);

    public const int MostTroubles = 3;

    public bool IsStreamed(int place) => place >= 0 && place < streamed.Count && streamed[place];

    public bool IsFile(int place) => place >= 0 && place < streamed.Count && !streamed[place];

    /// <summary>The files from this one to the last before a streamed song, which one player plays without a gap.</summary>
    public IReadOnlyList<int> FilesFrom(int place) =>
        [.. Enumerable.Range(Math.Max(0, place), Math.Max(0, streamed.Count - Math.Max(0, place))).TakeWhile(IsFile)];

    /// <summary>The first streamed song after this place, or null when there is none.</summary>
    public int? NextStreamed(int place) => After(place, IsStreamed);

    /// <summary>
    /// Where the queue goes on when a song wouldn't play: the next one, or after two in a row the next file, since the
    /// service is then the likelier trouble. Null when nothing is left to try, or after <see cref="MostTroubles"/>: a phone
    /// with no network would run through the whole queue.
    /// </summary>
    public int? PastTrouble(int place, int inARow) => inARow > MostTroubles ? null : After(place, inARow <= 1 ? _ => true : IsFile);

    /// <summary>The queue with the streamed songs left out, for when nothing can stream: which songs stay, and where to start.</summary>
    public (IReadOnlyList<int> Places, int Start, bool SameSong) FilesOnly(int place)
    {
        var files = Enumerable.Range(0, streamed.Count).Where(IsFile).ToList();
        var start = files.FindIndex(file => file >= place);
        return (files, Math.Max(0, start), start >= 0 && files[start] == place);
    }

    private int? After(int place, Func<int, bool> wanted) =>
        Enumerable.Range(place + 1, Math.Max(0, streamed.Count - place - 1)).Where(wanted).Select(at => (int?)at).FirstOrDefault();
}

/// <summary>Where each place of a queue went when songs were added to it or taken out.</summary>
public readonly record struct PlaceShift(int At, int Added, int Removed)
{
    public static PlaceShift Adding(int at, int count) => new(at, count, 0);

    public static PlaceShift Removing(int from, int to) => new(from, 0, to - from);

    /// <summary>The place a song has now, or null when it was taken out.</summary>
    public int? Moved(int place) =>
        place < At ? place : place < At + Removed ? null : place - Removed + Added;
}
