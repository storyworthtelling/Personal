namespace Codex.Domain.Charts;

/// <summary>What two hands play: the right hand's tune with what goes under it, and the left hand.</summary>
/// <param name="Tune">The tune with the notes struck with it, and what the right hand plays while the tune rests.</param>
/// <param name="Under">What moves in the right hand while a note of the tune is held.</param>
public sealed record PianoTwoHands(IReadOnlyList<StruckNotes> Tune, IReadOnlyList<StruckNotes> Under, IReadOnlyList<StruckNotes> Left);

/// <summary>
/// Shares everything heard between two hands: the tune on top, the bass and what moves in the middle below it. A note
/// neither hand can reach, or that was hardly heard, is left out.
/// </summary>
public static class PianoArranger
{
    /// <summary>The furthest a hand spans, in half steps: a ninth.</summary>
    public const int Reach = 14;

    public const int MostInAHand = 4;

    private const int LowestKey = 21;
    private const int LeftTop = 60; // middle C, where the left hand gives way to the right
    private const int RightFloor = 55; // the G below it, as low as the right hand goes
    private const double Faint = 0.75; // of the usual note; fainter ones are mostly overtones and the room

    public static PianoTwoHands Arrange(IReadOnlyList<HeardNote> notes, IReadOnlyList<LineNote> melody, IReadOnlyList<LineNote> bass, BeatGrid grid)
    {
        if (notes.Count == 0)
        {
            return new PianoTwoHands([], [], []);
        }

        var enough = notes.Select(note => note.Loudness).Order().ElementAt(notes.Count / 2) * Faint;
        var heard = notes.Where(note => note.Loudness >= enough && note.Pitch >= LowestKey)
            .Select(note => (Line: LineFinder.Placed(note, grid), note.Loudness))
            .Where(note => note.Line.Step >= 0)
            .GroupBy(note => (note.Line.Step, note.Line.Pitch))
            .Select(same => same.MaxBy(note => note.Line.Steps))
            .ToList();
        var ends = heard.ToLookup(note => (note.Line.Pitch, note.Line.End));

        // One off the eighths, straight after the same note, is that note still ringing.
        var struckAt = heard.Where(note => note.Line.Step % 2 == 0 || !ends.Contains((note.Line.Pitch, note.Line.Step)))
            .ToLookup(note => note.Line.Step);
        var tuneAt = melody.ToDictionary(note => note.Step);
        var bassAt = bass.ToDictionary(note => note.Step);

        var (tune, under, left) = (new List<StruckNotes>(), new List<StruckNotes>(), new List<StruckNotes>());
        LineNote? singing = null;
        foreach (var step in struckAt.Select(group => group.Key).Concat(tuneAt.Keys).Concat(bassAt.Keys).Distinct().Order())
        {
            var struck = tuneAt.TryGetValue(step, out var top);
            singing = struck ? top : singing is { } held && held.End > step ? held : null;
            var low = bassAt.TryGetValue(step, out var bottom) ? bottom : (LineNote?)null;
            var free = struckAt[step].Where(note => note.Line.Pitch != low?.Pitch && note.Line.Pitch < (singing?.Pitch ?? int.MaxValue) && note.Line.Pitch > (low?.Pitch ?? 0))
                .OrderByDescending(note => note.Loudness).Select(note => note.Line).ToList();

            // The left hand has the bass and what moves below middle C; the right has the rest under the tune, as far as it reaches.
            var middle = free.Where(note => note.Pitch <= LeftTop).ToList();
            var from = low?.Pitch ?? middle.Select(note => note.Pitch).DefaultIfEmpty(0).Min();
            var lower = middle.Where(note => note.Pitch <= from + Reach).Take(low is null ? MostInAHand : MostInAHand - 1).ToList();
            var rest = free.Except(lower).ToList();
            var ceiling = singing?.Pitch ?? rest.Select(note => note.Pitch).DefaultIfEmpty(0).Max();
            var most = struck ? MostInAHand - 1 : singing is null ? MostInAHand : MostInAHand - 2;
            var right = rest.Where(note => note.Pitch >= Math.Max(ceiling - Reach, RightFloor)).Take(most).ToList();

            if (struck)
            {
                tune.Add(new StruckNotes(step, top.Steps, [top.Pitch, .. right.Select(note => note.Pitch)]));
            }
            else if (right.Count > 0)
            {
                (singing is null ? tune : under).Add(new StruckNotes(step, right.Max(note => note.Steps), [.. right.Select(note => note.Pitch)]));
            }
            if (low is { } deep)
            {
                lower.Add(deep);
            }
            if (lower.Count > 0)
            {
                left.Add(new StruckNotes(step, lower.Max(note => note.Steps), [.. lower.Select(note => note.Pitch)]));
            }
        }
        return new PianoTwoHands(OneAtATime(tune, 1), OneAtATime(under, 1), OneAtATime(left, LineNote.StepsInABeat));
    }

    // Each lets go for the next. A gap no longer than the pedal would carry is no rest.
    private static List<StruckNotes> OneAtATime(List<StruckNotes> voice, int carried)
    {
        for (var i = 0; i < voice.Count; i++)
        {
            var next = i + 1 < voice.Count ? voice[i + 1].Step : int.MaxValue;
            var end = next - voice[i].End <= carried ? next : ScoreScribe.Reach(voice[i].Step, voice[i].End, next);
            voice[i] = voice[i] with { Steps = end - voice[i].Step };
        }
        return voice;
    }
}
