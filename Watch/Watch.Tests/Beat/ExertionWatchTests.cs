using System.Reflection;
using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// "Ease off" (P14 W-7.1.5, A24): only worrying exertion buzzes, the heart above the maximum for a set time or not coming down
/// in a rest; never from one reading; and from the zone limits alone, never a birthdate. The limits are invented: floors
/// 98, 115, 132, 149, 166 and a maximum of 183.
/// </summary>
public class ExertionWatchTests
{
    private static HeartReading At(double seconds, int bpm) => new(TimeSpan.FromSeconds(seconds), bpm);

    // Readings every five seconds from one moment to another, all at one rate; what the watch said at each.
    private static List<(double Seconds, EaseOffReason? Said)> Feed(ExertionWatch watch, double from, double to, int bpm, double every = 5)
    {
        var said = new List<(double, EaseOffReason?)>();
        for (var second = from; second <= to; second += every)
        {
            said.Add((second, watch.Observe(At(second, bpm))));
        }
        return said;
    }

    [Fact]
    public void AboveMaxForLong()
    {
        var watch = new ExertionWatch(Limits);

        var said = Feed(watch, 0, 60, 190);

        Assert.All(said.Where(step => step.Seconds < 60), step => Assert.Null(step.Said));
        Assert.Equal(EaseOffReason.AboveMaximum, said.Single(step => step.Seconds == 60).Said);
    }

    [Fact]
    public void TheTopZoneIsNotAboveTheMaximum()
    {
        // Zone 5, hard but under the maximum, for ten minutes: the digest's business, not a buzz.
        var watch = new ExertionWatch(Limits);

        Assert.All(Feed(watch, 0, 600, 180), step => Assert.Null(step.Said));
    }

    [Fact]
    public void AtTheMaximumIsNotAbove()
    {
        var watch = new ExertionWatch(Limits);

        Assert.All(Feed(watch, 0, 300, Limits.Maximum), step => Assert.Null(step.Said));
    }

    [Fact]
    public void NotRecoveringInRest()
    {
        var watch = new ExertionWatch(Limits);
        Feed(watch, 0, 100, 160);
        watch.RestBegan(TimeSpan.FromSeconds(100));

        var said = Feed(watch, 105, 200, 155);

        Assert.All(said.Where(step => step.Seconds < 160), step => Assert.Null(step.Said));
        Assert.Equal(EaseOffReason.NotRecovering, said.Single(step => step.Seconds == 160).Said);
        Assert.Single(said, step => step.Said is not null);
    }

    [Fact]
    public void RecoveringInRestIsQuiet()
    {
        var watch = new ExertionWatch(Limits);
        Feed(watch, 0, 100, 160);
        watch.RestBegan(TimeSpan.FromSeconds(100));

        Assert.All(Feed(watch, 105, 200, 147), step => Assert.Null(step.Said));
    }

    [Fact]
    public void AnEasyRestIsQuiet()
    {
        // Below zone 4's floor the heart has nothing worrying to come down from.
        var watch = new ExertionWatch(Limits);
        Feed(watch, 0, 100, 140);
        watch.RestBegan(TimeSpan.FromSeconds(100));

        Assert.All(Feed(watch, 105, 300, 140), step => Assert.Null(step.Said));
    }

    [Fact]
    public void ARestThatEndedIsNotJudged()
    {
        var watch = new ExertionWatch(Limits);
        Feed(watch, 0, 100, 160);
        watch.RestBegan(TimeSpan.FromSeconds(100));
        Feed(watch, 105, 130, 158);
        watch.RestEnded(TimeSpan.FromSeconds(130));

        Assert.All(Feed(watch, 135, 300, 158), step => Assert.Null(step.Said));
    }

    [Fact]
    public void NeverFromOneReading()
    {
        var one = new ExertionWatch(Limits);
        Assert.Null(one.Observe(At(0, 240)));
        Assert.Null(one.Observe(At(0, 240)));

        // Two readings a minute and more apart say nothing of the heart between them.
        var two = new ExertionWatch(Limits);
        Assert.Null(two.Observe(At(0, 200)));
        Assert.Null(two.Observe(At(70, 200)));

        // In a rest, one late reading is not a heart failing to come down.
        var rest = new ExertionWatch(Limits);
        Feed(rest, 0, 100, 160);
        rest.RestBegan(TimeSpan.FromSeconds(100));
        Assert.Null(rest.Observe(At(161, 160)));
        Assert.Null(rest.Observe(At(175, 160)));
    }

