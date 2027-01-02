using Android.Content;
using Android.Views;
using Android.Widget;
using Codex.Domain.Books;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Domain.Plate;
using Codex.Infrastructure.Plate;
using Codex.Tablet;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Time;
using File = System.IO.File;
using Orientation = Android.Widget.Orientation;

namespace Plate;

/// <summary>
/// Scanning a book, from its cover to its place in the Library (approved boards): the Scan tab hands over to this while a book
/// is open and draws whatever it gives back.
/// </summary>
internal sealed partial class BookScan
{
    private enum Step
    {
        New,
        Choose,
        Card,
        Scanning,
        Pages,
        Making,
        Checks,
        Fix,
        Landed,
    }

    private readonly PlateActivity host;
    private readonly Func<FrameLayout> overlay;
    private readonly Action changed;
    private readonly BookStore store = BookStore.Shared;

    private string? open;
    private Step step;
    // No bigger than Claude needs to read a title page.
    private const int FrontSide = 1400;
    private const int FrontQuality = 85;

    private bool starting;
    private bool asking;
    private string? asked;
    private int arriving;
    private string? problem;
    private Action? renew;

    /// <param name="changed">Asks for the tab to be drawn again.</param>
    /// <param name="tabletTried">A book's copy for the reMarkable has been tried, and may still be owed.</param>
    public BookScan(PlateActivity host, Func<FrameLayout> overlay, Action changed, Action tabletTried)
    {
        (this.host, this.overlay, this.changed) = (host, overlay, changed);
        BookReading.Told = told => host.RunOnUiThread(() => PageRead(told));
        BookReading.Arrived = book => host.RunOnUiThread(() =>
        {
            if (book == open && step is Step.Card or Step.Scanning or Step.Pages)
            {
                renew?.Invoke();
            }
        });
        BookMakingJob.OnTablet = () => host.RunOnUiThread(() =>
        {
            tabletTried();
            if (step == Step.Landed)
            {
                changed();
            }
        });
        BookMakingJob.News = news => host.RunOnUiThread(() => Heard(news));
    }

    private HeldBook? Book => open is { } id ? store.Find(id) : null;

    /// <summary>Whether a book is open, and this has the tab.</summary>
    public bool IsOpen => starting || landed is not null || Book is not null;

    public string Title => step switch
    {
        Step.Choose => "Choose the scan",
        Step.Pages => "Pages",
        Step.Making => "Making the book",
        Step.Checks when draft is not null => BookMakingWords.ToCheck(draft),
        Step.Fix when Checking is { } check => BookMakingWords.PageName(NumberOf(check.Page)),
        Step.Landed => "Scan",
        Step.Scanning when Book is { Card.Title.Length: > 0 } book => book.Card.Title,
        _ => "A new book",
    };

    private static Android.Graphics.Color Hue => PaperTheme.ReferenceMark;

    // ---- The Scan tab's own page (board 1) ----

    /// <summary>The books waiting to be finished, and the door for a new one.</summary>
    public void AddDoors(LinearLayout column, Func<string, string, Action, View> door)
    {
        foreach (var book in store.Books)
        {
            column.AddView(Held(book));
        }
        column.AddView(door("Scan a book", "Becomes text you can read, in your Library", Start));
    }

