using System.Text.RegularExpressions;
using System.Xml.Linq;
using Watch.Domain;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2: the head's half of Beat, read by content (the head does not build here without the Android workload). Play services
/// finds the listener by its registered name and the paths it names; the wrist finds the phone by the capability; the only bytes
/// that go back are an answer the type walk holds Body-free (<c>BodyStaysHomeTests</c>); and Health Connect is written only Beat's
/// own four records, and only inserted.
/// </summary>
public class BeatHeadTests
{
    private static string BeatFolder() => Path.Combine(ConstitutionSource.Root(), "Constitution.Android", "Beat");

    private static List<(string Name, string Code)> Sources()
    {
        Assert.True(Directory.Exists(BeatFolder()), "Constitution.Android/Beat wasn’t found.");
        return Directory.EnumerateFiles(BeatFolder(), "*.cs")
            .Select(path => (Path.GetFileName(path), Regex.Replace(File.ReadAllText(path), @"///.*|//.*", string.Empty)))
            .ToList();
    }

    [Fact]
    public void TheListenerIsRegisteredByItsFrozenNameForEachPath()
    {
        var listener = Sources().Where(source => source.Code.Contains(": WearableListenerService", StringComparison.Ordinal)).ToList();

        var (_, code) = Assert.Single(listener);
        Assert.Contains("[Service(Name = ConstitutionIdentity.BeatListenerName, Exported = true)]", code, StringComparison.Ordinal);
        foreach (var path in new[] { "WatchIdentity.BeatTodayPath", "WatchIdentity.BeatSessionPath", "WatchIdentity.BeatDinnerPath", "WatchIdentity.BeatLogPath" })
        {
            Assert.Contains(
                "[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = \"wear\", DataHost = \"*\", DataPath = " + path + ")]",
                code,
                StringComparison.Ordinal);
        }

        Assert.Equal(4, Regex.Matches(code, @"\[IntentFilter\(").Count);
    }