    [Fact]
    public void AGapBreaksTheRun()
    {
        var watch = new ExertionWatch(Limits);

        var before = Feed(watch, 0, 40, 190);
        var after = Feed(watch, 60, 100, 190);

        Assert.All(before.Concat(after), step => Assert.Null(step.Said));
    }

    [Fact]
    public void AReadingBelowBreaksTheRun()
    {
        var watch = new ExertionWatch(Limits);

        var said = Feed(watch, 0, 40, 190).Concat(Feed(watch, 45, 45, 170)).Concat(Feed(watch, 50, 95, 190)).ToList();

        Assert.All(said, step => Assert.Null(step.Said));
    }

    [Fact]
    public void ALostSensorIsNoHeart()
    {
        // A reading of nothing (the sensor lost the wrist) is no reading at all.
        var watch = new ExertionWatch(Limits);

        Assert.All(Feed(watch, 0, 120, 0), step => Assert.Null(step.Said));
        Assert.All(Feed(watch, 125, 160, 190), step => Assert.Null(step.Said));
    }

    [Fact]
    public void AReadingFromThePastIsIgnored()
    {
        var watch = new ExertionWatch(Limits);
        Feed(watch, 0, 55, 190);

        Assert.Null(watch.Observe(At(30, 190)));
        Assert.Equal(EaseOffReason.AboveMaximum, watch.Observe(At(60, 190)));
    }

    [Fact]
    public void ItKeepsQuietAfterSaying()
    {
        var watch = new ExertionWatch(Limits);

        var said = Feed(watch, 0, 600, 190).Where(step => step.Said is not null).Select(step => step.Seconds).ToList();

        Assert.Equal(60, said[0]);
        Assert.All(said.Zip(said.Skip(1)), pair => Assert.True(pair.Second - pair.First >= ExertionWatch.Quiet.TotalSeconds));
        Assert.True(said.Count >= 2, "still above the maximum after the quiet: said again");
    }

    [Fact]
    public void LimitsNotBirthdate()
    {
        // A24, W-8.1.3: the phone works the limits out from history and the birthdate in the personal vault; only the limits
        // reach the watch, and the watch reads nothing else.
        var constructor = Assert.Single(typeof(ExertionWatch).GetConstructors());
        Assert.Equal([typeof(ZoneLimits)], constructor.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.Equal(["Floors", "Maximum"], typeof(ZoneLimits).GetProperties().Select(property => property.Name).Order());

        Type[] carriers = [typeof(ExertionWatch), typeof(ZoneLimits), typeof(BeatWorkout), typeof(BeatToday), typeof(BeatExercise), typeof(BeatSession), typeof(HeartReading)];
        var named = carriers
            .SelectMany(type => type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Select(member => $"{type.Name}.{member.Name}"))
            .Where(name => name.Contains("birth", StringComparison.OrdinalIgnoreCase) || name.Contains("born", StringComparison.OrdinalIgnoreCase)
                || System.Text.RegularExpressions.Regex.IsMatch(name, @"\bAge|\.Age|Age[A-Z]|Years"))
            .ToList();
        Assert.True(named.Count == 0, string.Join("\n", named));
    }

    [Fact]
    public void TheConstantsAreTheDecidedOnes()
    {
        // Chosen, not measured (P14 D1): every one waits on the device check (Watch/P14-PROGRESS.md, Chunk D1).
        Assert.Equal(TimeSpan.FromSeconds(60), ExertionWatch.AboveFor);
        Assert.Equal(TimeSpan.FromSeconds(60), ExertionWatch.RecoveryWindow);
        Assert.Equal(12, ExertionWatch.RecoveryDrop);
        Assert.Equal(TimeSpan.FromSeconds(15), ExertionWatch.Confirm);
        Assert.Equal(3, ExertionWatch.LeastReadings);
        Assert.Equal(TimeSpan.FromSeconds(15), ExertionWatch.LongestGap);
        Assert.Equal(TimeSpan.FromMinutes(3), ExertionWatch.Quiet);
    }
}