    private View Held(HeldBook book)
    {
        var card = PaperUi.HairlineCard(host);
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        if (File.Exists(BookStore.Cover(book.Id)))
        {
            row.AddView(Picture(BookStore.Cover(book.Id), 99), Beside(DesignTokens.Space.X3));
        }

        var words = new LinearLayout(host) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Heading(host, book.Card.Title.Length > 0 ? book.Card.Title : "A new book"));
        if (book.Card.Author.Length > 0)
        {
            words.AddView(PaperUi.Secondary(host, book.Card.Author));
        }
        words.AddView(PaperUi.Secondary(host, BookWords.Progress(book)));
        if (book.Card.LastPage is { } last)
        {
            words.AddView(new BookProgressView(host, book.Held / (double)last, Hue),
                new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }
        var on = PaperUi.Label(host, BookMakingJob.For(book.Id)?.Doing ?? (store.Making(book.Id).Made ? BookMakingWords.Waiting
            : book.Scan is { Finished: false } scan ? BookReading.Progress(book.Id, scan).Words : BookWords.CarryOn(book)));
        on.SetTextColor(PaperTheme.Accent);
        words.AddView(on);
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        card.AddView(row);

        card.Clickable = true;
        card.Click += (_, _) =>
        {
            var going = BookMakingJob.For(book.Id);
            Open(book, store.Making(book.Id).Made || going is { Doing: not null } or { ToCheck: true } ? Step.Making
                : book.Card.Title.Length == 0 ? Step.Card : book.Whole && !BookReading.IsWaiting(book.Id) ? Step.Pages : Step.Scanning);
        };
        card.LongClickable = true;
        card.LongClick += (_, _) => ActionCard.Show(host, overlay(), book.Card.Title.Length > 0 ? book.Card.Title : "A new book", BookWords.Progress(book),
            new CardAction("Change what it says about the book", () => Open(book, Step.Card)),
            new CardAction("Make the book from the pages so far", () => Open(book, Step.Making)),
            new CardAction("Delete this book and its pages", () => Delete(book)));
        PaperUi.NameLongPress(card, "Actions for this book");
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X2);
        card.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = gap, BottomMargin = gap,
        };
        return card;
    }

    private void Start()
    {
        (open, starting) = (null, true);
        Go(Step.New);
    }

    private void Open(HeldBook book, Step at)
    {
        (open, starting, asked) = (book.Id, false, null);
        // Anything Android cut short last time is read now.
        Read(book.Id);
        Go(at);
        AskOnceRead(book.Id);
    }

    private void Read(string book) => _ = BookReading.RunAsync(book, host.Account);

    private void Go(Step next)
    {
        step = next;
        (problem, renew) = (null, null);
        if (next == Step.Making)
        {
            draft = null;
            PutTogether();
        }
        changed();
    }

    // Undo-first: the book leaves the list at once and its folder goes when the fold closes.
    private void Delete(HeldBook book)
    {
        store.Remove(book.Id);
        Close();
        DogEar.Show(host, overlay(), "Book deleted.", onUndo: () =>
        {
            store.Save(book);
            changed();
        });
        ForgetSoon(() => store.Forget(book.Id));
    }

    // A little after the fold has closed, however long the owner's phone gives it.
    private void ForgetSoon(Action forget)
    {
        var after = DogEar.UndoWindow(host) + TimeSpan.FromSeconds(2);
        Task.Run(async () =>
        {
            await Task.Delay(after);
            forget();
        });
    }

    private void Close()
    {
        (open, landed, draft, starting, renew) = (null, null, null, false, null);
        changed();
    }

    public bool GoBack()
    {
        if (!IsOpen)
        {
            return false;
        }

        if (step is Step.Making or Step.Checks or Step.Fix)
        {
            Go(step == Step.Making ? Step.Pages : step == Step.Checks ? Step.Making : Step.Checks);
            return true;
        }
        if (step == Step.Choose)
        {
            Go(Step.New);
            return true;
        }
        if (step == Step.Pages && Book is { Whole: false })
        {
            Go(Step.Scanning);
            return true;
        }
        if (Book is { } book && IsEmpty(book))
        {
            LetGo(book);
        }
        Close();
        return true;
    }

    // A book nobody got as far as scanning isn't worth keeping.
    private bool IsEmpty(HeldBook book) =>
        book is { Pages.Count: 0, Card.Title.Length: 0 } && arriving == 0 && !File.Exists(BookStore.Cover(book.Id)) && !BookReading.IsWaiting(book.Id);

    private void LetGo(HeldBook book)
    {
        store.Remove(book.Id);
        store.Forget(book.Id);
    }

    // ---- Drawing ----

    public View BuildView() => step switch
    {
        Step.New => NewPage(),
        Step.Choose => ChoosePage(),
        Step.Card => CardPage(),
        Step.Pages => PagesPage(),
        Step.Making => MakingPage(),
        Step.Checks => ChecksPage(),
        Step.Fix => FixPage(),
        Step.Landed => LandedPage(),
        _ => Book!.Scan is { Finished: false } ? ReadingPage() : BetweenPage(),
    };

    public View? BuildBar() => step switch
    {
        Step.New or Step.Choose => null,
        Step.Card => PaperUi.BottomBar(host,
            PaperUi.QuietButton(host, "Start over", () => Delete(Book!)),
            Book!.Scan is null ? PaperUi.PrimaryButton(host, "Scan more pages", () => Scan())
            : BookReading.IsWaiting(open!) ? PaperUi.PrimaryButton(host, "Read its pages", () => Go(Step.Scanning))
            : PaperUi.PrimaryButton(host, "Pages", () => Go(Step.Pages))),
        // Nothing to do here but wait, until every page is in.
        Step.Pages when BookReading.IsWaiting(open!) => null,
        Step.Pages => Book!.Count.Missing.Count > 0
            ? PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Scan more", () => Scan()),
                PaperUi.PrimaryButton(host, BookWords.ScanMissing(Book!), () => Scan(before: Book!.AfterFirstGap)))
            : Book!.Pages.Count == 0 ? PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, "Scan more", () => Scan()))
            : PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Scan more", () => Scan()), PaperUi.PrimaryButton(host, "Make the book", () => Go(Step.Making))),
        Step.Making or Step.Checks or Step.Fix or Step.Landed => MakingBar(),
        _ when Book!.Scan is { Finished: false } => problem is null
            ? PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Pages", () => Go(Step.Pages)))
            : PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Pages", () => Go(Step.Pages)), PaperUi.PrimaryButton(host, "Try again", () =>
            {
                Read(open!);
                Go(Step.Scanning);
            })),
        _ => PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Pages", () => Go(Step.Pages)), PaperUi.PrimaryButton(host, "Scan more pages", () => Scan())),
    };

    // ---- How its pages get here ----

    private View NewPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.Secondary(host, "How will its pages get here?"));
        column.AddView(Door("Scan its pages", "The cover first, then one page at a time", () => Scan()));
        column.AddView(Door("Use a scan from Drive", "A PDF of a book you’ve already scanned", () => Go(Step.Choose)));
        column.AddView(PaperUi.Secondary(host, BookWords.FromTheScanner), Spaced(DesignTokens.Space.X4));
        if (problem is not null)
        {
            column.AddView(PaperUi.ProblemLine(host, problem), Spaced(DesignTokens.Space.X3));
        }
        return column;
    }

    private View Door(string title, string detail, Action go)
    {
        var card = PaperUi.HairlineCard(host);
        card.AddView(PaperUi.Body(host, title));
        card.AddView(PaperUi.Secondary(host, detail));
        card.Clickable = true;
        card.Click += (_, _) => go();
        card.LayoutParameters = Spaced(DesignTokens.Space.X3);
        return card;
    }

    private View ChoosePage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var heading = PaperUi.StatusLine(host, "Looking in Drive…");
        column.AddView(heading);
        var field = PaperUi.Field(host, "Find by name");
        column.AddView(field, Spaced(DesignTokens.Space.X2));
        var rows = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(rows);
        column.AddView(PaperUi.Secondary(host, BookWords.StaysInDrive), Spaced(DesignTokens.Space.X4));

        var typing = 0;
        async void Look(string name, int wait)
        {
            var mine = ++typing;
            await Task.Delay(wait);
            if (mine != typing)
            {
                return;
            }
            try
            {
                var found = await Task.Run(() => new PlateDrive(host.Account).NewestPdfsAsync(name.Trim(), CancellationToken.None));
                if (mine != typing)
                {
                    return;
                }
                heading.Text = found.Count > 0 ? "PDFs in Drive, newest first" : "No PDF by that name";
                rows.RemoveAllViews();
                foreach (var pdf in found)
                {
                    rows.AddView(Row(pdf));
                }
            }
            catch (Exception e)
            {
                HeadLog.Warn("Plate", "Drive’s PDFs couldn’t be listed", e);
                heading.Text = PlainError.Describe(e, "Drive");
            }
        }
        field.TextChanged += (_, _) => Look(field.Text ?? "", 400);
        Look("", 0);

        var scroll = new ScrollView(host);
        scroll.AddView(column);
        return scroll;
    }

    private View Row(DrivePdf pdf)
    {
        var row = new LinearLayout(host) { Orientation = Orientation.Vertical, Clickable = true };
        var pad = PaperTheme.Dp(host, DesignTokens.Space.X2);
        row.SetPadding(0, pad, 0, pad);
        row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        row.AddView(PaperUi.Body(host, pdf.Name));
        row.AddView(PaperUi.Secondary(host, $"{TimeFormats.DayShort(pdf.Changed.LocalDateTime, DateTime.Now)} · {Quantities.Size(pdf.Size)}"));
        row.Click += (_, _) =>
        {
            var book = store.Start(DateTime.Now) with { Scan = new DriveScan(pdf.Id, pdf.Name) };
            store.Save(book);
            Open(book, Step.Card);
        };
        return row;
    }

    // ---- The scanner ----

    /// <param name="over">The page the first one scanned replaces.</param>
    /// <param name="before">The page a gap comes before.</param>
    private void Scan(string? over = null, string? before = null)
    {
        var book = open ?? store.Start(DateTime.Now).Id;
        (open, starting) = (book, false);
        BookStore.Scanning = (book, over, before);
        PageScanner.Open(host, ScanArea.BookScanRequest, TapWatch.Action(PlateKeyActions.BookPage, TimeSpan.FromSeconds(15)), why =>
        {
            Scanned([]);
            problem = why;
            changed();
        });
    }

    /// <summary>A run of the scanner is over. It may have been opened by a Plate that Android has closed since.</summary>
    public async void Scanned(IReadOnlyList<string> pages)
    {
        var scanning = BookStore.Scanning;
        BookStore.Scanning = null;
        if (scanning is not var (id, over, before) || store.Find(id) is not { } book)
        {
            return;
        }
        if (pages.Count == 0)
        {
            if (IsEmpty(book))
            {
                LetGo(book);
                Start();
            }
            else if (open != id)
            {
                Open(book, Step.Scanning);
            }
            return;
        }

        arriving = pages.Count;
        (open, starting) = (id, false);
        Go(book.Pages.Count == 0 && book.Card.Title.Length == 0 ? Step.Card : over is null && before is null ? Step.Scanning : Step.Pages);
        try
        {
            // Kept before anything else: the scanner clears its own copies away.
            await Task.Run(() =>
            {
                foreach (var (page, uri) in PageScan.Run(DateTime.Now, pages.Count, over, before).Zip(pages))
                {
                    var file = BookStore.Waiting(id, page);
                    using (var from = host.ContentResolver!.OpenInputStream(Android.Net.Uri.Parse(uri)!) ?? throw new FileNotFoundException("A scanned page is no longer on the phone."))
                    using (var to = File.Create(file + ".new"))
                    {
                        from.CopyTo(to);
                    }
                    File.Move(file + ".new", file, overwrite: true);
                }
            });
        }
        catch (Exception e)
        {
            HeadLog.Warn("Plate", "Scanned pages of a book couldn’t be kept", e);
            problem = PlainError.Describe(e);
        }
        arriving = 0;
        Read(id);
        renew?.Invoke();
    }

    private void PageRead(PageTold told)
    {
        AskOnceRead(told.Book);
        if (told.Book != open || Book is not { } book)
        {
            return;
        }
        // What Claude couldn’t tell of the cover still stands while later pages come in.
        problem = told.Problem ?? (step == Step.Card ? problem : null);
        var done = !BookReading.IsWaiting(told.Book);
        switch (step)
        {
            case Step.Scanning when done && book.Scan is not null:
                Go(Step.Pages);
                break;
            case Step.Card when book.Pages.Count <= BookFront.Pages || problem is not null:
            case Step.Scanning or Step.Pages when done || problem is not null:
                changed();
                break;
            default:
                // In place, so nothing jumps under the owner's finger every few seconds.
                renew?.Invoke();
                break;
        }
    }

    // Between two runs of the scanner.
    private View BetweenPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var coming = Coming(column);
        var next = PaperUi.Body(host, "");
        column.AddView(next, Spaced(DesignTokens.Space.X4));
        column.AddView(PaperUi.Secondary(host, BookWords.ComesBack(ScanTray.PagesPerScannerRun)), Spaced(DesignTokens.Space.X2));
        var notes = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(notes);
        renew = () =>
        {
            if (Book is not { } book)
            {
                return;
            }
            coming(BookWords.Progress(book), book.Card.LastPage is { } last ? book.Held / (double)last : null);
            var waiting = arriving + BookStore.Waiting(book.Id).Count;
            next.Text = waiting > 0 ? BookWords.StillReading(waiting) : BookWords.Next(book);
            next.Visibility = next.Text.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
            column.KeepScreenOn = waiting > 0;
            notes.RemoveAllViews();
            foreach (var words in BookWords.Troubles(book).Take(2).Select(trouble => $"{trouble.Headline} {trouble.Detail}").Prepend(problem).OfType<string>())
            {
                notes.AddView(PaperUi.WarningCard(host, words), Spaced(DesignTokens.Space.X3));
            }
        };
        renew();
        return Scrolled(column);
    }

    // A finished scan being read.
    private View ReadingPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var coming = Coming(column);
        column.AddView(PaperUi.Secondary(host, BookWords.AtNoCost), Spaced(DesignTokens.Space.X4));
        column.AddView(PaperUi.Secondary(host, BookWords.Meanwhile), Spaced(DesignTokens.Space.X2));
        if (problem is not null)
        {
            column.AddView(PaperUi.WarningCard(host, problem), Spaced(DesignTokens.Space.X3));
        }
        renew = () =>
        {
            if (Book?.Scan is { } scan)
            {
                var (words, share) = BookReading.Progress(open!, scan);
                coming(words, share);
                column.KeepScreenOn = problem is null;
            }
        };
        renew();
        return Scrolled(column);
    }

    // The line, the pencil line under it and the last four pages, kept up to date.
    private Action<string, double?> Coming(LinearLayout column)
    {
        const int Shown = 4;
        var line = PaperUi.Heading(host, "");
        column.AddView(line);
        var bar = new FrameLayout(host);
        column.AddView(bar, Spaced(DesignTokens.Space.X2));
        var label = PaperUi.Secondary(host, "The last four");
        column.AddView(label, Spaced(DesignTokens.Space.X4));
        var pictures = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        column.AddView(pictures, Spaced(DesignTokens.Space.X2));
        return (words, share) =>
        {
            line.Text = words;
            bar.RemoveAllViews();
            if (share is { } come)
            {
                bar.AddView(new BookProgressView(host, come, Hue));
            }
            pictures.RemoveAllViews();
            var last = Book!.Pages.OrderBy(page => page.TakenAt).TakeLast(Shown).ToList();
            label.Visibility = last.Count == Shown ? ViewStates.Visible : ViewStates.Gone;
            foreach (var page in last)
            {
                pictures.AddView(Picture(BookStore.Small(open!, page.Id), 99, 1), Beside(DesignTokens.Space.X2));
            }
        };
    }

    private View CardPage()
    {
        var book = Book!;
        var card = book.Card;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        string Status() => asking || arriving > 0 || book.Card.Title.Length == 0 && problem is null && asked is null
            ? Book?.Scan is { Pages: null } scan ? BookReading.Progress(book.Id, scan).Words : BookWords.FirstPages : problem ?? BookWords.ReadFromFirst;
        var status = PaperUi.StatusLine(host, Status());
        renew = () => status.Text = Status();
        column.AddView(status);

        var pictures = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        foreach (var file in FrontPictures(book))
        {
            pictures.AddView(Picture(file, 132), Beside(DesignTokens.Space.X4));
        }
        column.AddView(pictures, Spaced(DesignTokens.Space.X3));

        column.AddView(Field("Title", card.Title, () => Ask("Title", card.Title, text => card with { Title = text })));
        column.AddView(Field("Author", card.Author, () => Ask("Author", card.Author, text => card with { Author = text })));
        column.AddView(Field("Genre", card.Genre, () => Ask("Genre", card.Genre, text => card with { Genre = text })));
        column.AddView(Field("Shelf", card.Author.Length == 0 && !card.OnSeriesShelf ? "" : BookWords.Shelf(card), ChooseShelf));
        column.AddView(Field("Last page", card.LastPage?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", AskLastPage));
        column.AddView(TabletTick(card));

        var scroll = new ScrollView(host);
        scroll.AddView(column);
        return scroll;
    }

    private static IEnumerable<string> FrontPictures(HeldBook book)
    {
        var first = book.Pages.Take(BookFront.Pages).ToList();
        var readings = first.Select(page => File.Exists(BookStore.Reading(book.Id, page.Id)) ? HeldBookCodec.ReadPage(File.ReadAllText(BookStore.Reading(book.Id, page.Id))) : null)
            .Select(page => page ?? new ReadPage(1, 1, [])).ToList();
        var title = Math.Max(0, BookFront.TitlePage(readings, book.Card.Title));
        return new[] { BookStore.Cover(book.Id) }.Concat(first.Skip(title).Take(1).Select(page => BookStore.Small(book.Id, page.Id))).Where(File.Exists);
    }

    private View TabletTick(BookCard card) => PostSendCards.TickRow(host, "Send it to the reMarkable too", TabletPairing.IsPaired ? null : BookMakingWords.NotPaired, card.ToTablet, on =>
    {
        Change(held => held with { ToTablet = on });
        // One already made was made the other way.
        store.ChangeMaking(open!, making => making with { Made = false });
    });

    private View Field(string name, string value, Action change)
    {
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal, Clickable = true };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        row.AddView(PaperUi.Secondary(host, name), new LinearLayout.LayoutParams(PaperTheme.Dp(host, 72), ViewGroup.LayoutParams.WrapContent));
        row.AddView(value.Length > 0 ? PaperUi.Body(host, value) : PaperUi.BodyMuted(host, BookWords.Unknown),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        var link = PaperUi.Label(host, "Change");
        link.SetTextColor(PaperTheme.Accent);
        row.AddView(link);
        row.Click += (_, _) => change();
        return row;
    }

    private HeldBook? Change(Func<BookCard, BookCard> change) =>
        open is { } id ? store.Change(id, book => book with { Card = change(book.Card) }) : null;

    private void Ask(string name, string value, Func<string, BookCard> change) =>
        ActionCard.AskText(host, overlay(), name, null, name, value, "Keep it", text =>
        {
            Change(_ => change(text.Trim()));
            changed();
            return null;
        });

    private void AskLastPage() =>
        ActionCard.AskText(host, overlay(), "Last page", "The last page number printed in the book, so Plate can tell when it has them all.",
            "Page number", Book!.Card.LastPage?.ToString(System.Globalization.CultureInfo.InvariantCulture), "Keep it", text =>
            {
                var number = int.TryParse(text.Trim(), out var typed) && typed is > 0 and < 5000 ? typed : (int?)null;
                if (number is null && text.Trim().Length > 0)
                {
                    return "Type the number as the page has it.";
                }
                Change(card => card with { LastPage = number });
                changed();
                return null;
            }).InputType = Android.Text.InputTypes.ClassNumber;

    private void ChooseShelf()
    {
        var card = Book!.Card;
        var choices = new List<CardAction>();
        if (card.Author.Length > 0)
        {
            choices.Add(new CardAction($"By author, {BookWords.Filed(card.Author)}", () => { Change(held => held with { SharedSeries = false }); changed(); }));
        }
        if (card.Series.Length > 0)
        {
            choices.Add(new CardAction($"{card.Series}, a series", () => { Change(held => held with { SharedSeries = true }); changed(); }));
        }
        choices.Add(new CardAction("Another series…", () =>
            ActionCard.AskText(host, overlay(), "Series", "A shelf for a line several authors write.", "Series", card.Series, "Keep it", text =>
            {
                Change(held => held with { Series = text.Trim(), SharedSeries = text.Trim().Length > 0 });
                changed();
                return null;
            })));
        ActionCard.Show(host, overlay(), "Shelf", null, [.. choices]);
    }

    private View PagesPage()
    {
        var book = Book!;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var reading = BookReading.IsWaiting(book.Id);
        var progress = PaperUi.Secondary(host, "");
        column.AddView(progress);
        if (problem is not null)
        {
            column.AddView(PaperUi.ProblemLine(host, problem));
        }
        // While pages are still coming in, one not read yet isn't missing.
        foreach (var (headline, detail) in reading ? [] : BookWords.Troubles(book).Take(2))
        {
            column.AddView(PaperUi.WarningCard(host, $"{headline} {detail}"), Spaced(DesignTokens.Space.X2));
        }

        var cells = PageGrid.Of(book);
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X2);
        var grid = new GridView(host) { NumColumns = 4 };
        grid.SetHorizontalSpacing(gap);
        grid.SetVerticalSpacing(gap);
        grid.StretchMode = StretchMode.StretchColumnWidth;
        var adapter = new PageGridAdapter(host, book.Id, cells, HoldPage);
        grid.Adapter = adapter;
        renew = () =>
        {
            if (Book is not { } now)
            {
                return;
            }
            progress.Text = now.Scan is { Finished: false } scan ? BookReading.Progress(now.Id, scan).Words
                : arriving + BookStore.Waiting(now.Id).Count is > 0 and var waiting ? BookWords.StillReading(waiting)
                : now.Whole ? "Every page is here" : BookWords.Pages(now);
            adapter.Show(PageGrid.Of(now));
        };
        renew();
        // Opens where something is wrong, or else at the last page taken.
        var trouble = cells.ToList().FindIndex(cell => cell.Kind != PageCellKind.Taken);
        grid.SetSelection(Math.Max(0, trouble >= 0 ? trouble - 6 : cells.Count - 1));
        column.AddView(grid, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1, TopMargin = gap });
        column.AddView(PaperUi.Secondary(host, BookWords.HoldAPage), Spaced(DesignTokens.Space.X2));
        return column;
    }

    private void HoldPage(PageCell cell)
    {
        if (cell.Page is not { } page || open is not { } id)
        {
            return;
        }

        ActionCard.Show(host, overlay(), BookWords.Cell(cell), null,
            new CardAction("Scan it again", () => Scan(over: page.Id)),
            new CardAction("Remove this page", () =>
            {
                var at = Book!.Pages.ToList().FindIndex(held => held.Id == page.Id);
                store.Change(id, book => book.Without(page.Id));
                changed();
                DogEar.Show(host, overlay(), "Page removed.", onUndo: () =>
                {
                    store.Change(id, book => book.PutBack(page, at));
                    changed();
                });
                ForgetSoon(() => store.ForgetPage(id, page.Id));
            }));
    }

    // ---- What the book is ----

    // Once its first pages are in, and once only, unless the book is opened again.
    private void AskOnceRead(string id)
    {
        if (id != open || asking || asked == id || Book is not { Card: { Title.Length: 0, Author.Length: 0 } } book)
        {
            return;
        }
        var has = book.Pages.Count + (File.Exists(BookStore.Cover(id)) ? 1 : 0);
        if (has >= BookFront.Pages || has > 0 && arriving == 0 && !BookReading.IsWaiting(id))
        {
            AskAboutIt(book);
        }
    }

    private async void AskAboutIt(HeldBook book)
    {
        asked = book.Id;
        asking = true;
        changed();
        try
        {
            var jpegs = new List<byte[]>();
            foreach (var file in book.Pages.Select(page => BookStore.Photo(book.Id, page.Id)).Prepend(BookStore.Cover(book.Id)).Where(File.Exists).Take(BookFront.Pages))
            {
                if (await Task.Run(() => BookMakingJob.Cut(file, null, FrontSide, FrontQuality)) is { } jpeg)
                {
                    jpegs.Add(jpeg);
                }
            }
            var options = VoiceOptionsAccess.ForHead(host.Account.GetAccessToken, "Plate");
            await options.RefreshAsync(CancellationToken.None);
            var client = new BookCardClient(HeadHttp.Shared, options, HeadCredentialHealth.Store(), said => HeadLog.Warn("Plate", said));
            var genres = store.Books.Select(held => held.Card.Genre).Where(genre => genre.Length > 0).Distinct().ToList();
            var card = await client.AskAsync(jpegs, genres, CancellationToken.None);
            problem = card is null ? BookWords.CardNotRead : null;
            if (card is not null)
            {
                // What the owner has typed meanwhile stands.
                store.Change(book.Id, held => held.Card.Title.Length > 0 ? held
                    : held with { Card = card with { LastPage = held.Card.LastPage, ToTablet = held.Card.ToTablet } });
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A cover couldn’t be asked about", e);
            problem = BookWords.CardNotRead;
        }
        finally
        {
            asking = false;
            if (open == book.Id)
            {
                changed();
            }
        }
    }

    // ---- Coming and going ----

    /// <summary>Pages Android cut short are read as Plate comes back.</summary>
    public void Resume()
    {
        foreach (var book in store.Books.Where(book => BookReading.IsWaiting(book.Id)))
        {
            Read(book.Id);
        }
        // So is a book on its way to being made, or to Drive.
        foreach (var book in store.Books.Where(book => store.Making(book.Id) is { Going: true } or { Made: true }))
        {
            _ = BookMakingJob.RunAsync(book.Id, host.Account, asItIs: false);
        }
    }

    // ---- Small pieces ----

    private ImageView Picture(string file, int heightDp, int sample = 3)
    {
        var picture = new ImageView(host) { Background = PaperUi.Outline(host, PaperTheme.PaperShade, PaperTheme.Ink, 0) };
        picture.ImportantForAccessibility = ImportantForAccessibility.No;
        using var bounds = new Android.Graphics.BitmapFactory.Options { InSampleSize = sample };
        picture.SetImageBitmap(Android.Graphics.BitmapFactory.DecodeFile(file, bounds));
        picture.SetAdjustViewBounds(true);
        picture.SetMaxHeight(PaperTheme.Dp(host, heightDp));
        picture.SetMaxWidth(PaperTheme.Dp(host, heightDp));
        return picture;
    }

    private LinearLayout.LayoutParams Beside(int gap) =>
        new(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { MarginEnd = PaperTheme.Dp(host, gap) };

    private LinearLayout.LayoutParams Spaced(int gap) =>
        new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = PaperTheme.Dp(host, gap) };
}
