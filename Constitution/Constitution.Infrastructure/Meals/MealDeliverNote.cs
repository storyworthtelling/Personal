using Constitution.Domain.Meals.Pipeline;
using Constitution.Domain.Today;
using Storyworthtelling.Time;

namespace Constitution.Infrastructure.Meals;

/// <summary>
/// What Deliver now says about the meal side, from what the pass did rather than from the plan alone. A pass can plan nothing for a reason
/// that is no error (the recipe box holds too few cards, this is the other phone's week), which is exactly the case that otherwise leaves
/// nothing on the tablet and nothing in the log to explain it. Every sentence is fixed words; none quotes what the household wrote.
/// </summary>
public static class MealDeliverNote
{
    /// <summary>The words and whether they are a problem, or null when the pass has nothing to say (it faulted: the caller says that).</summary>
    public static (string Text, bool Problem)? Describe(MealPassResult result, Func<Exception, string>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        switch (result.Plan)
        {
            case MealPassStep<MealWeekOutcome>.Skipped:
                // Nothing was due: next week's plan is made already, or a try a little while ago is waiting out its pause. Said as that, not as a fault.
                return ("The meal plan wasn’t due on this pass. It runs on its own schedule.", false);
            case MealPassStep<MealWeekOutcome>.Busy busy:
                return (busy.Sentence, false);
            case MealPassStep<MealWeekOutcome>.Done { Outcome: MealWeekOutcome.NotPlanned notPlanned }:
                var benign = notPlanned.Because is MealNotPlannedBecause.NotThePlanner or MealNotPlannedBecause.PlanningNotReady;
                return ($"The meal week wasn’t planned. {Sentence(notPlanned.Sentence)}", !benign);
            case MealPassStep<MealWeekOutcome>.Done { Outcome: MealWeekOutcome.Planned planned }:
                return Delivered(planned.Report.Documents, describe);
            default:
                return null;
        }
    }

    private static (string Text, bool Problem) Delivered(MealDocumentsResult? documents, Func<Exception, string>? describe)
    {
        switch (documents)
        {
            case null:
                return ("The meal week is planned, but no page was sent.", true);
            case MealDocumentsResult.Stopped stopped:
                return ($"The meal week is planned, but no page was sent. {Sentence(stopped.Sentence)}", true);
            case MealDocumentsResult.Done done:
                var failures = done.Documents.Where(document => document.Verdict is MealDocumentVerdict.NotDelivered or MealDocumentVerdict.NotBuilt).ToList();
                if (failures.Count > 0)
                {
                    var why = DeliverNowWords.Why(failures.Select(document => document.Failure), describe);
                    return ($"The meal week is planned, but {Quantities.Count(failures.Count, "page")} didn’t reach the tablet{why}. It tries again at the next run.", true);
                }

                if (done.Documents.Any(document => document.Verdict is MealDocumentVerdict.Delivered or MealDocumentVerdict.Replaced))
                {
                    return ("The meal week is planned and its sheet is on the tablet, waiting for your YES marks.", false);
                }

                return done.Documents.Any(document => document.Verdict == MealDocumentVerdict.Unchanged)
                    ? ("The meal week is planned and its sheet is already on the tablet.", false)
                    : ("The meal week is planned. No meal page went to the tablet.", false);
            default:
                throw new ArgumentOutOfRangeException(nameof(documents), documents, "The documents step gave a result this note does not know.");
        }
    }

    private static string Sentence(string words)
    {
        var trimmed = words.Trim();
        return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' ? trimmed : trimmed + ".";
    }
}
