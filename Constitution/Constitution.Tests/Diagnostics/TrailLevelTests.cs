using Constitution.Domain.Diagnostics;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Domain.Workouts;

namespace Constitution.Tests.Diagnostics;

/// <summary>
/// Audit 08 §10: every Constitution trail line was INFO, so a refused vault, an unreadable household file, Health
/// Connect revoked and a failed calendar write read at the same level as "ok, 2 readings". The phrases are the code's
/// own, so the rule is tested against what the trails really say.
/// </summary>
public class TrailLevelTests
{
    [Theory]
    [InlineData("body sync worker failed: InvalidOperationException")]
    [InlineData("vault unreachable")]
    [InlineData("meal photo: unreadable")]
    [InlineData("meal photo: permission denied")]
    [InlineData("budget broadcast not kept: IOException")]
    [InlineData("ink read back questions not stored: IOException")]
    [InlineData("health settings page not opened: ActivityNotFoundException")]
    [InlineData("health permission weight: not granted")]
    [InlineData("health read steps: unsupported (no health connect service)")]
    [InlineData("body sync worker skipped: background read not granted")]
    [InlineData("sync refused, file here corrupt")]
    [InlineData("sync offline, try again")]
    [InlineData("sync, not written, try again")]
    [InlineData("3 records unreadable")]
    [InlineData("sleepiq sign in: unexpected shape (no key)")]
    [InlineData("sleepiq sleepers: offline (HttpRequestException)")]
    [InlineData("body bed sleep: login refused earlier, not asked")]
    [InlineData("vault restore failed: HttpRequestException")]
    [InlineData("meal photo: not deleted")]
    [InlineData("workout document not delivered: HttpRequestException, will try again")]
    [InlineData("workout document not built: InvalidOperationException")]
    [InlineData("workout week not planned, not configured")]
    [InlineData("workout week not planned, no one to plan")]
    [InlineData("meal week not planned, recipe box too small")]
    [InlineData("workout week family calendar unreadable, not set")]
    [InlineData("body yesterday steps: nothing arrived")]
    [InlineData("body yesterday sleep: only empty records, from fitbit (1 record)")]
    [InlineData("workout week planned, 3 events written, 2 events failed, 0 people unreadable")]
    [InlineData("meal deadline decided, 4 lines approved, 1 lines denied")]
    [InlineData("body read: 2 not granted, 5 read")]
    [InlineData("10 events failed")]
    public void AFailureIsAProblem(string phrase) => Assert.True(TrailLevel.IsProblem(phrase), phrase);

    // No assistant writes the plans yet, so every week is the rules week on purpose: that is not a missing key, and warned at every plan.
    [Fact]
    public async Task AWeekPlannedByTheRulesBecauseNoAuthorIsBuiltIsNotAProblem()
    {
        var workouts = Assert.IsType<PlanAuthorResult.Unavailable>(await new NoPlanAuthor().AuthorAsync(null!, CancellationToken.None));
        var meals = Assert.IsType<MealAuthorResult.Unavailable>(await new NoMealAuthor().AuthorAsync(null!, CancellationToken.None));

        Assert.Equal("workout plan: rules only (no author yet)", PlanDiagnostics.Line(PlanOrigin.RulesOnly, workouts.Reason).ToLowerInvariant());
        Assert.False(TrailLevel.IsProblem(PlanDiagnostics.Line(PlanOrigin.RulesOnly, workouts.Reason)));
        Assert.False(TrailLevel.IsProblem(MealWeekTrail.LogPhrase(PlanOrigin.RulesOnly, meals.Reason)));
        Assert.True(TrailLevel.IsProblem(PlanDiagnostics.Line(PlanOrigin.RulesOnly, AuthorUnavailable.NotConfigured)));
    }

    [Theory]
    [InlineData("sync ok")]
    [InlineData("body install day recorded")]
    [InlineData("health permission weight: granted")]
    [InlineData("health read steps: 4 records, 4 usable")]
    [InlineData("ink read back worker ran, 2 documents")]
    [InlineData("vault restore skipped: no passphrase")]
    [InlineData("sync skipped, not signed in")]
    [InlineData("meal photo: deleted")]
    [InlineData("body read sleep: bed only, 1 reading")]
    [InlineData("body yesterday resting-heart-rate: arrived, from fitbit (1 record)")]
    [InlineData("meal week not planned, not the planner this week")]
    [InlineData("meal week not planned, planning not ready yet")]
    [InlineData("workout week planned, 4 sessions, 4 events written, 0 events failed, 0 people unreadable")]
    [InlineData("meal week planned, 0 events written, 0 events failed, record unchanged")]
    [InlineData("meal deadline decided, 3 lines approved, 0 lines denied, 2 lines unread, 0 lines late")]
    [InlineData("body read: 0 not granted, 6 read, 0 not read, 9 readings stored")]
    public void AnOrdinaryOutcomeIsNot(string phrase) => Assert.False(TrailLevel.IsProblem(phrase), phrase);
}
