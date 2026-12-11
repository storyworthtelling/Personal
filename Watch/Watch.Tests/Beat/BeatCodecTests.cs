using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Updates;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Beat's contracts (plan §2.5, P14 D1): every message an integer <c>v</c> and UTF-8 JSON, read for the path it came on; a
/// newer <c>v</c> refused before anything else is read; and a malformed, misplaced, unknown, duplicated or over-limit field
/// refusing the whole message, so nothing rides beside a session that the codec did not name: a birthdate least of all (A24).
/// </summary>
public class BeatCodecTests
{
    private static ContractRead<BeatMessage> Decode(string path, string json) => BeatCodec.Decode(path, Encoding.UTF8.GetBytes(json));

    private static JsonObject Json(string name) => JsonNode.Parse(BeatCodec.Encode(Messages[name]))!.AsObject();

    // A fixture's JSON with one field set to the JSON given (or removed, for null), by a path of names and indexes.
    private static string Changed(string name, string at, string? value)
    {
        var root = Json(name);
        var parts = at.Split('/');
        JsonNode node = root;
        foreach (var part in parts[..^1])
        {
            node = int.TryParse(part, out var index) ? node.AsArray()[index]! : node.AsObject()[part]!;
        }
        var last = parts[^1];
        if (node is JsonArray array)
        {
            array[int.Parse(last)] = value is null ? null : JsonNode.Parse(value);
        }
        else if (value is null)
        {
            node.AsObject().Remove(last);
        }
        else
        {
            node.AsObject()[last] = JsonNode.Parse(value);
        }
        return root.ToJsonString();
    }

    [Theory]
    [MemberData(nameof(BeatFixtures.Names), MemberType = typeof(BeatFixtures))]
    public void EveryMessageRoundTrips(string name)
    {
        var sent = Messages[name];
        var bytes = BeatCodec.Encode(sent);

        var read = BeatCodec.Decode(sent.Path, bytes);

        Assert.True(read.Accepted, $"{name}: {read.Refusal}");
        Assert.Equal(BeatCodec.Version, read.Version);
        Assert.Equal(sent, read.Message);
        Assert.Equal(bytes, BeatCodec.Encode(read.Message!));
    }

