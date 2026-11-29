using System.Text.Encodings.Web;
using System.Text.Json;
using Watch.Domain.Updates;

namespace Watch.Domain.Wave.Sources;

/// <summary>
/// The sources contract's codec (P14 C2): UTF-8 JSON with an integer <c>v</c> and a <c>kind</c>, read on
/// <see cref="WatchIdentity.WaveSourcePath"/> only, as strict as <see cref="WaveCodec"/>: each kind carries exactly its own
/// fields, once each. A newer <c>v</c> is refused before anything else is read. A file is a Drive file id's shape and
/// nothing else (<see cref="IsFile"/>), so no other key, a streaming service's included, can ride in its place; an address
/// is an absolute web address (<see cref="IsAddress"/>).
/// </summary>
public static class SourceCodec
{
    public const int Version = 1;

    /// <summary>The most one encoded message may be: one id and one address, the longest written in three-byte characters.</summary>
    public const int MaxBytes = 8 * 1024;

    /// <summary>The longest Drive file id taken.</summary>
    public const int FileLength = 128;

    /// <summary>The longest address taken.</summary>
    public const int AddressLength = 2048;

    // Wire words, frozen.
    public const string VersionField = "v";
    public const string KindField = "kind";
    public const string AskKind = "ask";
    public const string TrackKind = "track";
    public const string EpisodeKind = "episode";
    public const string NoneKind = "none";
    public const string IdField = "id";
    public const string FileField = "file";
    public const string StartField = "start";
    public const string LengthField = "length";
    public const string AddressField = "address";
    public const string WhyField = "why";

    // Wire words, frozen, in the enum's order.
    private static readonly string[] RefusalWords = ["phone", "unknown"];

    private static readonly string[] Envelope = [VersionField, KindField];

    private static readonly long LongestLength = (long)WaveLimits.Length.TotalMilliseconds;

