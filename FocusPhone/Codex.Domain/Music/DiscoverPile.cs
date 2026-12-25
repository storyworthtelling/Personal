using System.Text.Json;
using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>
/// One pick in the pile, in the form the screen shows it: what it is called, who made it, why it was picked and
/// what kind of thing it is. Deliberately not a <see cref="Track"/>: a pick is something the owner does not have.
/// </summary>
public sealed record CratePick(
    string Id, string Title, string Subtitle, string? ArtRef = null, string? Why = null,
    DiscoveryKind Kind = DiscoveryKind.Song, bool New = false);

/// <summary>
/// The week's picks as a pile on the desk (the owner's approved "Discover" board, Dec 2026): one on top, the rest
/// under it, dealt with one at a time. <b>Not for me</b> strikes the top pick and takes it off; <b>Later</b> takes it
/// off and keeps it for next week's pile (owner's ruling); a tap lays it at the bottom, as a hand does. Every one of
/// those is undone from the dog-ear, which puts the pick back on top.
///
/// Stateful, like the screen's other working state: the pile is what the page is moving through.
/// </summary>
public sealed class DiscoveryPile
{
    /// <summary>How many covers lie visibly under the top one. Past three a pile stops reading as a pile.</summary>
    public const int MaxUnder = 3;

    private readonly List<CratePick> picks;
    private readonly List<CratePick> pile;
    private readonly List<string> vetoed = [];
    private readonly List<string> held = [];

    public DiscoveryPile(
        IReadOnlyList<CratePick> picks, IEnumerable<string>? vetoed = null, IEnumerable<string>? held = null)
    {
        this.picks = [.. picks];
        var ids = this.picks.Select(pick => pick.Id).ToHashSet(StringComparer.Ordinal);

        // Decisions are restored, not trusted: one made on a pile that has since been replaced is forgotten.
        this.vetoed.AddRange((vetoed ?? []).Where(ids.Contains).Distinct());
        this.held.AddRange((held ?? []).Where(id => ids.Contains(id) && !this.vetoed.Contains(id)).Distinct());
        pile = [.. this.picks.Where(pick => !this.vetoed.Contains(pick.Id) && !this.held.Contains(pick.Id))];
    }

    public IReadOnlyList<CratePick> Picks => picks;

    public IReadOnlyList<string> Vetoed => vetoed;

    /// <summary>The picks kept for next week.</summary>
    public IReadOnlyList<string> Held => held;

    public CratePick? Current => pile.Count == 0 ? null : pile[0];

    /// <summary>How many are under the top one.</summary>
    public int Remaining => Math.Max(0, pile.Count - 1);

    /// <summary>How many of those under the top one are new from the owner's artists.</summary>
    public int RemainingNew => pile.Skip(1).Count(pick => pick.New);

    /// <summary>Whether anything new from the owner's artists is still in the pile.</summary>
    public bool AnyNew => pile.Any(pick => pick.New);

    /// <summary>Every pick dealt with: there were picks, and none is left on the pile.</summary>
    public bool IsGoneThrough => picks.Count > 0 && pile.Count == 0;

    /// <summary>The covers lying under the top one, nearest first.</summary>
    public IReadOnlyList<CratePick> Under() => [.. pile.Skip(1).Take(MaxUnder)];

    public CratePick? PassOn() => TakeOff(vetoed);

    public CratePick? Later() => TakeOff(held);

    public void ToTheBottom()
    {
        if (pile.Count < 2)
        {
            return;
        }

        var top = pile[0];
        pile.RemoveAt(0);
        pile.Add(top);
    }

    /// <summary>Takes back a pass or a Later: the pick lies on top again, unmarked.</summary>
    public void Undo(string id)
    {
        var pick = picks.FirstOrDefault(candidate => candidate.Id == id);
        if (pick is null)
        {
            return;
        }

        vetoed.Remove(id);
        held.Remove(id);
        pile.RemoveAll(candidate => candidate.Id == id);
        pile.Insert(0, pick);
    }

    private CratePick? TakeOff(List<string> marks)
    {
        if (Current is not { } top)
        {
            return null;
        }

        pile.RemoveAt(0);
        marks.Add(top.Id);
        return top;
    }
}

/// <summary>Friday's new pile: what the owner's artists released, then what Later kept from the outgoing one, then the
/// recommender's picks.</summary>
public static class PileCarry
{
    public static IReadOnlyList<Recommendation> Next(
        IReadOnlyList<Recommendation> outgoing, IEnumerable<string> held, IReadOnlyList<Recommendation> fresh)
    {
        var keep = held.ToHashSet(StringComparer.Ordinal);
        var carried = outgoing.Where(pick => keep.Contains(Discoveries.Key(pick))).ToList();
        var carriedKeys = carried.Select(Discoveries.Key).ToHashSet(StringComparer.Ordinal);
        var rest = fresh.Where(pick => !carriedKeys.Contains(Discoveries.Key(pick))).ToList();

        // The pile opens with what the owner's artists released that week (the Score card's board 2), then Later's.
        return [.. rest.Where(pick => pick.FromYourArtist), .. carried, .. rest.Where(pick => !pick.FromYourArtist)];
    }
}

/// <summary>Where the pile's covers lie on the page: the board's own places on its 284dp column, scaled down to a
/// narrower one and centred at the board's size on a wider one.</summary>
public static class PileLayout
{
    public const float BoardWidthDp = 284;
    private const float BoardHeightDp = 282;

    private static readonly ClippingPlace BoardTop = new(40, 12, 240, 240, -1);

    // Nearest first: the board drew these under the top cover in the reverse order.
    private static readonly ClippingPlace[] BoardUnder =
    [
        new(44, 4, 230, 230, 3),
        new(36, 10, 230, 230, -6),
        new(52, 18, 230, 230, 7),
    ];