    [Theory]
    [MemberData(nameof(BeatFixtures.Names), MemberType = typeof(BeatFixtures))]
    public void EveryMessageCarriesAnIntegerV(string name)
    {
        using var json = JsonDocument.Parse(BeatCodec.Encode(Messages[name]));

        Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("v").ValueKind);
        Assert.Equal(BeatCodec.Version, json.RootElement.GetProperty("v").GetInt32());
    }

    [Fact]
    public void EveryMessageIsVersionOne()
    {
        // Release E fix round: the dinner hour moved off beat/today onto its own path, so today is release D's v1 shape again and
        // a watch still on release D reads every answer it asks for. A new path is a new ask, not a new version.
        Assert.Equal(1, BeatCodec.Version);
    }

    [Fact]
    public void TodayCarriesNoDinnerHour()
    {
        // A release-D watch refuses a today with a field it doesn't know, and would lose the whole workout with it.
        Assert.DoesNotContain(typeof(BeatToday).GetProperties(), property => property.Name.Contains("Dinner", StringComparison.Ordinal));
        var json = Json("today");
        json["dinner"] = JsonNode.Parse("{\"at\":1080,\"length\":60,\"away\":\"away\"}");

        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatTodayPath, json.ToJsonString()).Refusal);
    }

    [Fact]
    public void TheDinnerHourTravelsAsMinutesAndAWord()
    {
        // A28: the hour, its length and whether the phone judged the person away, home, or couldn't tell. Nothing about where, or why.
        var dinner = Json("away at dinner");

        Assert.Equal(["v", "kind", "at", "length", "away"], dinner.Select(field => field.Key));
        Assert.Equal("dinner", dinner["kind"]!.GetValue<string>());
        Assert.Equal(18 * 60, dinner["at"]!.GetValue<int>());
        Assert.Equal(60, dinner["length"]!.GetValue<int>());
        Assert.Equal("away", dinner["away"]!.GetValue<string>());
        Assert.Equal("home", Json("home at dinner")["away"]!.GetValue<string>());
        Assert.Equal("unknown", Json("unknown at dinner")["away"]!.GetValue<string>());
        var read = Assert.IsType<DinnerTonight>(BeatCodec.Decode(WatchIdentity.BeatDinnerPath, BeatCodec.Encode(Messages["home at dinner"])).Message);
        Assert.Equal(HomeAtDinner, read.Dinner);
    }

    [Fact]
    public void NoHourAndAnUnreadEveningAreTheirOwnShapes()
    {
        // The household gave no hour: nothing to time. The phone couldn't tell, not even the hour: the wrist keeps what it has.
        Assert.Equal(["v", "kind"], Json("no dinner hour").Select(field => field.Key));
        Assert.Equal(["v", "kind", "away"], Json("dinner unread").Select(field => field.Key));
        Assert.Equal("unknown", Json("dinner unread")["away"]!.GetValue<string>());
        Assert.Equal(["v", "kind"], Json("dinner ask").Select(field => field.Key));
        Assert.Equal("ask", Json("dinner ask")["kind"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("\"away\"")]
    [InlineData("\"home\"")]
    public void AJudgementWithNoHourIsUnreadable(string word)
    {
        // Only "couldn't tell" may come without the hour.
        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatDinnerPath, "{\"v\":1,\"kind\":\"dinner\",\"away\":" + word + "}").Refusal);
    }

    [Theory]
    [InlineData("at", "-1")]
    [InlineData("at", "1440")]
    [InlineData("at", "1080.5")]
    [InlineData("at", null)]
    [InlineData("length", "0")]
    [InlineData("length", "361")]
    [InlineData("length", null)]
    [InlineData("away", "\"yes\"")]
    [InlineData("away", "true")]
    [InlineData("away", "1")]
    [InlineData("away", null)]
    [InlineData("where", "\"out\"")]
    public void AMalformedDinnerIsUnreadable(string at, string? value)
    {
        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatDinnerPath, Changed("away at dinner", at, value)).Refusal);
    }

    [Fact]
    public void ADinnerRunningPastMidnightIsUnreadable()
    {
        var json = Json("away at dinner");
        json["at"] = 23 * 60;
        json["length"] = 61;

        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatDinnerPath, json.ToJsonString()).Refusal);
        json["length"] = 60;
        Assert.True(Decode(WatchIdentity.BeatDinnerPath, json.ToJsonString()).Accepted);
    }

    [Fact]
    public void ADinnerAnswerIsReadOnlyOnItsPath()
    {
        Assert.False(BeatCodec.Decode(WatchIdentity.BeatTodayPath, BeatCodec.Encode(Messages["away at dinner"])).Accepted);
        Assert.IsType<DinnerAsk>(BeatCodec.Decode(WatchIdentity.BeatDinnerPath, BeatCodec.Encode(Messages["dinner ask"])).Message);
        Assert.IsType<TodayAsk>(BeatCodec.Decode(WatchIdentity.BeatTodayPath, BeatCodec.Encode(Messages["today ask"])).Message);
    }

    [Theory]
    [MemberData(nameof(BeatFixtures.Names), MemberType = typeof(BeatFixtures))]
    public void EveryMessageTravelsOnABeatPath(string name)
    {
        Assert.Contains(Messages[name].Path, WatchIdentity.BeatPaths);
    }

    [Fact]
    public void TodayKeepsEveryField()
    {
        var today = Assert.IsType<BeatToday>(BeatCodec.Decode(WatchIdentity.BeatTodayPath, BeatCodec.Encode(Messages["swapped"])).Message);

        Assert.Equal(Day, today.Day);
        Assert.Equal(new MorningChange(ChangeKind.Swapped, BeatKind.Run), today.Change);
        var workout = Assert.IsType<BeatWorkout>(today.Workout);
        Assert.Equal(StrengthId, workout.Id);
        Assert.Equal(BeatKind.Strength, workout.Kind);
        Assert.Equal(TimeSpan.FromMinutes(35), workout.Length);
        Assert.Equal(3, workout.Zone);
        Assert.Equal([98, 115, 132, 149, 166], workout.Limits!.Floors);
        Assert.Equal(183, workout.Limits.Maximum);
        Assert.Equal([Squat, PushUp, Plank], workout.Exercises);
    }

    [Fact]
    public void AWorkoutWithNoLimitsTravelsWithoutThem()
    {
        // P14 D2: with no birthdate and too little history the phone has no limits to send (W-8.1.3), so the workout goes
        // without them and Ease off stays quiet on the wrist, rather than judging against numbers nobody worked out.
        var bare = new BeatToday(Day, Strength with { Limits = null }, MorningChange.None);
        var json = JsonNode.Parse(BeatCodec.Encode(bare))!["workout"]!.AsObject();

        Assert.DoesNotContain(json, field => field.Key is "floors" or "maximum");
        var read = Assert.IsType<BeatToday>(BeatCodec.Decode(WatchIdentity.BeatTodayPath, BeatCodec.Encode(bare)).Message);
        Assert.Null(read.Workout!.Limits);
        Assert.Equal(bare, read);
    }

    [Theory]
    [InlineData("workout/floors")]
    [InlineData("workout/maximum")]
    public void HalfTheLimitsIsUnreadable(string at)
    {
        // The floors and the maximum travel together or not at all.
        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatTodayPath, Changed("today", at, null)).Refusal);
    }

    [Fact]
    public void ARestDayIsTheDayAlone()
    {
        Assert.Equal(["v", "kind", "day", "change"], Json("rest day").Select(field => field.Key));
        var today = Assert.IsType<BeatToday>(BeatCodec.Decode(WatchIdentity.BeatTodayPath, BeatCodec.Encode(Messages["rest day"])).Message);
        Assert.Null(today.Workout);
        Assert.Equal(MorningChange.None, today.Change);
    }

    [Fact]
    public void ASkipSaysWhatWasSkipped()
    {
        Assert.Equal(["v", "kind", "day", "change", "from"], Json("skipped").Select(field => field.Key));
    }

    [Fact]
    public void TheSessionKeepsEveryField()
    {
        var session = Assert.IsType<BeatSession>(BeatCodec.Decode(WatchIdentity.BeatSessionPath, BeatCodec.Encode(Recorded)).Message);

        Assert.Equal("beat-1", session.Id);
        Assert.Equal(StrengthId, session.Workout);
        Assert.Equal((T0, T0.AddMinutes(38), SessionEnd.Done), (session.Start, session.End, session.Ended));
        Assert.Equal(Recorded.Heart, session.Heart);
        Assert.Equal(Recorded.Cadence, session.Cadence);
        Assert.Equal(Recorded.Sets, session.Sets);
        Assert.Equal(Recorded.EaseOffs, session.EaseOffs);
    }

    [Fact]
    public void ASeriesIsPairsOfSecondsAndReadings()
    {
        var heart = Json("session")["heart"]!.AsArray();

        Assert.Equal("[[5,92],[10,110],[15,131]]", heart.ToJsonString());
        Assert.Equal("[[0,150],[30,168]]", Json("run session")["cadence"]!.ToJsonString());
    }

    [Fact]
    public void LengthsAndInstantsAreMilliseconds()
    {
        Assert.Equal(T0.ToUnixTimeMilliseconds(), Json("session")["start"]!.GetValue<long>());
        Assert.Equal(35 * 60_000, Json("today")["workout"]!["length"]!.GetValue<long>());
        Assert.Equal(45_000, Json("today")["workout"]!["exercises"]![0]!["rest"]!.GetValue<long>());
    }

    [Fact]
    public void TheDayIsADate()
    {
        Assert.Equal("2026-03-14", Json("today")["day"]!.GetValue<string>());
    }

    [Fact]
    public void ANewerVersionIsRefused()
    {
        var read = Decode(WatchIdentity.BeatTodayPath, "{\"v\":2,\"kind\":\"ask\"}");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
        Assert.Null(read.Message);
    }

    [Fact]
    public void ANewerVersionIsRefusedBeforeItsKindIsRead()
    {
        var read = Decode(WatchIdentity.BeatSessionPath, "{\"v\":9,\"kind\":\"anything\",\"birthdate\":\"1980-01-01\"}");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(9, read.Version);
    }

    [Theory]
    // the envelope
    [InlineData("today ask", "v", null)]
    [InlineData("today ask", "v", "\"1\"")]
    [InlineData("today ask", "v", "0")]
    [InlineData("today ask", "kind", "\"today\"")]
    [InlineData("today", "kind", null)]
    // the day and the morning's change
    [InlineData("today", "day", "\"14/03/2026\"")]
    [InlineData("today", "day", "\"2026-02-30\"")]
    [InlineData("today", "day", null)]
    [InlineData("today", "change", "\"moved\"")]
    [InlineData("today", "change", null)]
    [InlineData("today", "from", "\"run\"")]
    [InlineData("swapped", "from", null)]
    [InlineData("swapped", "from", "\"strength\"")]
    [InlineData("swapped", "from", "\"yoga\"")]
    [InlineData("skipped", "from", null)]
    [InlineData("rest day", "change", "\"swapped\"")]
    // the workout
    [InlineData("today", "workout/id", "\"t0123456789abcdef\"")]
    [InlineData("today", "workout/id", "\"sam-tuesday-strength\"")]
    [InlineData("today", "workout/sport", "\"yoga\"")]
    [InlineData("today", "workout/length", "0")]
    [InlineData("today", "workout/length", "21600001")]
    [InlineData("today", "workout/zone", "0")]
    [InlineData("today", "workout/zone", "6")]
    [InlineData("today", "workout/floors", "[98,115,132,149]")]
    [InlineData("today", "workout/floors", "[98,115,132,149,166,170]")]
    [InlineData("today", "workout/floors", "[98,132,115,149,166]")]
    [InlineData("today", "workout/floors", "[98,98,132,149,166]")]
    [InlineData("today", "workout/floors", "[20,115,132,149,166]")]
    [InlineData("today", "workout/floors/0", "98.5")]
    [InlineData("today", "workout/maximum", "166")]
    [InlineData("today", "workout/maximum", "251")]
    [InlineData("today", "workout/exercises", "[]")]
    [InlineData("today", "workout/exercises/0/name", "\"\"")]
    [InlineData("today", "workout/exercises/0/name", "\"   \"")]
    [InlineData("today", "workout/exercises/0/name", null)]
    [InlineData("today", "workout/exercises/0/sets", "0")]
    [InlineData("today", "workout/exercises/0/sets", "21")]
    [InlineData("today", "workout/exercises/0/reps", "-1")]
    [InlineData("today", "workout/exercises/0/reps", "101")]
    [InlineData("today", "workout/exercises/0/reps", "0")]
    [InlineData("today", "workout/exercises/0/rest", "600001")]
    [InlineData("today", "workout/exercises/0/rest", "-1")]
    [InlineData("today", "workout/exercises/0/tempoLow", "0")]
    [InlineData("today", "workout/exercises/0/tempoLow", "130")]
    [InlineData("today", "workout/exercises/0/tempoHigh", "241")]
    [InlineData("today", "workout/exercises/1/tempoLow", "100")]
    [InlineData("today", "workout/exercises/0/tempoLow", "39")]
    [InlineData("today", "workout/exercises/2/length", "0")]
    // the session
    [InlineData("session", "id", "\"Beat One\"")]
    [InlineData("session", "workout", "\"beat-1\"")]
    [InlineData("session", "start", "-1")]
    [InlineData("session", "ended", "\"abandoned\"")]
    [InlineData("session", "heart/0", "[5]")]
    [InlineData("session", "heart/0", "[5,92,1]")]
    [InlineData("session", "heart/0", "{\"at\":5,\"bpm\":92}")]
    [InlineData("session", "heart/0", "[5,24]")]
    [InlineData("session", "heart/0", "[5,251]")]
    [InlineData("session", "heart/0", "[5.5,92]")]
    [InlineData("session", "heart/1", "[5,110]")]
    [InlineData("session", "heart/2", "[2281,131]")]
    [InlineData("session", "cadence/1", "[10,301]")]
    [InlineData("session", "cadence/1", "[2,12]")]
    [InlineData("session", "metres", "-1")]
    [InlineData("session", "metres", "200001")]
    [InlineData("session", "sets/0/exercise", "30")]
    [InlineData("session", "sets/0/set", "0")]
    [InlineData("session", "sets/0/reps", "101")]
    [InlineData("session", "sets/0/at", "2281")]
    [InlineData("session", "easeOffs/0/why", "\"tired\"")]
    [InlineData("session", "easeOffs/0/at", "-1")]
    [InlineData("kept", "id", "\"Beat 1\"")]
    [InlineData("kept", "id", null)]
    public void AMalformedMessageIsUnreadable(string name, string at, string? value)
    {
        var read = Decode(Messages[name].Path, Changed(name, at, value));

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
        Assert.Null(read.Message);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6 * 3_600_000 + 1)]
    public void ASessionEndsAfterItBeganAndWithinTheLongest(long millisecondsAfterStart)
    {
        // Instants are computed from the fixture rather than typed out: a run of thirteen digits reads as a card number.
        var end = (T0.ToUnixTimeMilliseconds() + millisecondsAfterStart).ToString(System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatSessionPath, Changed("session", "end", end)).Refusal);
    }

    [Theory]
    [MemberData(nameof(BeatFixtures.Names), MemberType = typeof(BeatFixtures))]
    public void AnUnknownFieldRefusesTheMessage(string name)
    {
        var json = Json(name);
        json["note"] = "anything";

        Assert.Equal(ContractRefusal.Unreadable, Decode(Messages[name].Path, json.ToJsonString()).Refusal);
    }

    [Theory]
    [InlineData("today", "workout")]
    [InlineData("today", "workout/exercises/0")]
    [InlineData("session", "sets/0")]
    [InlineData("session", "easeOffs/0")]
    public void AnUnknownFieldInsideAnItemRefusesTheMessage(string name, string at)
    {
        var root = Json(name);
        JsonNode item = root;
        foreach (var part in at.Split('/'))
        {
            item = int.TryParse(part, out var index) ? item.AsArray()[index]! : item.AsObject()[part]!;
        }
        item.AsObject()["note"] = "anything";

        Assert.Equal(ContractRefusal.Unreadable, Decode(Messages[name].Path, root.ToJsonString()).Refusal);
    }

    [Theory]
    [InlineData("birthdate", "\"1980-01-01\"")]
    [InlineData("age", "46")]
    [InlineData("born", "1980")]
    public void ABirthdateNeverRidesOnToday(string field, string value)
    {
        // A24: only the limits travel. A field that says how old someone is refuses the whole message, wherever it is put.
        var top = Json("today");
        top[field] = JsonNode.Parse(value);
        var inside = Json("today");
        inside["workout"]!.AsObject()[field] = JsonNode.Parse(value);

        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatTodayPath, top.ToJsonString()).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, Decode(WatchIdentity.BeatTodayPath, inside.ToJsonString()).Refusal);
    }

    [Fact]
    public void ADuplicatedFieldRefusesTheMessage()
    {
        var read = Decode(WatchIdentity.BeatSessionPath, "{\"v\":1,\"kind\":\"kept\",\"id\":\"beat-1\",\"id\":\"beat-2\"}");

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"today\"")]
    [InlineData("{}")]
    public void NothingIsUnreadable(string? json)
    {
        var read = BeatCodec.Decode(WatchIdentity.BeatTodayPath, json is null ? null : Encoding.UTF8.GetBytes(json));

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    [Theory]
    [MemberData(nameof(BeatFixtures.Names), MemberType = typeof(BeatFixtures))]
    public void AKindIsReadOnlyOnItsOwnPath(string name)
    {
        var sent = Messages[name];
        var bytes = BeatCodec.Encode(sent);

        foreach (var path in WatchIdentity.BeatPaths.Where(path => path != sent.Path))
        {
            // The two asks are the same bytes, each read as its own path's ask (release E fix round); nothing else reads at all.
            var read = BeatCodec.Decode(path, bytes);
            Assert.True(!read.Accepted || (read.Message is TodayAsk or DinnerAsk && read.Message.Path == path), $"{name} was read on {path}");
        }
    }

    [Theory]
    [InlineData(WatchIdentity.DashPeoplePath)]
    [InlineData(WatchIdentity.WaveQueuePath)]
    [InlineData(WatchIdentity.GoogleKeysPath)]
    [InlineData("/beat/day")]
    [InlineData("/beat/")]
    [InlineData(null)]
    public void NoOtherPathReadsABeatMessage(string? path)
    {
        Assert.Equal(ContractRefusal.Unreadable, BeatCodec.Decode(path, BeatCodec.Encode(Messages["today ask"])).Refusal);
    }

    [Fact]
    public void TooLargeIsUnreadable()
    {
        var padding = new string(' ', BeatLimits.MaxBytes);
        var read = Decode(WatchIdentity.BeatTodayPath, "{\"v\":1,\"kind\":\"ask\"}" + padding);

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    public static IEnumerable<object[]> PastALimit()
    {
        var points = Enumerable.Range(0, BeatLimits.SeriesPoints + 1).Select(second => new HeartPoint(TimeSpan.FromSeconds(second), 120)).ToList();
        var steps = Enumerable.Range(0, BeatLimits.SeriesPoints + 1).Select(second => new CadencePoint(TimeSpan.FromSeconds(second), 160)).ToList();
        yield return ["heart", Recorded with { Heart = points }];
        yield return ["cadence", Recorded with { Cadence = steps }];
        yield return ["sets", Recorded with { Sets = [.. Enumerable.Repeat(new SetDone(0, 1, 10, TimeSpan.FromSeconds(60)), BeatLimits.SetsDone + 1)] }];
        yield return ["ease offs", Recorded with { EaseOffs = [.. Enumerable.Repeat(new EaseOffMark(TimeSpan.FromSeconds(60), EaseOffReason.AboveMaximum), BeatLimits.EaseOffs + 1)] }];
        yield return ["session length", Recorded with { End = T0 + BeatLimits.Session + TimeSpan.FromSeconds(1) }];
        yield return ["exercises", new BeatToday(Day, Strength with { Exercises = [.. Enumerable.Repeat(Squat, BeatLimits.Exercises + 1)] }, MorningChange.None)];
        yield return ["name", new BeatToday(Day, Strength with { Exercises = [Squat with { Name = new string('x', BeatLimits.Name + 1) }] }, MorningChange.None)];
    }

    [Theory]
    [MemberData(nameof(PastALimit))]
    public void PastALimitIsUnreadable(string what, BeatMessage message)
    {
        var read = BeatCodec.Decode(message.Path, BeatCodec.Encode(message));

        Assert.True(read.Refusal == ContractRefusal.Unreadable, what);
    }

    [Fact]
    public void TheFullestMessagesFitTheBudget()
    {
        // Every series at its limit, every number at its widest, every name at its longest in three-byte characters.
        const char Wide = '漢';
        var end = T0 + BeatLimits.Session;
        var last = (int)BeatLimits.Session.TotalSeconds;
        var spacing = last / BeatLimits.SeriesPoints;
        var session = new BeatSession(new string('s', BeatIds.MaxActLength), StrengthId, T0, end, SessionEnd.Stopped,
            [.. Enumerable.Range(0, BeatLimits.SeriesPoints).Select(index => new HeartPoint(TimeSpan.FromSeconds(last - (BeatLimits.SeriesPoints - 1 - index) * spacing), BeatLimits.HighestHeart))],
            [.. Enumerable.Range(0, BeatLimits.SeriesPoints).Select(index => new CadencePoint(TimeSpan.FromSeconds(last - (BeatLimits.SeriesPoints - 1 - index) * spacing), BeatLimits.Cadence))],
            BeatLimits.Metres,
            [.. Enumerable.Repeat(new SetDone(BeatLimits.Exercises - 1, BeatLimits.Sets, BeatLimits.Reps, BeatLimits.Session), BeatLimits.SetsDone)],
            [.. Enumerable.Repeat(new EaseOffMark(BeatLimits.Session, EaseOffReason.NotRecovering), BeatLimits.EaseOffs)]);
        var exercise = new BeatExercise(new string(Wide, BeatLimits.Name), BeatLimits.Sets, BeatLimits.Reps, BeatLimits.Session, BeatLimits.Rest,
            BeatLimits.FastestTempo, BeatLimits.FastestTempo);
        var today = new BeatToday(Day, Strength with { Length = BeatLimits.Session, Exercises = [.. Enumerable.Repeat(exercise, BeatLimits.Exercises)] },
            new MorningChange(ChangeKind.Swapped, BeatKind.Treadmill));

        Assert.All(new BeatMessage[] { session, today }, message =>
        {
            var bytes = BeatCodec.Encode(message);
            Assert.True(bytes.Length <= BeatLimits.MaxBytes, $"{message.GetType().Name}: {bytes.Length} bytes");
            Assert.True(BeatCodec.Decode(message.Path, bytes).Accepted, message.GetType().Name);
        });
    }

    [Fact]
    public void TheLimitsAreTheDecidedOnes()
    {
        // Chosen, not measured (P14 D1): the fullest session fits the 64 KB Dash's and Wave's messages keep.
        Assert.Equal(64 * 1024, BeatLimits.MaxBytes);
        Assert.Equal((30, 40, 20, 100), (BeatLimits.Exercises, BeatLimits.Name, BeatLimits.Sets, BeatLimits.Reps));
        Assert.Equal((TimeSpan.FromMinutes(10), TimeSpan.FromHours(6)), (BeatLimits.Rest, BeatLimits.Session));
        Assert.Equal((40, 240, 25, 250, 300), (BeatLimits.SlowestTempo, BeatLimits.FastestTempo, BeatLimits.LowestHeart, BeatLimits.HighestHeart, BeatLimits.Cadence));
        Assert.Equal((1440, 200, 50, 200_000), (BeatLimits.SeriesPoints, BeatLimits.SetsDone, BeatLimits.EaseOffs, BeatLimits.Metres));
    }

    [Fact]
    public void TheWordsAreFrozen()
    {
        Assert.Equal(["strength", "run", "walk", "treadmill", "cycle", "row", "mobility"], Enum.GetValues<BeatKind>().Select(BeatCodec.Word));
        Assert.Equal(["none", "swapped", "skipped"], Enum.GetValues<ChangeKind>().Select(BeatCodec.Word));
        Assert.Equal(["done", "stopped"], Enum.GetValues<SessionEnd>().Select(BeatCodec.Word));
        Assert.Equal(["above-maximum", "not-recovering"], Enum.GetValues<EaseOffReason>().Select(BeatCodec.Word));
    }

    [Fact]
    public void TheWireNamesAreFrozen()
    {
        Assert.Equal(
            ["v", "kind", "ask", "today", "session", "kept", "day", "workout", "change", "from", "id", "sport", "length", "zone", "floors", "maximum",
                "exercises", "name", "sets", "reps", "rest", "tempoLow", "tempoHigh", "start", "end", "ended", "heart", "cadence", "metres",
                "exercise", "set", "at", "easeOffs", "why", "dinner", "away"],
            typeof(BeatCodec).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                .Select(field => (string)field.GetRawConstantValue()!));
    }

    [Fact]
    public void NoWireWordSaysHowOldAnyoneIs()
    {
        var words = typeof(BeatCodec).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!);

        Assert.DoesNotContain(words, word => word.Contains("birth", StringComparison.OrdinalIgnoreCase)
            || word.Contains("age", StringComparison.OrdinalIgnoreCase) || word.Contains("born", StringComparison.OrdinalIgnoreCase));

        // Chunk E2: nor where anyone is. The dinner hour says away, never a place.
        Assert.DoesNotContain(words, word => word.Contains("place", StringComparison.OrdinalIgnoreCase)
            || word.Contains("location", StringComparison.OrdinalIgnoreCase) || word.Contains("lat", StringComparison.OrdinalIgnoreCase));
    }
}
