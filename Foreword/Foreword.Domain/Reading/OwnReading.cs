using System.Text.Json;
using System.Text.Json.Serialization;
using Codex.Domain.Books;
using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>Where the owner is: a chapter, and the first or second day of it. There is no date in it (owner's ruling).</summary>
public sealed record ReadingPlace(int Book, int Chapter, int Day = 1)
{
    [JsonIgnore]
    public string Name => BibleCanon.Books[Book].Chapter(Chapter);

    /// <summary>"1 Corinthians 14, day two".</summary>
    [JsonIgnore]
    public string Line => $"{Name}, {DayWords(Day)}";

    /// <summary>The chapter after this one, straight through the Bible and around again.</summary>
    public ReadingPlace NextChapter() => Chapter < BibleCanon.Books[Book].Verses.Count ? new ReadingPlace(Book, Chapter + 1)
        : new ReadingPlace((Book + 1) % BibleCanon.Books.Count, 1);

    public static string DayWords(int day) => day == 1 ? "day one" : "day two";

    [JsonIgnore]
    public bool IsReal => Book >= 0 && Book < BibleCanon.Books.Count && Chapter >= 1 && Chapter <= BibleCanon.Books[Book].Verses.Count && Day is 1 or 2;
}

/// <summary>What a morning printed of the owner's own reading, so its Read Bible box can move the place on.</summary>
/// <param name="Next">Where a checked box leads.</param>
public sealed record PrintedPlace(DateOnly Date, ReadingPlace Place, ReadingPlace Next);

/// <summary>A book moved to the other day. It holds for the whole of that book of the Bible.</summary>
public sealed record MovedBook(int Book, string Id, int Day);

/// <summary>A book of the Library whose books of the Bible the owner had to name.</summary>
public sealed record NamedCoverage(string Id, IReadOnlyList<int> Books);

/// <summary>The owner's own reading as the phone keeps it. With no place there is none.</summary>
public sealed record OwnReadingState(ReadingPlace? Place = null, bool Off = false)
{
    public PrintedPlace? Printed { get; init; }

    /// <summary>
    /// The Bible is being read in Hebrew and Greek, a chapter until each of its verses is translated. It begins at Genesis,
    /// once Revelation is done (owner's ruling).
    /// </summary>
    public bool Translating { get; init; }

    public IReadOnlyList<MovedBook> Moved { get; init; } = [];

    public IReadOnlyList<NamedCoverage> Named { get; init; } = [];

    [JsonIgnore]
    public ReadingPlace? Reading => Off ? null : Place;

    public static OwnReadingState Read(string json)
    {
        try
        {
            var state = string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<OwnReadingState>(json);
            return state is null ? new OwnReadingState() : state.Place is { IsReal: false } ? state with { Place = null } : state;
        }
        catch (JsonException)
        {
            return new OwnReadingState();
        }
    }

    public string Write() => JsonSerializer.Serialize(this);

    /// <summary>
    /// The Read Bible box was checked on a page. One step on, and only when that page printed the place the owner is still at:
    /// a place changed since is where they said they are.
    /// </summary>
    public OwnReadingState Checked(DateOnly page) =>
        Printed is { } printed && printed.Date == page && printed.Place == Place
            ? this with { Place = printed.Next, Printed = null, Translating = Translating || IsOld(printed.Next) } : this;

    /// <summary>Every verse of the chapter has its translation.</summary>
    public OwnReadingState Translated() => this with { Place = Place!.NextChapter(), Printed = null };

    /// <summary>
    /// The owner said where they are. The Old Testament is only ever read in Hebrew; the New is in Greek when that is how it was
    /// being read already, so a place chosen by mistake is taken back by choosing again.
    /// </summary>
    public OwnReadingState At(ReadingPlace? place) =>
        this with { Place = place, Translating = place is not null && (IsOld(place) || (Translating && Place is not null && !IsOld(Place))) };

    private static bool IsOld(ReadingPlace place) => place.Book < InterlinearChapter.FirstOfTheNew;

    public OwnReadingState Move(int book, string id, int day) =>
        this with { Moved = [.. Moved.Where(moved => moved.Book != book || moved.Id != id), new MovedBook(book, id, day)] };

    public OwnReadingState Name(string id, IReadOnlyList<int> books) => this with { Named = [.. Named.Where(named => named.Id != id), new NamedCoverage(id, books)] };
}

public enum CommentaryKind
{
    /// <summary>McKnight's Everyday Bible Study, on day one.</summary>
    McKnight,

    /// <summary>Wright's New Testament for Everyone, on day two.</summary>
    Wright,

    Tyndale,

    /// <summary>Any other, shared between the days as the Tyndales are.</summary>
    Other,

    // Last, since the phone's list of the Library keeps these by number.
    /// <summary>Robert Alter's translation of the Hebrew Bible with his notes, read only beside the Hebrew.</summary>
    Alter,
}

/// <summary>A book of the Library that Foreword reads from.</summary>
/// <param name="Id">Its file in Drive.</param>
/// <param name="Kind">Null for a Bible.</param>
/// <param name="Covers">The books of the Bible a commentary is about; empty when nothing in it says.</param>
/// <param name="Written">The year its copyright page gives, or null.</param>
public sealed record StudyBook(string Id, string Title, string Author, CommentaryKind? Kind, IReadOnlyList<int> Covers, int? Written = null)
{
    public string Surname
    {
        get
        {
            var first = Author.Split([" and ", " & ", ";"], StringSplitOptions.None)[0].Split(',')[0].Trim();
            return first.Split(' ')[^1];
        }
    }

    /// <summary>What its tab and its line of the contents are called.</summary>
    public string Label => Kind switch
    {
        CommentaryKind.McKnight => "McKnight",
        CommentaryKind.Wright => "Wright",
        CommentaryKind.Tyndale => "Tyndale", // not copy: names
        CommentaryKind.Alter => "Alter", // not copy: a name
        _ => Surname.Length > 0 ? Surname : Title,
    };

    /// <summary>The line beside it in the contents: "Morris on chapter 14".</summary>
    public string About(int chapter) => Kind switch
    {
        CommentaryKind.McKnight => $"Everyday Bible Study on chapter {chapter}",
        CommentaryKind.Wright => $"New Testament for Everyone on chapter {chapter}",
        CommentaryKind.Alter => $"His translation and notes on chapter {chapter}",
        _ => $"{(Surname.Length > 0 ? Surname : Title)} on chapter {chapter}",
    };
}

/// <summary>A commentary and how long what it says about the chapter is.</summary>
public sealed record SharedBook(StudyBook Book, int Pages);

/// <summary>The commentaries of one chapter, by day.</summary>
public sealed record TwoDays(IReadOnlyList<SharedBook> One, IReadOnlyList<SharedBook> Two)
{
    public IReadOnlyList<SharedBook> On(int day) => day == 1 ? One : Two;

    /// <summary>
    /// McKnight on day one and Wright on day two. One of two Tyndales goes to each day, the older first; one alone, or three,
    /// go wherever the two days come out closest in length, always in the order they were written. A book the owner moved
    /// stays where it was put.
    /// </summary>
    /// <param name="chapterPages">How long the chapter itself is, which is always day one's.</param>
    public static TwoDays Share(IEnumerable<SharedBook> books, int chapterPages, Func<StudyBook, int?> moved)
    {
        var (one, two) = (new List<SharedBook>(), new List<SharedBook>());
        var shared = new List<SharedBook>();
        foreach (var book in books.OrderBy(book => book.Book.Kind is CommentaryKind.McKnight or CommentaryKind.Wright ? 0 : 1)
            .ThenBy(book => book.Book.Written ?? int.MaxValue).ThenBy(book => book.Book.Title, StringComparer.OrdinalIgnoreCase).ThenBy(book => book.Book.Id, StringComparer.Ordinal))
        {
            var day = moved(book.Book) ?? book.Book.Kind switch { CommentaryKind.McKnight => 1, CommentaryKind.Wright => 2, _ => 0 };
            (day switch { 1 => one, 2 => two, _ => shared }).Add(book);
        }
        var (first, second) = (chapterPages + one.Sum(book => book.Pages), two.Sum(book => book.Pages));
        var early = shared.Count == 2 ? 1 : Enumerable.Range(0, shared.Count + 1)
            .MinBy(count => Math.Abs(first + shared.Take(count).Sum(book => book.Pages) - second - shared.Skip(count).Sum(book => book.Pages)));
        return new TwoDays(InOrder([.. one, .. shared.Take(early)]), InOrder([.. two, .. shared.Skip(early)]));
    }

    private static List<SharedBook> InOrder(List<SharedBook> books) => [.. books.OrderBy(book => book.Book.Kind is CommentaryKind.McKnight or CommentaryKind.Wright ? 0 : 1).ThenBy(book => book.Book.Written ?? int.MaxValue)];
}

/// <summary>One tab of the owner's own reading.</summary>
/// <param name="Label">The tab and the contents: "1 Cor 14", "McKnight".</param>
/// <param name="Heading">The head of its pages.</param>
/// <param name="Key">Tells its links from the other sections'.</param>
/// <param name="Folio">What the foot of its pages calls it.</param>
/// <param name="Pictures">Each picture by the number its block carries.</param>
public sealed record OwnSection(string Key, string Label, string Heading, string About, string Folio, IReadOnlyList<BookChapter> Chapters, IReadOnlyDictionary<int, byte[]> Pictures)
{
    /// <summary>The key of the chapter itself.</summary>
    public const string Chapter = "chapter"; // not copy: a link name

    /// <summary>The scanned book's own title, which what is written on its pages is kept by: a book scanned again is a new file.</summary>
    public string Title { get; init; } = "";

    /// <summary>Its line in the contents.</summary>
    public string Name => Key == Chapter ? Heading : Label;
}

/// <summary>A morning's own reading, ready to print.</summary>
/// <param name="From">Where the owner was when it was put together, which a day with nothing scanned for it may differ from.</param>
/// <param name="Next">Where a checked Read Bible box leads.</param>
public sealed record OwnReading(ReadingPlace Place, ReadingPlace From, ReadingPlace Next, IReadOnlyList<OwnSection> Sections)
{
    /// <summary>The chapter in its own languages, ahead of the sections, once that is how the Bible is read.</summary>
    public TranslationChapter? Translation { get; init; }

    /// <summary>What the state remembers once the page is on the tablet.</summary>
    public PrintedPlace Printed(DateOnly date) => new(date, From, Next);
}

/// <summary>What a tab has room for.</summary>
public static class ShortNames
{
    // not copy: the abbreviations a Bible's own index uses
    private static readonly IReadOnlyDictionary<string, string> Books = new Dictionary<string, string>
    {
        ["Genesis"] = "Gen", ["Exodus"] = "Ex", ["Leviticus"] = "Lev", ["Numbers"] = "Num", ["Deuteronomy"] = "Deut", ["Joshua"] = "Josh", ["Judges"] = "Judg",
        ["1 Samuel"] = "1 Sam", ["2 Samuel"] = "2 Sam", ["1 Chronicles"] = "1 Chr", ["2 Chronicles"] = "2 Chr", ["Nehemiah"] = "Neh", ["Psalms"] = "Ps", ["Proverbs"] = "Prov",
        ["Ecclesiastes"] = "Eccl", ["Song of Solomon"] = "Song", ["Isaiah"] = "Isa", ["Jeremiah"] = "Jer", ["Lamentations"] = "Lam", ["Ezekiel"] = "Ezek", ["Daniel"] = "Dan",
        ["Obadiah"] = "Obad", ["Habakkuk"] = "Hab", ["Zephaniah"] = "Zeph", ["Haggai"] = "Hag", ["Zechariah"] = "Zech", ["Malachi"] = "Mal", ["Matthew"] = "Matt",
        ["Romans"] = "Rom", ["1 Corinthians"] = "1 Cor", ["2 Corinthians"] = "2 Cor", ["Galatians"] = "Gal", ["Ephesians"] = "Eph", ["Philippians"] = "Phil", ["Colossians"] = "Col",
        ["1 Thessalonians"] = "1 Thess", ["2 Thessalonians"] = "2 Thess", ["1 Timothy"] = "1 Tim", ["2 Timothy"] = "2 Tim", ["Philemon"] = "Phlm", ["Hebrews"] = "Heb",
        ["1 Peter"] = "1 Pet", ["2 Peter"] = "2 Pet", ["Revelation"] = "Rev",
    };

    public static string Of(ReadingPlace place)
    {
        var book = BibleCanon.Books[place.Book];
        var name = Books.GetValueOrDefault(book.Name, book.Name);
        return book.Verses.Count == 1 ? name : $"{name} {Quantities.Number(place.Chapter)}";
    }
}
