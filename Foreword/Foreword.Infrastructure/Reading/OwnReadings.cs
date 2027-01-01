using Codex.Domain.Books;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The owner's own reading. It has no dates: a chapter is read over two days, and the place moves on only when a page's Read
/// Bible box is checked. A book that isn't scanned is left out, and a chapter with nothing scanned prints nothing.
/// </summary>
public sealed class OwnReadings(StudyLibrary library, Func<OwnReadingState> state, Action<OwnReadingState> save, ILogger<OwnReadings> logger,
    IInterlinearTexts? texts = null, ITranslations? translations = null) : IOwnReadings
{
    // The next book is brought to the phone while this many chapters are left, since a file of them is some 20 MB.
    private const int ChaptersAhead = 3;

    private readonly SemaphoreSlim gate = new(1, 1);

    // The chapter being read and the next, so the page, its line on the checklist and the screen set them once.
    private readonly Dictionary<(string Id, int Book, int Chapter), (OwnSection Section, int Pages)?> made = [];

    public async Task<OwnReading?> ForAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (state().Reading is not { } from)
        {
            return null;
        }

        if (state().Translating && texts is not null && translations is not null)
        {
            return await TranslatingAsync(from, texts, translations, cancellationToken);
        }

        await AheadAsync(from, cancellationToken);
        var shelf = await library.LookAsync(cancellationToken);
        var place = from;
        var plan = await PlanAsync(shelf, place, cancellationToken);
        if (place.Day == 2 && !plan.HasDay(2))
        {
            // Nothing is left of the chapter, so the next one opens.
            place = place.NextChapter();
            plan = await PlanAsync(shelf, place, cancellationToken);
        }

        if (place.Day == 1 && !plan.HasDay(1) && plan.HasDay(2))
        {
            place = place with { Day = 2 };
        }

        var sections = new List<OwnSection>();
        if (place.Day == 1 && plan.Bible is { } bible && Made(bible, place) is { } chapter)
        {
            sections.Add(chapter);
        }

        sections.AddRange(plan.Days.On(place.Day).Select(book => Made(book.Book, place)).OfType<OwnSection>());
        logger.LogInformation("OWN READING day {Day}: {Sections} sections; {One} and {Two} commentaries, {Silent} silent, {Unplaced} not placed",
            place.Day, sections.Count, plan.Days.One.Count, plan.Days.Two.Count, plan.Silent.Count, plan.Unplaced.Count);
        if (sections.Count == 0)
        {
            return null;
        }

        library.KeepOnly(Reading(shelf, place));
        return new OwnReading(place, from, place.Day == 1 && plan.HasDay(2) ? place with { Day = 2 } : place.NextChapter(), Told(sections, plan.Days.On(place.Day), place));
    }

    public async Task<string?> LineAsync(DateOnly date, CancellationToken cancellationToken)
    {
        if (state() is { Reading: { } place, Translating: true })
        {
            // Last night's pages aren't read yet, so which chapter today's is isn't known.
            return $"{BibleCanon.Books[place.Book].Name}, your translation";
        }

        return (await ForAsync(date, cancellationToken))?.Place.Line;
    }

    /// <summary>The chapter in its own languages, until every verse has a translation, with the commentaries the owner kept for it.</summary>
    private async Task<OwnReading> TranslatingAsync(ReadingPlace started, IInterlinearTexts languages, ITranslations kept, CancellationToken cancellationToken)
    {
        var place = started with { Day = 1 };
        var chapter = await ChapterAsync(place, languages, kept, cancellationToken);
        while (chapter.IsDone)
        {
            save(state().Translated());
            logger.LogInformation("TRANSLATION a chapter is done, {Verses} verses", chapter.Text.Verses.Count);
            place = state().Place!;
            chapter = await ChapterAsync(place, languages, kept, cancellationToken);
        }

        var books = new List<SharedBook>();
        try
        {
            var shelf = await library.LookAsync(cancellationToken);
            books = await BesideAsync(shelf, place, cancellationToken);
            library.KeepOnly(Reading(shelf, place));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("TRANSLATION the commentaries were left off ({Kind})", ex.GetType().Name);
        }

        logger.LogInformation("TRANSLATION {Done} of {Verses} verses done, {Books} commentaries, Septuagint {Septuagint}",
            chapter.Done, chapter.Text.Verses.Count, books.Count, chapter.Text.HasSeptuagint);
        await AheadAsync(place, cancellationToken);
        return new OwnReading(place, place, place, Told([.. books.Select(book => Made(book.Book, place)).OfType<OwnSection>()], books, place)) { Translation = chapter };
    }

    /// <summary>The commentaries that stand beside a chapter being translated.</summary>
    public async Task<IReadOnlyList<StudyBook>> BesideAsync(ReadingPlace place, CancellationToken cancellationToken) =>
        [.. (await BesideAsync(await library.LookAsync(cancellationToken), place, cancellationToken)).Select(book => book.Book)];

    // Only the more academic ones (owner's ruling), and his translation after the rest.
    private async Task<List<SharedBook>> BesideAsync(StudyShelf shelf, ReadingPlace place, CancellationToken cancellationToken) =>
        [.. (await FoundAsync([.. shelf.Commentaries.Where(book => book.Kind is CommentaryKind.Tyndale or CommentaryKind.Alter && book.Covers.Contains(place.Book))], place, cancellationToken))
            .OrderBy(book => book.Book.Kind == CommentaryKind.Alter).ThenBy(book => book.Book.Written ?? int.MaxValue).ThenBy(book => book.Book.Title, StringComparer.OrdinalIgnoreCase)];

    /// <summary>A chapter with what is translated of it, for the morning's pages and the phone's screens.</summary>
    public async Task<TranslationChapter?> ChapterAsync(ReadingPlace place, CancellationToken cancellationToken) =>
        texts is null || translations is null ? null : await ChapterAsync(place, texts, translations, cancellationToken);

    private async Task<TranslationChapter> ChapterAsync(ReadingPlace place, IInterlinearTexts languages, ITranslations kept, CancellationToken cancellationToken)
    {
        var text = await languages.ChapterAsync(place.Book, place.Chapter, cancellationToken) ?? throw new InvalidDataException("The chapter isn’t in the Bible’s text.");
        try
        {
            var read = await kept.LoadAsync(place.Book, cancellationToken);
            return new TranslationChapter(text, read.Verses) { Unread = !read.IsKnown };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("TRANSLATION what is done couldn’t be opened ({Kind})", ex.GetType().Name);
            return new TranslationChapter(text, []) { Unread = true };
        }
    }

    // Genesis is got ready while Revelation is being read.
    private async Task AheadAsync(ReadingPlace place, CancellationToken cancellationToken)
    {
        var next = (place.Book + 1) % BibleCanon.Books.Count;
        if (texts is not null && place.Chapter > BibleCanon.Books[place.Book].Verses.Count - ChaptersAhead && (state().Translating || next == 0))
        {
            await texts.PrepareAsync(next, cancellationToken);
        }
    }

    public void Landed(OwnReading reading, DateOnly date) => save(state() with { Printed = reading.Printed(date) });

    public void Checked(DateOnly page)
    {
        var before = state();
        var after = before.Checked(page);
        if (after != before)
        {
            save(after);
            logger.LogInformation("OWN READING moved on");
        }
    }

    /// <summary>What is scanned for a chapter, for the phone's screens.</summary>
    public async Task<ChapterPlan> PlanAsync(ReadingPlace place, CancellationToken cancellationToken) =>
        await PlanAsync(await library.LookAsync(cancellationToken), place, cancellationToken);

    /// <summary>The state changed on the phone's screens: where the owner is, a book moved, a book named.</summary>
    public void Change(Func<OwnReadingState, OwnReadingState> change) => save(change(state()));

    public OwnReadingState State => state();

    private async Task<ChapterPlan> PlanAsync(StudyShelf shelf, ReadingPlace place, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            LetGo(place);
            var chapterPages = shelf.Bible is { } bible ? await MakeAsync(bible, place, Chapter, cancellationToken) : 0;
            // Alter goes with the Hebrew alone.
            var about = shelf.Commentaries.Where(book => book.Kind != CommentaryKind.Alter && book.Covers.Contains(place.Book)).ToList();
            var found = await PagesAsync(about, place, cancellationToken);
            var silent = about.Where(book => found.All(held => held.Book.Id != book.Id)).ToList();

            var moved = state().Moved;
            var days = TwoDays.Share(found, chapterPages, book => moved.FirstOrDefault(held => held.Book == place.Book && held.Id == book.Id)?.Day);
            return new ChapterPlan(place, shelf.Bible, chapterPages, days, silent, [.. shelf.Commentaries.Where(book => book.Covers.Count == 0)]);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<List<SharedBook>> FoundAsync(IReadOnlyList<StudyBook> books, ReadingPlace place, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            LetGo(place);
            return await PagesAsync(books, place, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private void LetGo(ReadingPlace place)
    {
        foreach (var old in made.Keys.Where(key => key.Book != place.Book || Math.Abs(key.Chapter - place.Chapter) > 1).ToList())
        {
            made.Remove(old);
        }
    }

    // The ones with something to say about the chapter.
    private async Task<List<SharedBook>> PagesAsync(IReadOnlyList<StudyBook> books, ReadingPlace place, CancellationToken cancellationToken)
    {
        var found = new List<SharedBook>();
        foreach (var book in books)
        {
            if (await MakeAsync(book, place, Commentary, cancellationToken) is > 0 and var pages)
            {
                found.Add(new SharedBook(await library.ReadAsync(book, (_, opened) => opened, cancellationToken) ?? book, pages));
            }
        }

        return found;
    }

    // One book that can't be had this morning is left out like one that isn't scanned.
    private async Task<int> MakeAsync(StudyBook book, ReadingPlace place, Func<EpubReader, StudyBook, ReadingPlace, OwnSection?> read, CancellationToken cancellationToken)
    {
        var key = (book.Id, place.Book, place.Chapter);
        if (!made.TryGetValue(key, out var held))
        {
            try
            {
                var section = await library.ReadAsync(book, (epub, opened) => read(epub, opened, place) ?? Nothing, cancellationToken);
                made[key] = held = section is null || section == Nothing ? null : (section, ReadingPages.Count(section));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("OWN READING a book was left out ({Kind})", ex.GetType().Name);
                return 0;
            }
        }

        return held?.Pages ?? 0;
    }

    private static readonly OwnSection Nothing = new("", "", "", "", "", [], new Dictionary<int, byte[]>());

    private OwnSection? Made(StudyBook book, ReadingPlace place) => made.GetValueOrDefault((book.Id, place.Book, place.Chapter))?.Section;

    private static OwnSection? Chapter(EpubReader epub, StudyBook bible, ReadingPlace place)
    {
        var at = epub.Chapters.ToList().FindIndex(entry => entry.Scripture == (place.Book, place.Chapter));
        if (at < 0)
        {
            return null;
        }

        // A book of the Bible opens with its own introduction.
        var opens = place.Chapter > 1 ? at : at - Enumerable.Range(1, at).TakeWhile(back => epub.Chapters[at - back] is { Scripture: null } before && before.Group.Length > 0 && before.Group == epub.Chapters[at].Group).Count();
        var chapters = epub.Chapters.Skip(opens).Take(at - opens + 1).Select(epub.Read).ToList();
        var title = bible.Title.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? bible.Title : $"The {bible.Title}";
        return new OwnSection(OwnSection.Chapter, ShortNames.Of(place), place.Name,
            chapters[^1].Scripture is { Study.Count: > 0 } ? $"{title}, with its notes" : title, place.Name, chapters, Pictures(epub, chapters)) { Title = bible.Title };
    }

    private static OwnSection? Commentary(EpubReader epub, StudyBook book, ReadingPlace place)
    {
        // His Hebrew Bible is a Bible to Plate when its pages are numbered by verse, and then opens like one.
        if (book.Kind == CommentaryKind.Alter && Chapter(epub, book, place) is { } translated)
        {
            return translated with { Key = book.Id, Label = book.Label, Heading = book.Label, About = book.About(place.Chapter), Folio = $"{book.Label} · {place.Name}" };
        }

        var parts = CommentaryCut.For(epub.Chapters.Select(epub.Read), book.Covers, place.Book, place.Chapter, byVerse: book.Kind is CommentaryKind.Tyndale or CommentaryKind.Alter or CommentaryKind.Other);
        if (parts.Count == 0)
        {
            return null;
        }

        BookChapter[] chapters = [CommentaryCut.Together(parts)];
        return new OwnSection(book.Id, book.Label, book.Label, book.About(place.Chapter), $"{book.Label} · {place.Name}", chapters, Pictures(epub, chapters)) { Title = book.Title };
    }

    private static Dictionary<int, byte[]> Pictures(EpubReader epub, IReadOnlyList<BookChapter> chapters)
    {
        var blocks = chapters.SelectMany(chapter => chapter.Blocks
            .Concat(chapter.Notes.SelectMany(note => note.Blocks))
            .Concat(chapter.Scripture?.Study.SelectMany(note => note.Blocks) ?? [])
            .Concat(chapter.Scripture?.Articles.SelectMany(article => article.Blocks) ?? [])).ToList();
        var places = blocks.Where(block => block.Picture is not null).Select(block => new PagePlace(block.Page, block.Picture!.Value))
            .Concat(blocks.SelectMany(block => block.Pieces).Select(piece => piece.Place).OfType<PagePlace>());
        var pictures = new Dictionary<int, byte[]>();
        foreach (var place in places)
        {
            if (epub.Picture(place) is { Length: > 0 } jpeg)
            {
                pictures.TryAdd(place.Page, jpeg);
            }
        }

        return pictures;
    }

    // Two Tyndales on one day are told apart by who wrote them.
    private static List<OwnSection> Told(List<OwnSection> sections, IReadOnlyList<SharedBook> books, ReadingPlace place) => [.. sections.Select(section =>
        sections.Count(other => other.Label == section.Label) > 1 && books.FirstOrDefault(book => book.Book.Id == section.Key)?.Book is { Surname.Length: > 0 } book
            ? section with { Label = book.Surname, Heading = book.Surname, Folio = $"{book.Surname} · {place.Name}" }
            : section)];

    // The books this part of the Bible is read from, and the next part's, which may be a day away.
    private static IEnumerable<StudyBook> Reading(StudyShelf shelf, ReadingPlace place)
    {
        var next = place.NextChapter().Book;
        return shelf.Commentaries.Where(book => book.Covers.Contains(place.Book) || book.Covers.Contains(next)).Concat(shelf.Bible is { } bible ? [bible] : []);
    }
}