    public static ClippingPlace Top(float widthDp) => Scaled(BoardTop, widthDp);

    public static IReadOnlyList<ClippingPlace> Under(int count, float widthDp) =>
        [.. BoardUnder.Take(Math.Clamp(count, 0, BoardUnder.Length)).Select(place => Scaled(place, widthDp))];

    public static float HeightDp(float widthDp) => BoardHeightDp * Scale(widthDp);

    private static float Scale(float widthDp) => Math.Min(1f, widthDp / BoardWidthDp);

    private static ClippingPlace Scaled(ClippingPlace place, float widthDp)
    {
        var scale = Scale(widthDp);
        var offset = Math.Max(0, (widthDp - BoardWidthDp) / 2);
        return new(
            offset + (place.LeftDp * scale), place.TopDp * scale, place.WidthDp * scale, place.HeightDp * scale, place.Tilt);
    }
}

/// <summary>The pile's words.</summary>
public static class PileWords
{
    /// <summary>"Mara Lind · new this month · 10 songs": who made it, how new it is, and what it holds.</summary>
    public static string Line(string maker, DiscoveryKind kind, PickCover? cover, DateOnly today)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(maker))
        {
            parts.Add(maker.Trim());
        }

        if (cover?.Released is { } released && released <= today)
        {
            var days = today.DayNumber - released.DayNumber;
            if (days <= 7)
            {
                parts.Add("new this week");
            }
            else if (days <= 31)
            {
                parts.Add("new this month");
            }
        }

        if (kind == DiscoveryKind.Album && cover?.Songs is > 0 and var songs)
        {
            parts.Add(Quantities.Count(songs, "song"));
        }
        else if (kind == DiscoveryKind.Song && !string.IsNullOrWhiteSpace(cover?.Album))
        {
            parts.Add("from " + cover.Album.Trim());
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The quiet line under the header: the board's "New albums" while the pile is all albums.</summary>
    public static string Header(IReadOnlyCollection<DiscoveryKind> kinds, bool anyFromYourArtists = false) =>
        anyFromYourArtists ? "New from your artists first"
        : kinds.Count > 0 && kinds.All(kind => kind == DiscoveryKind.Album)
            ? "New albums, one at a time"
            : "New finds, one at a time";

    /// <summary>How many are left under the top one, the owner's artists' new ones named first (board 2).</summary>
    public static string Remaining(int count, int fromYourArtists = 0)
    {
        if (fromYourArtists <= 0 || count <= 0)
        {
            return count == 0 ? "The last one in the pile" : $"{Quantities.Number(count)} more in the pile";
        }

        var finds = count - fromYourArtists;
        var line = $"{Quantities.Number(fromYourArtists)} more new from your artists";
        return finds > 0 ? $"{line}, then {Quantities.Count(finds, "new find")}" : line;
    }

    /// <summary>The bar's primary: a record is listened to, a show is followed.</summary>
    public static string Primary(DiscoveryKind kind) => kind == DiscoveryKind.Podcast ? "Follow" : "Listen";

    public static string GoneThrough(int held) => held == 0
        ? "You’ve been through this week’s pile. The next one comes on Friday."
        : $"You’ve been through this week’s pile. {Quantities.Count(held, "pick")} come{(held == 1 ? "s" : string.Empty)} back on Friday.";
}

/// <summary>
/// A pick's cover, as the phone found it for something the owner does not have: the picture's file in the app's own
/// folder (null when none was found), how many songs, when it came out, and for a song the album it is from.
/// </summary>
public sealed record PickCover(string? File, int? Songs, DateOnly? Released, string? Album, DateTimeOffset LookedAt);

/// <summary>The covers found for the pile, keyed by pick. A look that found nothing is tried again after a week.</summary>
public sealed class PickCoverBook
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromDays(7);

    private readonly IReadOnlyDictionary<string, PickCover> covers;

    private PickCoverBook(IReadOnlyDictionary<string, PickCover> covers) => this.covers = covers;

    public static PickCoverBook Empty { get; } = new(new Dictionary<string, PickCover>());

    public IReadOnlyDictionary<string, PickCover> Covers => covers;

    public PickCover? Find(string key) => covers.TryGetValue(key, out var cover) ? cover : null;

    public bool NeedsLook(string key, DateTimeOffset now) =>
        Find(key) is not { } cover || (cover.File is null && now - cover.LookedAt > RetryAfter);

    public PickCoverBook With(string key, PickCover cover) =>
        new(new Dictionary<string, PickCover>(covers, StringComparer.Ordinal) { [key] = cover });

    public PickCoverBook KeepOnly(IEnumerable<string> keys)
    {
        var keep = keys.ToHashSet(StringComparer.Ordinal);
        return new(covers.Where(entry => keep.Contains(entry.Key)).ToDictionary(StringComparer.Ordinal));
    }

    /// <summary>The picture files this book holds that <paramref name="kept"/> no longer does.</summary>
    public IReadOnlyList<string> Dropped(PickCoverBook kept) =>
        [.. covers.Where(entry => entry.Value.File is not null && kept.Find(entry.Key) is null).Select(entry => entry.Value.File!)];
}

public static class PickCoverBookCodec
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static string Write(PickCoverBook book) => JsonSerializer.Serialize(book.Covers, Options);

    public static PickCoverBook Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return PickCoverBook.Empty;
        }

        try
        {
            var read = JsonSerializer.Deserialize<Dictionary<string, PickCover>>(json, Options) ?? [];
            return read.Aggregate(PickCoverBook.Empty, (book, entry) => book.With(entry.Key, entry.Value));
        }
        catch (JsonException)
        {
            return PickCoverBook.Empty;
        }
    }
}
