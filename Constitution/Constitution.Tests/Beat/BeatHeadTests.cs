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
    public void TheListenerIsRegisteredByItsFrozenNameForBothPaths()
    {
        var listener = Sources().Where(source => source.Code.Contains(": WearableListenerService", StringComparison.Ordinal)).ToList();

        var (_, code) = Assert.Single(listener);
        Assert.Contains("[Service(Name = ConstitutionIdentity.BeatListenerName, Exported = true)]", code, StringComparison.Ordinal);
        foreach (var path in new[] { "WatchIdentity.BeatTodayPath", "WatchIdentity.BeatSessionPath" })
        {
            Assert.Contains(
                "[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = \"wear\", DataHost = \"*\", DataPath = " + path + ")]",
                code,
                StringComparison.Ordinal);
        }

        Assert.Equal(2, Regex.Matches(code, @"\[IntentFilter\(").Count);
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

        // The send takes an answer by its type, so the bytes that leave are BeatCodec's of a BeatToday or a SessionKept.
        var parameters = Regex.Matches(code, @"public static \w+(?:<\w+>)? OnceAsync\((?<parameters>[^)]*)\)")
            .Select(match => match.Groups["parameters"].Value)
            .ToList();
        Assert.Equal(2, parameters.Count);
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
}
