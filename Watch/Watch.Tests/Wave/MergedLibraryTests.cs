using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Watch.Domain;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The merged-library rule on the watch (A73, P14 W-6.1.5): a streamed track uses the same wave, words and controls as one
/// the owner has, and no message, word, type or id on the watch names a service or where a track lives. The one thing the
/// wrist knows is that a track plays only through the phone (A62), so that it can say "Needs your phone nearby" when the
/// phone is away; that is a flag, and it names nothing.
/// </summary>
public partial class MergedLibraryTests
{
    // Where a track lives, or what carries it, by any name the suite or the trade uses.
    [GeneratedRegex(@"(?i)tidal|spotify|youtube|deezer|apple|qobuz|drive|google|stream|service|provider|catalog|owned|local|offline|download|cloud|file|source|availab")]
    private static partial Regex ServiceWord();

    [Fact]
    public void NoServiceNamedOnTheWatch()
    {
        // 1. Nothing on the wire: no field and no value of any Wave message, a streamed track's included.
        var wire = new List<string>();
        foreach (var (name, message) in Messages)
        {
            using var json = JsonDocument.Parse(WaveCodec.Encode(message));
            wire.AddRange(Words(json.RootElement).Where(word => ServiceWord().IsMatch(word)).Select(word => $"{name}: {word}"));
        }
        Assert.True(wire.Count == 0, "A Wave message names where a track lives:\n" + string.Join("\n", wire));

        // 2. Nothing in the codec's frozen words or its enums' words.
        var words = typeof(WaveCodec).GetFields().Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Concat(Enum.GetValues<WaveMedium>().Select(WaveCodec.Word))
            .Concat(Enum.GetValues<WaveSide>().Select(WaveCodec.Word))
            .Concat(Enum.GetValues<LibraryPart>().Select(WaveCodec.Word))
            .Concat(Enum.GetValues<RemoteCommand>().Select(WaveCodec.Word))
            .Concat(Enum.GetValues<RemoteOutcome>().Select(WaveCodec.Word))
            .Concat(Enum.GetValues<WaveSignal>().Select(WaveCodec.Word))
            .Where(word => ServiceWord().IsMatch(word))
            .ToList();
        Assert.True(words.Count == 0, "A Wave wire word names a service:\n" + string.Join("\n", words));

        // 3. Nothing in the watch's own model: no Wave type, member or enum value is named for one.
        var named = typeof(WaveCodec).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(WaveCodec).Namespace && type.IsPublic)
            .SelectMany(type => new[] { type.Name }
                .Concat(type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(member => $"{type.Name}.{member.Name}")))
            .Where(name => ServiceWord().IsMatch(name))
            .ToList();
        Assert.True(named.Count == 0, "The watch's Wave model names a service:\n" + string.Join("\n", named));

