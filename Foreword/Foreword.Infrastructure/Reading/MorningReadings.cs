using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The plan's readings for a morning with their words. Without them (no key, no network) the page still names every
/// passage and says why the words aren't there.
/// </summary>
public sealed class MorningReadings(IReadingPlan plan, IScriptureText text, ILogger<MorningReadings> logger) : IMorningReadings
{
    public async Task<MorningReading?> ForAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (await plan.ForAsync(date, cancellationToken) is not { } day)
        {
            return null;
        }

        var fit = ReadingFit.Of(day);
        var passages = new List<PrintedPassage>();
        var problem = ScriptureProblem.None;
        var copyright = string.Empty;
        foreach (var reading in fit.Printed)
        {
            // One refusal is every passage's; a passage that alone couldn't be reached doesn't cost the next.
            var words = problem is ScriptureProblem.None or ScriptureProblem.NotReached
                ? await text.ReadAsync(reading.Passage!, cancellationToken)
                : ScriptureText.Missing(problem);
            if (words.Problem == ScriptureProblem.None)
            {
                copyright = words.Copyright;
            }
            else
            {
                problem = words.Problem;
            }

            passages.Add(new PrintedPassage(reading.Name, reading.IsPrimary, words.Paragraphs));
        }

        logger.LogInformation(
            "READING {Passages} passages, {Verses} verses, {Worded} with words, {Named} named, {Problem}",
            passages.Count, fit.Printed.Sum(reading => reading.Passage!.Verses), passages.Count(passage => passage.Paragraphs.Count > 0), fit.Named.Count, problem);
        return new MorningReading(day.Label, day.Note, day.Line, passages, fit.Named, copyright, problem);
    }
}
