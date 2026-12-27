using System.Text.Json;

namespace Codex.Domain.Books;

/// <summary>How far a scanned book has come on its way from pages to an epub.</summary>
/// <param name="Asked">Each doubt Claude has been asked about, and by how many of the two models.</param>
/// <param name="Going">The owner has asked for the book and Claude hasn't finished with it, so it goes on when Plate next opens.</param>
/// <param name="Made">The epub is made and waits to reach Drive.</param>
public sealed record BookMaking(IReadOnlyList<PageFix> Fixes, IReadOnlyDictionary<string, int> Asked, bool Going = false, bool Made = false)
{
    public static readonly BookMaking Fresh = new([], new Dictionary<string, int>());

    // A verse that wasn't found has no word of its own to be known by.
    public static string Key(string page, PageDoubt doubt) => doubt.Kind == DoubtKind.VerseWithoutPlace ? $"{page}/{doubt.Kind}/{doubt.Words}" : FormattableString.Invariant($"{page}/{doubt.Kind}/{doubt.Where.Right:0.#}/{doubt.Where.Bottom:0.#}");

    public BookMaking With(IEnumerable<PageFix> fixes)
    {
        var added = fixes.ToList();
        return this with
        {
            Fixes = [.. Fixes.Where(held => !added.Any(fix => fix.Page == held.Page && fix.Kind == held.Kind && fix.Where == held.Where)), .. added],
        };
    }

    public BookMaking HavingAsked(IEnumerable<string> doubts, int models)
    {
        var asked = new Dictionary<string, int>(Asked);
        foreach (var doubt in doubts)
        {
            asked[doubt] = models;
        }
        return this with { Asked = asked };
    }

    /// <summary>The owner has said a reading of Claude's is right.</summary>
    public BookMaking Checked(PageFix fix) => this with { Fixes = Fixes.Select(held => held == fix ? held with { ToCheck = false } : held).ToList() };

    public string Write() => JsonSerializer.Serialize(this);

    public static BookMaking Read(string? text)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? Fresh
                : JsonSerializer.Deserialize<BookMaking>(text) is { Fixes: { } fixes, Asked: not null } read && fixes.All(fix => fix is { Page: not null, Value: not null }) ? read : Fresh;
        }
        catch (JsonException)
        {
            return Fresh;
        }
    }
}

/// <summary>One thing left for the owner: a doubt nobody settled, or a reading of Claude's to look over.</summary>
/// <param name="Page">The page, by its place among the pages taken.</param>
public sealed record BookCheck(int Page, PageDoubt? Doubt, PageFix? Fix);

/// <summary>A book's pages with what has been put right, and what that makes of it.</summary>
/// <param name="Ids">Each page's id, in order.</param>
public sealed record BookDraft(IReadOnlyList<string> Ids, IReadOnlyList<ReadPage> Pages, ScannedBook Book, BookMaking Making)
{
    /// <param name="read">The pages as the phone read them.</param>
    /// <param name="asItIs">Whether this is the last word: what is still in doubt goes in as a picture of itself.</param>
    public static BookDraft Of(IReadOnlyList<string> ids, IReadOnlyList<ReadPage> read, BookMaking making, bool asItIs = false)
    {
        var fixes = making.Fixes.ToLookup(fix => fix.Page);
        var pages = ids.Zip(read, (id, page) => PageFixes.Apply(page, fixes[id])).ToList();
        return new BookDraft(ids, pages, BookMaker.Make(pages, asItIs), making);
    }

    public string KeyOf(PageDoubt doubt) => BookMaking.Key(Ids[doubt.Page], doubt);

    /// <summary>What nobody has settled.</summary>
    public IReadOnlyList<PageDoubt> Doubts { get; } = Book.Doubts.Where(doubt =>
        !Making.Fixes.Any(fix => fix.Kind == FixKind.LetBe && fix.Page == Ids[doubt.Page] && fix.Value == $"{doubt.Kind}" && PageFixes.Same(fix.Where, doubt.Where))).ToList();

    /// <summary>The doubts fewer than this many of Claude's models have been asked about.</summary>
    public IReadOnlyList<PageDoubt> NotAsked(int models) =>
        Doubts.Where(doubt => doubt.LookOn.Count > 0 && Making.Asked.GetValueOrDefault(KeyOf(doubt)) < models).ToList();

    public IReadOnlyList<BookCheck> ToCheck
    {
        get
        {
            var places = Ids.Select((id, at) => (id, at)).ToDictionary(page => page.id, page => page.at);
            return Doubts.Select(doubt => new BookCheck(doubt.Page, doubt, null))
                .Concat(Making.Fixes.Where(fix => fix.ToCheck && places.ContainsKey(fix.Page)).Select(fix => new BookCheck(places[fix.Page], null, fix)))
                .OrderBy(check => check.Page).ToList();
        }
    }
}
