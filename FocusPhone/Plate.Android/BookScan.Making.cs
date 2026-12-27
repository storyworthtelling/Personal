using Android.Content;
using Android.Text;
using Android.Text.Style;
using Android.Views;
using Android.Widget;
using Codex.Domain.Books;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Time;
using File = System.IO.File;
using Orientation = Android.Widget.Orientation;

namespace Plate;

/// <summary>From the last page to the Library (approved boards 6 to 9): what the book holds, the pages to check, and its place on the shelf.</summary>
internal sealed partial class BookScan
{
    private const int MostRows = 200;
    private const int StripLines = 5;

    private BookDraft? draft;
    private LandedBook? landed;
    private bool together;
    private int at;
    private int looking;
    private Box? tapped;
    private EditText? typed;
    private KeyAction? making;
    private Button? right;
    private Step? then;

    private BookCheck? Checking => draft is { } book && at < book.ToCheck.Count ? book.ToCheck[at] : null;

    private MakingNews? News => open is { } id ? BookMakingJob.For(id) : null;

    private bool Busy => News is { Doing: not null };

    private int? NumberOf(int page) => Book is { } book && page < book.Count.Numbers.Count ? book.Count.Numbers[page] : null;

    // Puts the pages together off the UI thread; a study Bible takes a while.
    private async void PutTogether(Step? after = null)
    {
        then = after;
        if (open is not { } id || together)
        {
            return;
        }
        together = true;
        try
        {
            var made = await Task.Run(() => BookMakingJob.Draft(id));
            if (open == id)
            {
                draft = made;
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A scanned book couldn’t be put together", e);
            problem = BookMakingWords.NotMade;
        }
        finally
        {
            together = false;
        }
        if (open == id && step is Step.Making or Step.Checks or Step.Fix)
        {
            if (then is { } next)
            {
                (step, then) = (next, null);
            }
            changed();
        }
    }

    private void Heard(MakingNews news)
    {
        if (news.Doing is null)
        {
            if (news.Landed is not null || news.ToCheck)
            {
                making?.Succeeded();
            }
            else
            {
                making?.Failed("stopped");
            }
            making = null;
        }

        if (news.Book != open)
        {
            Tell(news);
            changed();
            return;
        }
        if (news.Landed is { } book)
        {
            LetGo();
            (open, draft, landed, step) = (null, null, book, Step.Landed);
            changed();
            return;
        }
        if (step != Step.Making)
        {
            return;
        }
        if (news.ToCheck)
        {
            at = 0;
            PutTogether(Step.Checks);
        }
        changed();
    }

    // The owner is elsewhere, so it waits behind the fold.
    private void Tell(MakingNews news)
    {
        if (news.Doing is not null || overlay() is not { } corner)
        {
            return;
        }
        var key = $"book-{news.Book}"; // not copy: a dog-ear key
        var title = news.Landed?.Card.Title ?? store.Find(news.Book)?.Card.Title ?? "";
        var name = title.Length > 0 ? title : "A scanned book";
        void Clear() => DogEar.SetNotice(host, corner, key, null);
        void See()
        {
            Clear();
            if (store.Find(news.Book) is { } book)
            {
                Open(book, Step.Making);
            }
        }
        DogEar.SetNotice(host, corner, key,
            news.Landed is { } book ? new DogEar.Notice($"{name} is in your Library.", "The page photos are gone.", DogEar.Hues.Resolved, "See it", () =>
            {
                Clear();
                (open, draft, landed, step) = (null, null, book, Step.Landed);
                changed();
            })
            : news.ToCheck ? new DogEar.Notice($"{name} has pages to check.", "Claude has done what it could with the rest.", DogEar.Hues.Progress, "Check them", See)
            : news.Problem is { } wrong ? new DogEar.Notice($"{name} isn’t in your Library yet.", wrong, DogEar.Hues.Caution, "See it", See)
            : null);
    }

    private void Make(bool asItIs)
    {
        if (open is not { } id || Busy)
        {
            return;
        }
        step = Step.Making;
        making = TapWatch.Action(PlateKeyActions.BookMake, TimeSpan.FromMinutes(10));
        _ = BookMakingJob.RunAsync(id, host.Account, asItIs);
        changed();
    }

    private LinearLayout? MakingBar()
    {
        switch (step)
        {
            case Step.Landed:
                return PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Open it", OpenIt), PaperUi.PrimaryButton(host, "Scan another", () => { landed = null; Start(); }));

            case Step.Checks:
                return PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Make it as it is", () => Make(asItIs: true)),
                    PaperUi.PrimaryButton(host, "Check the first", () => Look(0)));

            case Step.Fix:
                return FixBar();

            default:
                var make = PaperUi.PrimaryButton(host, store.Making(open!).Made ? "Try again" : "Make the book", () => Make(asItIs: false));
                make.Enabled = !Busy && draft is not null;
                var stopped = News is { Problem: not null } && draft is { ToCheck.Count: > 0 } && !store.Making(open!).Made;
                var other = stopped ? PaperUi.SecondaryButton(host, "Check them myself", () => { step = Step.Checks; changed(); })
                    : PaperUi.SecondaryButton(host, "Pages", () => Go(Step.Pages));
                other.Enabled = !Busy;
                return PaperUi.BottomBar(host, other, make);
        }
    }