        // 4. Nothing in the paths or the words the wrist shows.
        Assert.DoesNotContain(WatchIdentity.WavePaths, path => ServiceWord().IsMatch(path));
        Assert.DoesNotContain(new[] { WaveWords.PlayOnPhone, WaveWords.PlayingOnPhone, WaveWords.NeedsPhone }, line => ServiceWord().IsMatch(line));
    }

    [Fact]
    public void TheSourcesAreTheOneException()
    {
        // P14 C2: where an owned track or an episode lives crosses on one path of its own (/wave/source), modelled in one
        // namespace of its own, and is asked one item at a time; the screens' model above names none of it, and the guard's
        // third check sees the Wave namespace alone for that reason. Nothing else under Watch.Domain.Wave may.
        var sources = typeof(SourceCodec).Namespace;
        Assert.Equal("Watch.Domain.Wave.Sources", sources);
        Assert.DoesNotContain(WatchIdentity.WaveSourcePath, WatchIdentity.WavePaths);

        var elsewhere = typeof(WaveCodec).Assembly.GetTypes()
            .Where(type => type.IsPublic && type.Namespace is { } space && space.StartsWith("Watch.Domain.Wave", StringComparison.Ordinal) && space != sources)
            .Where(type => ServiceWord().IsMatch(type.Name))
            .Select(type => type.FullName)
            .ToList();
        Assert.True(elsewhere.Count == 0, "Only the sources contract may name where a track lives:\n" + string.Join("\n", elsewhere));

        // A library page, a queue or a position cannot carry a source: the library's codec knows none of its fields.
        var library = typeof(WaveCodec).GetFields().Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(SourceCodec.FileField, library);
        Assert.DoesNotContain(SourceCodec.AddressField, library);
        Assert.DoesNotContain(SourceCodec.StartField, library);

        // And a streamed track's whereabouts never cross: Score says it plays through the phone.
        Assert.Equal("phone", SourceCodec.Word(SourceRefusal.Phone));
    }

    [Fact]
    public void TheLogRelayIsNoLibraryContract()
    {
        // P14 C4: the wrist's own log lines cross on a path of their own, outside WavePaths, in a namespace of their own. They
        // carry no item, no whereabouts and no library field: only a level, a moment and a line WaveLog already restricts.
        Assert.Equal("Watch.Domain.Wave.Logs", typeof(Watch.Domain.Wave.Logs.WristLogCodec).Namespace);
        Assert.DoesNotContain(WatchIdentity.WaveLogPath, WatchIdentity.WavePaths);
        var fields = typeof(Watch.Domain.Wave.Logs.WristLogCodec).GetFields().Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();
        Assert.DoesNotContain(SourceCodec.FileField, fields);
        Assert.DoesNotContain(SourceCodec.AddressField, fields);
        Assert.DoesNotContain(fields, word => ServiceWord().IsMatch(word));
    }

    [Fact]
    public void AStreamedTrackIsAnOwnedTrackThatNeedsThePhone()
    {
        // The same fields in the same order; the flag is the one difference the wire carries.
        using var owned = JsonDocument.Parse(WaveCodec.Encode(new LibraryTracks(0, 1, Edition, [Owned])));
        using var streamed = JsonDocument.Parse(WaveCodec.Encode(new LibraryTracks(0, 1, Edition, [Streamed])));
        var ownedTrack = owned.RootElement.GetProperty("tracks")[0];
        var streamedTrack = streamed.RootElement.GetProperty("tracks")[0];

        Assert.Equal(ownedTrack.EnumerateObject().Select(field => field.Name), streamedTrack.EnumerateObject().Select(field => field.Name));
        Assert.False(ownedTrack.GetProperty("phone").GetBoolean());
        Assert.True(streamedTrack.GetProperty("phone").GetBoolean());
    }

    [Fact]
    public void TheIdsHideWhereATrackLives()
    {
        // A file the owner has and a streamed track are named the same way, and neither key shows through.
        var file = WaveIds.Track("1AbCdEfGhIjKlMnOp-file");
        var streamed = WaveIds.Track("tidal:track:123456");

        Assert.Equal("tb9735d595ab597f2", file);
        Assert.Equal("t4fdb749d751c0767", streamed);
        Assert.All(new[] { file, streamed }, id => Assert.DoesNotMatch(ServiceWord(), id));
    }

    [Fact]
    public void AStreamedTrackPlaysThroughThePhone()
    {
        Assert.Equal(StartPlan.OnPhone, PlaybackOwner.Start(WaveSide.Watch, phoneOnly: true, phoneNear: true, watchHeadphones: true));
        Assert.Equal(WaveSide.Phone, PlaybackOwner.PlayerAfter(StartPlan.OnPhone, WaveSide.Watch));
    }

    [Fact]
    public void WithThePhoneAwayAStreamedTrackStaysAndSaysWhy()
    {
        Assert.Equal(StartPlan.NeedsPhone, PlaybackOwner.Start(WaveSide.Watch, phoneOnly: true, phoneNear: false, watchHeadphones: true));
        Assert.Equal(WaveLine.NeedsPhone, PlaybackOwner.Line(null, phoneOnly: true, phoneNear: false));
        Assert.Equal("Needs your phone nearby", WaveWords.For(WaveLine.NeedsPhone));
    }

    [Fact]
    public void PlayingOnThePhoneLooksTheSameEitherWay()
    {
        // Owned or streamed, a track the phone plays says only where it plays (A73).
        Assert.Equal(PlaybackOwner.Line(WaveSide.Phone, phoneOnly: false, phoneNear: true), PlaybackOwner.Line(WaveSide.Phone, phoneOnly: true, phoneNear: true));
        Assert.Equal(WaveLine.PlayingOnPhone, PlaybackOwner.Line(WaveSide.Phone, phoneOnly: true, phoneNear: true));
    }

    [Fact]
    public void AStreamedTrackStaysOnThePhone()
    {
        var now = new NowPlaying(WaveSide.Phone, WaveMedium.Music, HarborLights, TimeSpan.FromSeconds(30), true, 1000, 50);

        var plan = PlaybackOwner.Move(now, TimeSpan.Zero, WaveSide.Watch, phoneOnly: true, phoneNear: true, watchHeadphones: true, Streamed.Length);

        Assert.Equal(MoveVerdict.StaysOnPhone, plan.Verdict);
        Assert.Null(plan.Plays);
    }

    [Fact]
    public void TheGuardSeesAService()
    {
        Assert.All(new[] { "tidal", "TidalTrack", "DriveFileId", "streaming", "Source", "isLocal", "Availability", "Spotify" },
            word => Assert.Matches(ServiceWord(), word));
        Assert.All(new[] { "phone", "watch", "Phone", "tracks", "albumArtist", "resumeAt", "Needs your phone nearby" },
            word => Assert.DoesNotMatch(ServiceWord(), word));
    }

    // Every property name and every string value in a JSON document.
    private static IEnumerable<string> Words(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    yield return property.Name;
                    foreach (var word in Words(property.Value))
                    {
                        yield return word;
                    }
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var word in Words(item))
                    {
                        yield return word;
                    }
                }
                break;
            case JsonValueKind.String:
                yield return element.GetString()!;
                break;
        }
    }
}