    [Fact]
    public void TheWristsLogIsWrittenOnlyThroughTheIntake()
    {
        // Release D fix round, part 2: Beat's relayed lines reach Constitution's log only through BeatLogIntake, which refused
        // anything shaped like an address, a token, an id or a reading first, under the shared source "Beat"; nothing is answered.
        var code = string.Join("\n", Sources().Select(source => source.Code));

        Assert.Contains("BeatLogIntake.Take(", code, StringComparison.Ordinal);
        Assert.Contains("LogSources.Beat", code, StringComparison.Ordinal);
        Assert.Matches(@"WatchIdentity\.BeatLogPath[\s\S]*BeatWristLogs\.Write\(", code);
        Assert.DoesNotContain("BeatLogPath, deadline", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDinnerHourIsAnsweredOnItsOwnPathAndItsGatherNeverStopsIt()
    {
        // Release E fix round: today's answer carries no dinner (a release-D watch refuses a field it doesn't know); beat/dinner is
        // its own ask, and whatever fails while gathering it answers "couldn't tell", logged by its shape, never its message.
        var code = Sources().ToDictionary(source => source.Name, source => source.Code);
        Assert.Contains("DinnerAsk => AnswerDinnerAsync(", code["BeatCarrier.cs"], StringComparison.Ordinal);
        var today = Regex.Match(code["BeatCarrier.cs"], @"private static async Task AnswerTodayAsync\([\s\S]*?\n    }").Value;
        Assert.DoesNotContain("Dinner", today, StringComparison.Ordinal);

        var source = code["BeatDinnerSource.cs"];
        Assert.Contains("DinnerAway.Failed(", source, StringComparison.Ordinal);
        Assert.Contains("HeadLog.Quiet(", source, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(source, @"catch \(Exception failure\) when \(failure is not OperationCanceledException\)").Count);
    }

    [Fact]
    public void ThePhoneAdvertisesTheCapability()
    {
        var path = Path.Combine(ConstitutionSource.Root(), "Constitution.Android", "Resources", "values", "wear.xml");
        Assert.True(File.Exists(path), "Constitution.Android/Resources/values/wear.xml wasn’t found.");

        var array = XDocument.Load(path).Descendants("string-array")
            .Single(element => (string?)element.Attribute("name") == "android_wear_capabilities");

        Assert.Equal([WatchIdentity.ConstitutionCapability], array.Elements("item").Select(item => item.Value.Trim()));
    }

    [Fact]
    public void OneFileSendsAndOnlyTypedAnswers()
    {
        var sending = Sources().Where(source => source.Code.Contains("SendMessageAsync", StringComparison.Ordinal)).ToList();

        var (name, code) = Assert.Single(sending);
        Assert.Equal("BeatSend.cs", name);
        Assert.Contains("WaitAsync(", code, StringComparison.Ordinal);

        // The send takes an answer by its type, so the bytes that leave are BeatCodec's of a BeatToday, a SessionKept or (release E fix
        // round) a DinnerTonight.
        var parameters = Regex.Matches(code, @"public static \w+(?:<\w+>)? OnceAsync\((?<parameters>[^)]*)\)")
            .Select(match => match.Groups["parameters"].Value)
            .ToList();
        Assert.Equal(3, parameters.Count);
        Assert.Contains(parameters, list => list.Contains("DinnerTonight answer", StringComparison.Ordinal));
        Assert.Contains(parameters, list => list.Contains("BeatToday answer", StringComparison.Ordinal));
        Assert.Contains(parameters, list => list.Contains("SessionKept answer", StringComparison.Ordinal));
        Assert.DoesNotContain(parameters, list => list.Contains("byte[]", StringComparison.Ordinal));
    }

    [Fact]
    public void HealthConnectIsOnlyInsertedBeatsFourRecords()
    {
        var sources = Sources();
        var writers = sources.Where(source => source.Code.Contains("HealthConnectManager", StringComparison.Ordinal)).ToList();

        var (_, code) = Assert.Single(writers);
        Assert.Contains("InsertRecords(", code, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "DeleteRecords", "UpdateRecords", "ReadRecords", "AggregateRecords", "RevokeAllPermissions" })
        {
            Assert.DoesNotContain(forbidden, code, StringComparison.Ordinal);
        }

        var built = Regex.Matches(code, @"new\s+(?<type>\w+Record)\.Builder\(").Select(match => match.Groups["type"].Value).Distinct().Order().ToList();
        Assert.Equal(["DistanceRecord", "ExerciseSessionRecord", "HeartRateRecord", "StepsCadenceRecord"], built);
    }

    [Fact]
    public void EveryWaitIsBounded()
    {
        var code = string.Join("\n", Sources().Select(source => source.Code));

        Assert.DoesNotContain(".Wait()", code, StringComparison.Ordinal);
        Assert.DoesNotContain(".Result", code, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAwaiter().GetResult()", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBirthdateIsReadOnlyToWorkOutTheLimits()
    {
        // A24: the birthdate goes into ZoneLimitsFromHistory and nowhere else: not a log, not the wire.
        var naming = Sources().Where(source => source.Code.Contains("Birthdate", StringComparison.Ordinal)).ToList();

        var (_, code) = Assert.Single(naming);
        Assert.Contains("ZoneLimitsFromHistory.For(", code, StringComparison.Ordinal);
        Assert.DoesNotContain("HeadLog", code, StringComparison.Ordinal);
        Assert.DoesNotContain("SendMessageAsync", code, StringComparison.Ordinal);
    }
    [Fact]
    public void KeptIsSentBeforeHealthConnectIsWritten()
    {
        // The fix round: the answer used to wait for up to five Health Connect writes, and a turn that ran out sent nothing.
        var (_, code) = Sources().Single(source => source.Name == "BeatCarrier.cs");
        var keep = code[code.IndexOf("private static async Task KeepAsync(", StringComparison.Ordinal)..];

        var save = keep.IndexOf(".Keep(session)", StringComparison.Ordinal);
        var send = keep.IndexOf("SendKept(", StringComparison.Ordinal);
        var write = keep.IndexOf("WriteWaitingAsync(", StringComparison.Ordinal);
        Assert.True(save >= 0 && send > save && write > send, "KeepAsync saves, sends kept, then writes Health Connect, in that order.");
        Assert.DoesNotContain(".TakeAsync(", keep, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWaitingWritesRunAtOpenAndOnTheBodyPass()
    {
        var root = ConstitutionSource.Root();
        var shell = File.ReadAllText(Path.Combine(root, "Constitution.Android", "ConstitutionActivity.cs"));
        var worker = File.ReadAllText(Path.Combine(root, "Constitution.Android", "Body", "BodySyncWorker.cs"));

        Assert.Contains("BeatWritePermissions.OnOpen(", shell, StringComparison.Ordinal);
        Assert.Contains("BeatWritePermissions.OnResult(", shell, StringComparison.Ordinal);
        Assert.Contains("BeatCarrier.WriteWaitingAsync(", worker, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFourWritesAreAskedForInTheApp()
    {
        var path = Path.Combine(ConstitutionSource.Root(), "Constitution.Android", "Health", "BeatWritePermissions.cs");
        Assert.True(File.Exists(path), "Constitution.Android/Health/BeatWritePermissions.cs wasn’t found.");
        var code = Regex.Replace(File.ReadAllText(path), @"///.*|//.*", string.Empty);

        Assert.Contains("BeatWriteAsk.Missing(", code, StringComparison.Ordinal);
        Assert.Contains("BeatWriteAsk.ShouldAsk(", code, StringComparison.Ordinal);
        Assert.Contains("RequestPermissions(missing, BeatWriteAsk.RequestCode)", code, StringComparison.Ordinal);
        Assert.Contains("BeatCarrier.WriteWaitingAsync(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryWriteOfTheKeptSessionsGoesThroughOneGate()
    {
        var (_, code) = Sources().Single(source => source.Name == "BeatCarrier.cs");
        var pass = code[code.IndexOf("public static async Task WriteWaitingAsync(", StringComparison.Ordinal)..];

        Assert.Contains("OneAtATime.TryRunAsync(", pass[..pass.IndexOf("\n    }", StringComparison.Ordinal)], StringComparison.Ordinal);
    }
}