    // ---- Board 6 ----

    private View MakingPage()
    {
        var book = Book!;
        var made = store.Making(book.Id).Made;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView((News?.Problem ?? problem) is { } wrong ? PaperUi.ProblemLine(host, wrong)
            : PaperUi.StatusLine(host, News?.Doing ?? (made ? BookMakingWords.Waiting : book.Whole ? "Every page is here" : BookWords.Pages(book))));

        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        if (File.Exists(BookStore.Cover(book.Id)))
        {
            row.AddView(Picture(BookStore.Cover(book.Id), 132), Beside(DesignTokens.Space.X4));
        }
        var words = new LinearLayout(host) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Heading(host, book.Card.Title.Length > 0 ? book.Card.Title : "A new book"));
        words.AddView(PaperUi.Secondary(host, $"{Quantities.Count(book.Pages.Count, "page")}, read on this phone"));
        foreach (var said in draft is null ? [] : BookMakingWords.Contents(draft.Contents))
        {
            words.AddView(PaperUi.Body(host, said));
        }
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        column.AddView(row, Spaced(DesignTokens.Space.X3));

        if (!made)
        {
            column.AddView(PaperUi.Heading(host, "What Claude does"), Spaced(DesignTokens.Space.X6));
            column.AddView(PaperUi.Body(host, BookMakingWords.WhatClaudeDoes), Spaced(DesignTokens.Space.X2));
            column.AddView(PaperUi.StatusLine(host, draft is null ? BookMakingWords.PuttingTogether : BookMakingWords.Settled(draft, HasKey)), Spaced(DesignTokens.Space.X3));
        }
        return Scrolled(column);
    }

    // What Settings knows of the key; a phone that turns out to have none is told so once it asks.
    private static bool HasKey => Codex.Ui.Voice.VaultPassphraseStore.IsSet;

    // ---- Board 7 ----

    private View ChecksPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        if (draft is not { } book)
        {
            column.AddView(PaperUi.StatusLine(host, BookMakingWords.PuttingTogether));
            return column;
        }

        column.AddView(PaperUi.StatusLine(host, BookMakingWords.Sure(book)));
        foreach (var (check, i) in book.ToCheck.Take(MostRows).Select((check, i) => (check, i)))
        {
            var (wrong, words) = BookMakingWords.Check(check);
            var card = PaperUi.HairlineCard(host);
            card.AddView(PaperUi.Label(host, BookMakingWords.PageName(NumberOf(check.Page))));
            card.AddView(PaperUi.Body(host, wrong));
            if (words.Length > 0)
            {
                card.AddView(PaperUi.Secondary(host, words));
            }
            card.Clickable = true;
            card.Click += (_, _) => Look(i);
            column.AddView(card, Spaced(DesignTokens.Space.X2));
        }
        column.AddView(PaperUi.Secondary(host, BookMakingWords.AsItIs), Spaced(DesignTokens.Space.X4));
        return Scrolled(column);
    }

    // ---- Board 8 ----

    private void Look(int which)
    {
        (at, looking, tapped, typed) = (which, 0, null, null);
        step = Step.Fix;
        changed();
    }

    // The page being looked at: the doubt's own, or for a note or a verse one that could hold its number.
    private int Looking(BookCheck check) => BookMakingWords.IsTapped(check) && check.Doubt!.LookOn is var pages
        ? pages[Math.Clamp(pages.Count - 1 - looking, 0, pages.Count - 1)] : check.Page;

    private View FixPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        if (draft is not { } book || Checking is not { } check || open is not { } id)
        {
            column.AddView(PaperUi.StatusLine(host, BookMakingWords.PuttingTogether));
            return column;
        }

        var onPage = Looking(check);
        var page = book.Pages[onPage];
        var ofWord = check.Doubt is null or { Kind: DoubtKind.Word };
        var where = check.Fix?.Where ?? check.Doubt!.Where;
        column.AddView(PaperUi.StatusLine(host, BookMakingWords.Place(at + 1, book.ToCheck.Count)));
        column.AddView(PageShown(id, book.Ids[onPage], page, ofWord || check.Doubt!.Kind == DoubtKind.PlaceWithoutNote, onPage == check.Page ? where : null), Spaced(DesignTokens.Space.X3));
        if (check.Doubt is { Kind: DoubtKind.NoteWithoutPlace or DoubtKind.VerseWithoutPlace } note)
        {
            column.AddView(PaperUi.Body(host, string.Join(". ", new[] { BookMakingWords.Check(check).Wrong, note.Kind == DoubtKind.NoteWithoutPlace ? note.Words : "" }.Where(said => said.Length > 0))), Spaced(DesignTokens.Space.X3));
            if (note.LookOn.Count > 1)
            {
                var other = PaperUi.SecondaryButton(host, "Another page", () => { (looking, tapped) = ((looking + 1) % note.LookOn.Count, null); changed(); });
                column.AddView(other, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { TopMargin = PaperTheme.Dp(host, DesignTokens.Space.X2) });
            }
        }

        if (ofWord)
        {
            var passage = Passage.Around(page, where);
            typed = PaperUi.Field(host, "What the page says");
            typed.SetSingleLine(false);
            typed.InputType = InputTypes.ClassText | InputTypes.TextFlagMultiLine | InputTypes.TextFlagNoSuggestions;
            typed.SetText(Marked(passage, where), TextView.BufferType.Editable);
            column.AddView(PaperUi.Label(host, check.Fix is null ? "What Plate read" : "What Claude read"), Spaced(DesignTokens.Space.X4));
            column.AddView(typed, Spaced(DesignTokens.Space.X1));
        }
        else if (BookMakingWords.IsTapped(check))
        {
            column.AddView(WordsToTap(Passage.Of(page)), Spaced(DesignTokens.Space.X4));
        }
        else if (check.Doubt is { Kind: DoubtKind.PlaceWithoutNote } mark)
        {
            column.AddView(PaperUi.Body(host, BookMakingWords.Check(check).Wrong), Spaced(DesignTokens.Space.X4));
            column.AddView(PaperUi.Secondary(host, BookMakingWords.Check(check).Words));
            var none = PaperUi.SecondaryButton(host, "Take it out", () => Settle([new PageFix(book.Ids[mark.Page], FixKind.NoMark, mark.Where, "")]));
            column.AddView(none, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { TopMargin = PaperTheme.Dp(host, DesignTokens.Space.X2) });
        }
        column.AddView(PaperUi.Secondary(host, BookMakingWords.HowTo(check)), Spaced(DesignTokens.Space.X3));
        return Scrolled(column);
    }

    private LinearLayout? FixBar()
    {
        if (draft is not { } book || Checking is not { } check)
        {
            return null;
        }

        var again = PaperUi.SecondaryButton(host, "Take it again", () =>
        {
            store.Change(open!, held => held with { Retaking = book.Ids[Looking(check)] });
            Go(Step.Taking);
        });
        right = PaperUi.PrimaryButton(host, check.Doubt?.Kind switch
        {
            DoubtKind.Blank => "It’s blank",
            DoubtKind.PlaceWithoutNote => "It’s part of the text",
            DoubtKind.NoteWithoutPlace when check.Doubt.LookOn.Count == 0 => "Leave it at the back",
            _ => "That’s right",
        }, () => ThatIsRight(book, check));
        right.Enabled = !BookMakingWords.IsTapped(check) || tapped is not null;
        return PaperUi.BottomBar(host, again, right);
    }

    private void ThatIsRight(BookDraft book, BookCheck check)
    {
        var page = book.Ids[check.Page];
        if (check.Doubt is null or { Kind: DoubtKind.Word })
        {
            var where = check.Fix?.Where ?? check.Doubt!.Where;
            var fixes = Passage.Around(book.Pages[check.Page], where).Corrected(page, where, typed?.Text ?? "");
            if (check.Fix is { } claudes)
            {
                store.ChangeMaking(open!, held => held.Checked(claudes));
            }
            Settle(fixes);
            return;
        }

        var doubt = check.Doubt;
        Settle(doubt.Kind switch
        {
            DoubtKind.Blank => [new PageFix(page, FixKind.Blank, default, "")],
            DoubtKind.VerseWithoutPlace when tapped is { } opens => [new PageFix(book.Ids[Looking(check)], FixKind.OpensVerse, opens, doubt.Subject)],
            DoubtKind.NoteWithoutPlace when tapped is { } word => doubt.Subject == $"{LineReader.Unread}"
                ? [new PageFix(book.Ids[Looking(check)], FixKind.Cites, word, "*"), new PageFix(page, FixKind.OpensNote, doubt.Where, "*")]
                : [new PageFix(book.Ids[Looking(check)], FixKind.Cites, word, doubt.Subject)],
            _ => [new PageFix(page, FixKind.LetBe, doubt.Where, $"{doubt.Kind}")],
        });
    }

    // Keeps what was put right and turns to the next, or makes the book when that was the last.
    private async void Settle(IReadOnlyList<PageFix> fixes)
    {
        if (open is not { } id || draft is not { } before || Checking is not { } check)
        {
            return;
        }
        store.ChangeMaking(id, held => held.With(fixes));
        (tapped, typed, looking) = (null, null, 0);
        var left = before.ToCheck.Count;
        // What stands after this one keeps its place in the list once the book is put together again.
        draft = null;
        changed();
        var now = await Task.Run(() => BookMakingJob.Draft(id));
        if (open != id || step != Step.Fix)
        {
            return;
        }
        draft = now;
        if (now is null || now.ToCheck.Count == 0)
        {
            Make(asItIs: false);
            return;
        }
        // One that didn't settle is passed by, rather than shown again at once.
        at = now.ToCheck.Count < left ? Math.Min(at, now.ToCheck.Count - 1) : (at + 1) % now.ToCheck.Count;
        changed();
    }

    // The page itself, or the lines round the word, with the word ringed in red pencil.
    private View PageShown(string book, string id, ReadPage page, bool near, Box? where)
    {
        var frame = new FrameLayout(host) { Background = PaperUi.Outline(host, PaperTheme.PaperShade, PaperTheme.Ink, 0) };
        var part = new Box(0, 0, page.Width, page.Height);
        if (near && where is { } word)
        {
            var tall = Math.Max(word.Height, 16) * 2 * StripLines;
            part = new Box(0, Math.Max(0, word.Top - tall / 2), page.Width, Math.Min(page.Height, word.Bottom + tall / 2));
        }
        var picture = new ImageView(host) { ContentDescription = "The page" };
        picture.SetImageBitmap(BookMakingJob.Part(BookStore.Photo(book, id), part, 1400));
        picture.SetAdjustViewBounds(true);
        frame.AddView(picture, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        if (where is { Width: > 0 } ringed && part.Height > 0)
        {
            var room = ringed.Height * 0.3;
            Spot At(double x, double y) => new((x - part.Left) / part.Width, (y - part.Top) / part.Height);
            var ring = new PageOutlineView(host);
            ring.Show([[At(ringed.Left - room, ringed.Top - room), At(ringed.Right + room, ringed.Top - room), At(ringed.Right + room, ringed.Bottom + room), At(ringed.Left - room, ringed.Bottom + room)]]);
            // As tall as the picture turns out to be.
            picture.LayoutChange += (_, _) =>
            {
                if (ring.LayoutParameters is { } size && size.Height != picture.Height)
                {
                    size.Height = picture.Height;
                    ring.Post(() => ring.LayoutParameters = size);
                }
            };
            frame.AddView(ring, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0));
        }
        return frame;
    }

    private static SpannableString Marked(Passage passage, Box? word)
    {
        var text = new SpannableString(passage.Text);
        if (word is { } where && passage.SpanOf(where) is var (start, length))
        {
            text.SetSpan(new ForegroundColorSpan(PaperTheme.ProblemText), start, start + length, SpanTypes.ExclusiveExclusive);
            text.SetSpan(new UnderlineSpan(), start, start + length, SpanTypes.ExclusiveExclusive);
        }
        return text;
    }

    private TextView WordsToTap(Passage passage)
    {
        var text = PaperUi.Body(host, "");
        text.SetText(Marked(passage, tapped), TextView.BufferType.Spannable);
        text.Clickable = true;
        text.Touch += (_, args) =>
        {
            args.Handled = false;
            if (args.Event is { Action: MotionEventActions.Up } up && passage.At(text.GetOffsetForPosition(up.GetX(), up.GetY())) is { } word)
            {
                tapped = word.Box;
                text.SetText(Marked(passage, tapped), TextView.BufferType.Spannable);
                right?.Enabled = true;
            }
        };
        return text;
    }

    // ---- Board 9 ----

    private View LandedPage()
    {
        var book = landed!;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(problem is { } wrong ? PaperUi.ProblemLine(host, wrong) : PaperUi.StatusLine(host, $"In your Library · {TimeFormats.Clock12(book.At)}"));
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        if (book.Cover is { } cover && File.Exists(cover))
        {
            row.AddView(Picture(cover, 99), Beside(DesignTokens.Space.X4));
        }
        var words = new LinearLayout(host) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Heading(host, book.Card.Title.Length > 0 ? book.Card.Title : "A scanned book"));
        words.AddView(PaperUi.Body(host, BookMakingWords.Where(book.ForTablet, book.ForTablet && ScanCourier.Load().OwesBook(book.Book))));
        words.AddView(PaperUi.Secondary(host, "The page photos are gone"));
        if (book.Card.ToTablet && !book.ForTablet)
        {
            words.AddView(PaperUi.ProblemLine(host, BookMakingWords.NotSet));
        }
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        column.AddView(row, Spaced(DesignTokens.Space.X3));

        column.AddView(PaperUi.Heading(host, LibraryShelf.Folder), Spaced(DesignTokens.Space.X6));
        foreach (var shelved in LibraryShelf.Rows(book.Library, book.Id))
        {
            var said = shelved.Depth switch
            {
                0 => PaperUi.Label(host, shelved.Text),
                1 => PaperUi.Body(host, shelved.Text),
                _ => PaperUi.Secondary(host, shelved.Text),
            };
            if (shelved.JustIn)
            {
                said.Background = PaperUi.Highlight(host, Hue);
                said.SetTextColor(PaperTheme.Ink);
            }
            var gap = shelved.Depth == 0 ? DesignTokens.Space.X3 : DesignTokens.Space.X1;
            column.AddView(said, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = PaperTheme.Dp(host, gap), LeftMargin = PaperTheme.Dp(host, DesignTokens.Space.X4) * shelved.Depth,
            });
        }
        return Scrolled(column);
    }

    private void OpenIt()
    {
        if (landed is not { } book)
        {
            return;
        }
        try
        {
            var epub = AndroidX.Core.Content.FileProvider.GetUriForFile(host, OutboxProvider.Authority(host), new Java.IO.File(book.Epub));
            var open = new Intent(Intent.ActionView);
            open.SetDataAndType(epub, "application/epub+zip");
            open.AddFlags(ActivityFlags.GrantReadUriPermission);
            host.StartActivity(open);
        }
        catch (Exception e) when (e is ActivityNotFoundException or Java.Lang.IllegalArgumentException)
        {
            problem = BookMakingWords.NothingOpens;
            changed();
        }
    }

    private ScrollView Scrolled(View column)
    {
        var scroll = new ScrollView(host);
        scroll.AddView(column);
        return scroll;
    }
}
