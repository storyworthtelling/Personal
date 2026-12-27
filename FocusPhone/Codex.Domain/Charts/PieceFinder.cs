using System.Text.RegularExpressions;
using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>What was played: a song somebody sings, one piano, or more players than two hands can stand in for.</summary>
public enum PieceKind
{
    Song,
    Piano,
    Ensemble,
}

/// <summary>
/// Tells a piece nobody sings from a song, and a piano alone from many players: by whether it has words, then by what its
/// title, its record and its kind of music say, and last by whether two hands could have struck what was heard.
/// </summary>
public static partial class PieceFinder
{
    private const double MostlyWithinReach = 0.95;
    private const int FingersOnAHand = 5;

    /// <returns>What it is, or null when nothing says: a song whose words nobody has typed up looks the same as one with none.</returns>
    public static PieceKind? Of(Track track, SongChart chart, Lyrics words)
    {
        if (!words.IsEmpty)
        {
            return PieceKind.Song;
        }

        var title = SectionFinder.Folded(track.Title);
        var genre = SectionFinder.Folded(track.Genre);
        var rest = $"{SectionFinder.Folded(track.AlbumName)} {SectionFinder.Folded(track.ArtistName)} {genre}";
        if (!words.Instrumental && !NobodySings().IsMatch($"{genre} {SectionFinder.Folded(track.AlbumName)}") && !Numbered().IsMatch(title))
        {
            return null;
        }
        return Named(title) ?? Named(rest) ?? (TwoHandsCould(chart) ? PieceKind.Piano : PieceKind.Ensemble);
    }

    private static PieceKind? Named(string text) =>
        ManyPlayers().IsMatch(text) ? PieceKind.Ensemble : PianoAlone().IsMatch(text) ? PieceKind.Piano : null;

    // Every note struck at one moment, shared between a hand up from the lowest and a hand down from the highest.
    private static bool TwoHandsCould(SongChart chart)
    {
        var (struck, reached) = (0, 0);
        foreach (var moment in chart.Notes.GroupBy(note => (int)Math.Round(chart.Grid.PlaceOf(note.Start) * LineNote.StepsInABeat)))
        {
            var pitches = moment.Select(note => note.Pitch).Distinct().Order().ToList();
            var left = pitches.TakeWhile(pitch => pitch <= pitches[0] + PianoArranger.Reach).Take(FingersOnAHand).Count();
            var right = pitches.AsEnumerable().Reverse().TakeWhile(pitch => pitch >= pitches[^1] - PianoArranger.Reach).Take(FingersOnAHand).Count();
            struck += pitches.Count;
            reached += Math.Min(pitches.Count, left + right);
        }
        return reached >= struck * MostlyWithinReach;
    }

    [GeneratedRegex(@"\b(classical|classique|klassik|orchestral|instrumental|soundtracks?|film score|original score|motion picture)\b")]
    private static partial Regex NobodySings();

    /// <summary>A title written the way a published work's is: "op 12", "k 331", "symphony no 4", "sonata in a".</summary>
    [GeneratedRegex(@"\b((op|opus|bwv|kv|k|hob|rv|woo) \d|(symphony|symphonie|sonata|concerto|quartet|quintet|nocturne|prelude|etude|mazurka|polonaise|suite) (no \d|in [a-g]\b))")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"\b(orchestr\w*|symphon\w*|philharmoni\w*|sinfon\w*|concert(o|os|i)|overture|ballet|ensemble|band|chamber|strings?|duos?|trios?|quartets?|quintets?|sextets?|septets?|octets?|violins?|violas?|cellos?|flutes?|oboes?|clarinets?|bassoons?|horns?|trumpets?|guitars?|harps?|organ|saxophones?|soundtracks?|film score|motion picture)\b")]
    private static partial Regex ManyPlayers();

    [GeneratedRegex(@"\b(pianos?|pianists?|klavier\w*|sonat(a|as|e|ina|inas)|nocturnes?|etudes?|mazurkas?|polonaises?|impromptus?|bagatelles?|preludes?|ballades?|inventions?)\b")]
    private static partial Regex PianoAlone();
}