    // An address is written as itself, not as \uXXXX, so the longest keeps to its budget: JSON between two of the suite's
    // own apps, never HTML, as WaveCodec's.
    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Encode(SourceMessage message)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, Version);
            switch (message)
            {
                case SourceAsk ask:
                    writer.WriteString(KindField, AskKind);
                    writer.WriteString(IdField, ask.Id);
                    break;
                case TrackSource track:
                    writer.WriteString(KindField, TrackKind);
                    writer.WriteString(IdField, track.Id);
                    writer.WriteString(FileField, track.File);
                    writer.WriteNumber(StartField, (long)track.Start.TotalMilliseconds);
                    writer.WriteNumber(LengthField, (long)track.Length.TotalMilliseconds);
                    break;
                case EpisodeSource episode:
                    writer.WriteString(KindField, EpisodeKind);
                    writer.WriteString(IdField, episode.Id);
                    writer.WriteString(AddressField, episode.Address);
                    break;
                case NoSource none:
                    writer.WriteString(KindField, NoneKind);
                    writer.WriteString(IdField, none.Id);
                    writer.WriteString(WhyField, Word(none.Why));
                    break;
                default:
                    throw new ArgumentException($"{message.GetType().Name} is not a sources message.", nameof(message));
            }
            writer.WriteEndObject();
        }
        return json.ToArray();
    }

    /// <summary>The message that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<SourceMessage> Decode(string? path, byte[]? bytes)
    {
        if (!string.Equals(path, WatchIdentity.WaveSourcePath, StringComparison.Ordinal)
            || bytes is null || bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            return ContractRead<SourceMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ContractRead<SourceMessage>.Refused(ContractRefusal.Unreadable, 0);
            }

            var version = ContractVersion.Of(root, VersionField);
            if (version <= 0)
            {
                return ContractRead<SourceMessage>.Refused(ContractRefusal.Unreadable, 0);
            }
            if (version > Version)
            {
                return ContractRead<SourceMessage>.Refused(ContractRefusal.Newer, version);
            }

            var kind = root.TryGetProperty(KindField, out var said) && said.ValueKind == JsonValueKind.String ? said.GetString() : null;
            var message = Read(kind, root);
            return message is null
                ? ContractRead<SourceMessage>.Refused(ContractRefusal.Unreadable, version)
                : ContractRead<SourceMessage>.Read(message, version);
        }
        catch (JsonException)
        {
            // Not JSON: nothing in it can be trusted, so it is refused as unreadable, and the line says so.
            return ContractRead<SourceMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
    }

    public static string Word(SourceRefusal refusal) => RefusalWords[(int)refusal];

    /// <summary>A Drive file id's shape: 1 to <see cref="FileLength"/> letters, digits, hyphens or underscores.</summary>
    public static bool IsFile(string? file) =>
        file is { Length: > 0 and <= FileLength } && file.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    /// <summary>An absolute http or https address of at most <see cref="AddressLength"/> characters, with no space or control character.</summary>
    public static bool IsAddress(string? address) =>
        address is { Length: > 0 and <= AddressLength }
        && !address.Any(character => char.IsWhiteSpace(character) || char.IsControl(character))
        && Uri.TryCreate(address, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && !string.IsNullOrEmpty(uri.Host);

    private static SourceMessage? Read(string? kind, JsonElement root) => kind switch
    {
        AskKind => Exactly(root, [IdField]) && Id(root, out var asked) && (WaveIds.IsTrack(asked) || WaveIds.IsEpisode(asked)) ? new SourceAsk(asked) : null,
        TrackKind => ReadTrack(root),
        EpisodeKind => Exactly(root, [IdField, AddressField]) && Id(root, out var episode) && WaveIds.IsEpisode(episode)
            && Text(root, AddressField, AddressLength, out var address) && IsAddress(address)
                ? new EpisodeSource(episode, address)
                : null,
        NoneKind => Exactly(root, [IdField, WhyField]) && Id(root, out var none) && (WaveIds.IsTrack(none) || WaveIds.IsEpisode(none))
            && Pick(root, WhyField, out var why)
                ? new NoSource(none, (SourceRefusal)why)
                : null,
        _ => null,
    };

    private static TrackSource? ReadTrack(JsonElement root)
    {
        if (!Exactly(root, [IdField, FileField, StartField, LengthField]) || !Id(root, out var id) || !WaveIds.IsTrack(id)
            || !Text(root, FileField, FileLength, out var file) || !IsFile(file)
            || !Milliseconds(root, StartField, out var start) || !Milliseconds(root, LengthField, out var length)
            || start + length > LongestLength)
        {
            return null;
        }
        return new TrackSource(id, file, TimeSpan.FromMilliseconds(start), TimeSpan.FromMilliseconds(length));
    }

    // A message: the envelope's fields and the kind's own, each once, and no other.
    private static bool Exactly(JsonElement root, string[] fields)
    {
        string[] all = [.. Envelope, .. fields];
        var names = root.EnumerateObject().Select(property => property.Name).ToList();
        return names.Count == all.Length && names.Distinct(StringComparer.Ordinal).Count() == names.Count
            && names.All(name => all.Contains(name, StringComparer.Ordinal));
    }

    private static bool Id(JsonElement root, out string id) => Text(root, IdField, WaveIds.MaxActLength, out id);

    private static bool Text(JsonElement root, string field, int longest, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String
            || said.GetString() is not { } text || text.Length > longest)
        {
            return false;
        }
        value = text;
        return true;
    }

    private static bool Milliseconds(JsonElement root, string field, out long value)
    {
        value = 0;
        return root.TryGetProperty(field, out var said) && said.ValueKind == JsonValueKind.Number && said.TryGetInt64(out value)
            && value >= 0 && value <= LongestLength;
    }

    private static bool Pick(JsonElement root, string field, out int index)
    {
        index = -1;
        if (!root.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        index = Array.IndexOf(RefusalWords, said.GetString());
        return index >= 0;
    }
}
