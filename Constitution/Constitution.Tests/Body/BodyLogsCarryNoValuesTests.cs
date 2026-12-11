using System.Globalization;
using Constitution.Domain.Body;
using Constitution.Infrastructure.SleepNumber;

namespace Constitution.Tests.Body;

/// <summary>
/// O7, the runtime half (LOG-LOOP-PLAN.md §4.6): the Body trail now leaves the phone in the weekly log upload, so
/// a body sync over invented sentinel readings — an odd weight, a resting heart rate, a variability, a night's
/// hours — must leave log lines that carry none of those numbers. Events and counts only; the reading itself stays
/// home. <see cref="BodyStaysHomeTests"/> is the static half: the log seams take a phrase, never a Body type.
/// </summary>
public class BodyLogsCarryNoValuesTests
{
    private const double Weight = 173.42;
    private const double RestingHeart = 58.37;
    private const double Variability = 41.93;
    private const double SleepHours = 7.83;

    [Fact]
    public async Task ASyncLogsWhatHappenedButNoReading()
    {
        var log = new CapturingBodyLog();
        var source = new FakeHealthSource()
            .Grant(BodySignal.Weight, Samples.Of(Samples.Today, Weight), Samples.Of(Samples.Today.AddDays(-1), Weight + 1))
            .Grant(BodySignal.RestingHeartRate, Samples.Of(Samples.Today, RestingHeart))
            .Grant(BodySignal.HeartRateVariability, Samples.Of(Samples.Today, Variability))
            .Grant(BodySignal.Sleep, Samples.Of(Samples.Today, SleepHours));
        source.BackgroundReadsGranted = true;
        var store = new MemoryBodyStore();
        store.SetInstallDay(Samples.Today.AddDays(-1));
        var reader = new SignalReader(store, source, () => Samples.Today, log, null);

        await new BodySync(reader, source, new CapturingSyncStatus(), log).RunInBackgroundAsync(default);
        await new BodySync(reader, source, new CapturingSyncStatus(), log).OpenTimeReadsAsync(default);

        Assert.NotEmpty(log.Lines);
        AssertNoSentinel(log.Lines);
    }

    [Fact]
    public async Task YesterdaysArrivalLineCarriesNoReadingAndNoPackage()
    {
        // E1: the per-day arrival line names the writer as a word and counts records; the sentinels sit in the samples.
        var log = new CapturingBodyLog();
        var yesterday = Samples.Today.AddDays(-1);
        var source = new FakeHealthSource()
            .Grant(BodySignal.RestingHeartRate, Samples.Of(yesterday, RestingHeart, DataOrigins.FitbitPackage))
            .Grant(BodySignal.Sleep, Samples.Of(yesterday, SleepHours, DataOrigins.FitbitPackage), Samples.Of(yesterday, SleepHours, "example.bed"))
            .Grant(BodySignal.Steps, Samples.Of(yesterday, Weight, DataOrigins.FitbitPackage));
        var store = new MemoryBodyStore();
        store.SetInstallDay(Samples.Today.AddDays(-3));

        await new SignalReader(store, source, () => Samples.Today, log, null).ReadAsync(default);

        Assert.Contains(log.Lines, line => line.StartsWith("body yesterday", StringComparison.Ordinal));
        AssertNoSentinel(log.Lines);
        Assert.DoesNotContain(log.Lines, line => line.Contains(DataOrigins.FitbitPackage, StringComparison.Ordinal) || line.Contains("example.bed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ABedNightFilledInLogsNoHours()
    {
        var log = new CapturingBodyLog();
        var filler = new FakeSleepFiller();
        filler.Nights[Samples.Today] = SleepHours;
        var source = new FakeHealthSource().Grant(BodySignal.Sleep);
        var store = new MemoryBodyStore();
        store.SetInstallDay(Samples.Today);

        await new SignalReader(store, source, () => Samples.Today, log, filler).ReadAsync(default);

        AssertNoSentinel(log.Lines);
    }

    [Fact]
    public async Task ABedReplyOfAnUnknownShapeLogsItsKeysButNoValue()
    {
        // The unexpected-shape line names an entry's keys and value kinds; the sentinels sit in that entry's values.
        var reply = "{\"sleepData\":[{\"hours\":" + SleepHours.ToString(CultureInfo.InvariantCulture)
            + ",\"restingHeart\":" + RestingHeart.ToString(CultureInfo.InvariantCulture)
            + ",\"note\":\"" + Weight.ToString(CultureInfo.InvariantCulture) + "\"}]}";
        var bed = SleepNumber.Bed.Working().On("sleepData", SleepNumber.Bed.Reply(System.Net.HttpStatusCode.OK, reply));
        var log = new SleepNumber.CapturingSleepLog();

        await SleepNumber.Bed.Client(bed, log).NightAsync(BedSide.Left, Samples.Today, default);

        Assert.Contains(log.Lines, line => line.Contains("entry keys:", StringComparison.Ordinal));
        AssertNoSentinel(log.Lines);
    }

    [Fact]
    public async Task ABedEntryWithSessionsLogsTheFirstSessionsKeysButNoValue()
    {
        // The newer reply holds a sessions array and no days list; the line names the first session's keys and kinds so
        // the next log shows its shape. The sentinels sit in its values, and a key with a digit is counted, not named.
        var reply = "{\"sleepData\":[{\"date\":\"2026-01-01\",\"sessions\":[{\"duration\":"
            + SleepHours.ToString(CultureInfo.InvariantCulture)
            + ",\"restful\":" + RestingHeart.ToString(CultureInfo.InvariantCulture)
            + ",\"stage\":{\"score\":" + Variability.ToString(CultureInfo.InvariantCulture) + "}"
            + ",\"zone9\":\"" + Weight.ToString(CultureInfo.InvariantCulture) + "\"}],\"tags\":[]}]}";
        var bed = SleepNumber.Bed.Working().On("sleepData", SleepNumber.Bed.Reply(System.Net.HttpStatusCode.OK, reply));
        var log = new SleepNumber.CapturingSleepLog();

        await SleepNumber.Bed.Client(bed, log).NightAsync(BedSide.Left, Samples.Today, default);

        Assert.Contains(log.Lines, line => line.Contains("session keys: duration:Number, restful:Number, stage:Object, 1 unnamed", StringComparison.Ordinal));
        AssertNoSentinel(log.Lines);
    }

    private static void AssertNoSentinel(IEnumerable<string> lines)
    {
        var sentinels = new[] { Weight, Weight + 1, RestingHeart, Variability, SleepHours }
            .SelectMany(value => new[]
            {
                value.ToString(CultureInfo.InvariantCulture),
                value.ToString("0.0", CultureInfo.InvariantCulture),
                Math.Round(value).ToString(CultureInfo.InvariantCulture),
            })
            .ToList();
        foreach (var line in lines)
        {
            foreach (var sentinel in sentinels)
            {
                Assert.False(line.Contains(sentinel, StringComparison.Ordinal), $"A body value reached the log: '{line}' carries {sentinel}.");
            }
        }
    }
}
