using Constitution.Domain;
using Constitution.Domain.Body;
using Constitution.Domain.Diagnostics;

namespace Constitution.Tests.Body;

/// <summary>
/// W-9.1.1 (A27, A65), chunk E1: the watch's all-day steps, resting heart rate and sleep reach Body through Health Connect,
/// written there by Fitbit, so each Body pass says, for yesterday, whether each of the three arrived and from which writer,
/// in words and counts. The weekly log loop reads it to see a pipe that has stopped. Never a value, never a package name.
/// </summary>
public class DayArrivalsTests
{
    private static readonly DateOnly Yesterday = Samples.Today.AddDays(-1);

    [Theory]
    [InlineData(DataOrigins.FitbitPackage, "fitbit")]
    [InlineData(DataOrigins.FitPackage, "fit")]
    [InlineData(ConstitutionIdentity.ApplicationId, "constitution")]
    [InlineData("", "unknown")]
    [InlineData("example.watch", "other")]
    [InlineData("com.fitbit.FitbitMobileX", "other")]
    public void AWriterIsAWordNeverItsPackage(string origin, string word) => Assert.Equal(word, DataOrigins.Word(origin));

    [Fact]
    public void FitbitsPackageIsTheOneItPublishesUnder() => Assert.Equal("com.fitbit.FitbitMobile", DataOrigins.FitbitPackage);

    [Fact]
    public void TheWatchedSignalsAreStepsRestingHeartRateAndSleep() =>
        Assert.Equal([BodySignal.Steps, BodySignal.RestingHeartRate, BodySignal.Sleep], DayArrivals.Watched);

    [Fact]
    public void ADayFromFitbitSaysSo()
    {
        var line = DayArrivals.Line(
            BodySignal.Steps,
            [Samples.Of(Yesterday, 1200, DataOrigins.FitbitPackage), Samples.Of(Yesterday, 900, DataOrigins.FitbitPackage), Samples.Of(Samples.Today, 40, DataOrigins.FitbitPackage)],
            Yesterday);

        Assert.Equal("body yesterday steps: arrived, from fitbit (2 records)", line);
        Assert.False(TrailLevel.IsProblem(line));
    }

    [Fact]
    public void SeveralWritersAreNamedFullestFirst()
    {
        var line = DayArrivals.Line(
            BodySignal.Steps,
            [
                Samples.Of(Yesterday, 1, ConstitutionIdentity.ApplicationId),
                Samples.Of(Yesterday, 2, DataOrigins.FitbitPackage),
                Samples.Of(Yesterday, 3, DataOrigins.FitbitPackage),
                Samples.Of(Yesterday, 4, "example.phone"),
                Samples.Of(Yesterday, 5, "example.scale"),
            ],
            Yesterday);

        Assert.Equal("body yesterday steps: arrived, from fitbit (2 records), other (2 records), constitution (1 record)", line);
    }

    [Fact]
    public void NothingForYesterdayIsAProblem()
    {
        var line = DayArrivals.Line(BodySignal.RestingHeartRate, [Samples.Of(Samples.Today, 60, DataOrigins.FitbitPackage)], Yesterday);

        Assert.Equal("body yesterday resting-heart-rate: nothing arrived", line);
        Assert.True(TrailLevel.IsProblem(line));
    }

    [Fact]
    public void OnlyEmptyRecordsIsAProblemToo()
    {
        var line = DayArrivals.Line(BodySignal.Sleep, [Samples.Of(Yesterday, 0, DataOrigins.FitbitPackage)], Yesterday);

        Assert.Equal("body yesterday sleep: only empty records, from fitbit (1 record)", line);
        Assert.True(TrailLevel.IsProblem(line));
    }

    [Fact]
    public void ASignalNotWatchedIsRefused() =>
        Assert.Throws<ArgumentException>(() => DayArrivals.Line(BodySignal.Weight, [], Yesterday));

    [Fact]
    public async Task APassSaysYesterdayForEachWatchedSignalItRead()
    {
        var store = new MemoryBodyStore();
        store.SetInstallDay(Samples.Today.AddDays(-5));
        var log = new CapturingBodyLog();
        var source = new FakeHealthSource()
            .Grant(BodySignal.Steps, Samples.Of(Yesterday, 4321, DataOrigins.FitbitPackage))
            .Grant(BodySignal.Sleep)
            .Grant(BodySignal.Weight, Samples.Of(Yesterday, 170));

        await new SignalReader(store, source, () => Samples.Today, log, null).ReadAsync(default);

        Assert.Contains("body yesterday steps: arrived, from fitbit (1 record)", log.Lines);
        Assert.Contains("body yesterday sleep: nothing arrived", log.Lines);
        Assert.DoesNotContain(log.Lines, line => line.Contains("yesterday weight", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("yesterday resting-heart-rate", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("4321", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APassInstalledTodaySaysNothingAboutYesterday()
    {
        var store = new MemoryBodyStore();
        var log = new CapturingBodyLog();
        var source = new FakeHealthSource().Grant(BodySignal.Steps);

        await new SignalReader(store, source, () => Samples.Today, log, null).ReadAsync(default);

        Assert.DoesNotContain(log.Lines, line => line.Contains("yesterday", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AReadThatFailedSaysNothingAboutYesterday()
    {
        var store = new MemoryBodyStore();
        store.SetInstallDay(Samples.Today.AddDays(-5));
        var log = new CapturingBodyLog();
        var source = new FakeHealthSource().Answer(BodySignal.Steps, new HealthRead(HealthReadOutcome.Failed, []));

        await new SignalReader(store, source, () => Samples.Today, log, null).ReadAsync(default);

        Assert.DoesNotContain(log.Lines, line => line.Contains("yesterday", StringComparison.Ordinal));
    }
}
