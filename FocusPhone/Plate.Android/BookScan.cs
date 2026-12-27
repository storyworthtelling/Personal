using Android.Content;
using Android.Media;
using Android.Views;
using Android.Widget;
using AndroidX.Camera.Core;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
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
using File = System.IO.File;
using Orientation = Android.Widget.Orientation;

namespace Plate;

/// <summary>
/// Scanning a book, from its cover to its place in the Library (approved boards 1 to 9): the Scan tab hands over to this while a book
/// is open and draws whatever it gives back.
/// </summary>
internal sealed partial class BookScan
{
    private enum Step
    {
        Cover,
        TitlePage,
        Card,
        Taking,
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
    private readonly MediaActionSound click = new();

    private string? open;
    private Step step;
    private HandsFree watch = new();
    private bool paused;
    private bool showing;
    private bool taking;
    private bool asking;
    private string? taken;
    private string? problem;
    private PreviewView? preview;
    private PageOutlineView? outline;
    private TextView? line;
    private TextView? slip;
    private TextView? progress;
    private KeyAction? shot;

    /// <param name="changed">Asks for the tab to be drawn again.</param>
    /// <param name="tabletTried">A book's copy for the reMarkable has been tried, and may still be owed.</param>
    public BookScan(PlateActivity host, Func<FrameLayout> overlay, Action changed, Action tabletTried)
    {
        (this.host, this.overlay, this.changed) = (host, overlay, changed);
        BookReading.Read = read => host.RunOnUiThread(() => PagesRead(read));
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
    public bool IsOpen => landed is not null || Book is not null;

    public string Title => step switch
    {
        Step.Pages => "Pages",
        Step.Making => "Making the book",
        Step.Checks when draft is not null => BookMakingWords.ToCheck(draft),
        Step.Fix when Checking is { } check => BookMakingWords.PageName(NumberOf(check.Page)),
        Step.Landed => "Scan",
        Step.Taking when Book is { Card.Title.Length: > 0 } book => book.Card.Title,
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
        var on = PaperUi.Label(host, BookMakingJob.For(book.Id)?.Doing ?? (store.Making(book.Id).Made ? BookMakingWords.Waiting : BookWords.CarryOn(book)));
        on.SetTextColor(PaperTheme.Accent);
        words.AddView(on);
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        card.AddView(row);

        card.Clickable = true;
        card.Click += (_, _) =>
        {
            var going = BookMakingJob.For(book.Id);
            Open(book, store.Making(book.Id).Made || going is { Doing: not null } or { ToCheck: true } ? Step.Making
                : book.Card.Title.Length == 0 ? Step.Card : book.Whole ? Step.Pages : Step.Taking);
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

    private void Start() => Open(store.Start(DateTime.Now), Step.Cover);

    private void Open(HeldBook book, Step at)
    {
        open = book.Id;
        // Anything Android cut short last time is read now.
        _ = BookReading.RunAsync(book.Id);
        Go(at);
    }

    private void Go(Step next)
    {
        if (next is Step.Card or Step.Pages && step is Step.Cover or Step.TitlePage or Step.Taking)
        {
            LetGo();
        }
        step = next;
        (problem, taken, paused) = (null, null, false);
        watch = new HandsFree();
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
        LetGo();
        (open, landed, draft) = (null, null, null);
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
        if (step == Step.Pages && Book is { Whole: false })
        {
            Go(Step.Taking);
            return true;
        }
        // A book nobody got as far as photographing isn't worth keeping.
        if (Book is { Pages.Count: 0, Card.Title.Length: 0 } empty && !File.Exists(BookStore.Cover(empty.Id)))
        {
            store.Remove(empty.Id);
            store.Forget(empty.Id);
        }
        Close();
        return true;
    }

    // ---- Drawing ----

    public View BuildView() => step switch
    {
        Step.Card => CardPage(),
        Step.Pages => PagesPage(),
        Step.Making => MakingPage(),
        Step.Checks => ChecksPage(),
        Step.Fix => FixPage(),
        Step.Landed => LandedPage(),
        _ => TakingPage(),
    };

    public View? BuildBar() => step switch
    {
        Step.Cover => PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, "Take", TakeCover)),
        Step.TitlePage => PaperUi.BottomBar(host,
            PaperUi.QuietButton(host, "It has none", () => { Go(Step.Card); AskAboutIt(); }), PaperUi.PrimaryButton(host, "Take", TakeCover)),
        Step.Card => PaperUi.BottomBar(host,
            PaperUi.QuietButton(host, "Start over", () => Delete(Book!)),
            PaperUi.PrimaryButton(host, Book!.Pages.Count == 0 ? "Scan the pages" : "Carry on", () => Go(Step.Taking))),
        Step.Pages => Book!.Count.Missing.Count > 0
            ? PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Carry on", CarryOn),
                PaperUi.PrimaryButton(host, BookWords.TakeMissing(Book!), () => Go(Step.Taking)))
            : Book!.Pages.Count == 0 ? PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, "Carry on", CarryOn))
            : PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Carry on", CarryOn), PaperUi.PrimaryButton(host, "Make the book", () => Go(Step.Making))),
        Step.Making or Step.Checks or Step.Fix or Step.Landed => MakingBar(),
        _ => PaperUi.BottomBar(host, PaperUi.SecondaryButton(host, "Pages", () => Go(Step.Pages)),
            BookStore.Way != TakingWay.HandsFree ? PaperUi.PrimaryButton(host, "Take", TakePages)
            : PaperUi.PrimaryButton(host, paused ? "Carry on" : "Pause", () => { paused = !paused; watch = new HandsFree(); changed(); })),
    };

    // Carrying on lets go of a page that was going to be taken again and never was.
    private void CarryOn()
    {
        if (Book is { Retaking: not null } book)
        {
            store.Change(book.Id, held => held with { Retaking = null });
        }
        Go(Step.Taking);
    }

    private bool IsCover => step is Step.Cover or Step.TitlePage;

    // Boards 3 and 4, and the same window for the cover and the title page.
    private View TakingPage()
    {
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        progress = PaperUi.Secondary(host, step switch
        {
            Step.Cover => "First, the cover",
            Step.TitlePage => "Now the title page",
            _ => BookWords.Progress(Book!),
        });
        column.AddView(progress);

        preview = new PreviewView(host) { KeepScreenOn = true };
        outline = new PageOutlineView(host);
        var window = new RatioFrame(host) { Background = PaperUi.Outline(host, PaperTheme.PaperShade, PaperTheme.Ink, 0) };
        window.SetRatio(CaptureRatio.ThreeFour);
        var fill = ViewGroup.LayoutParams.MatchParent;
        window.AddView(preview, new FrameLayout.LayoutParams(fill, fill));
        window.AddView(outline, new FrameLayout.LayoutParams(fill, fill));
        slip = PaperUi.Label(host, taken ?? "");
        slip.Background = PaperUi.Fill(host, PaperTheme.PaperBright, DesignTokens.Shape.RadiusInput);
        var pad = PaperTheme.Dp(host, DesignTokens.Space.X2);
        slip.SetPadding(pad, pad / 2, pad, pad / 2);
        slip.Visibility = taken is null ? ViewStates.Gone : ViewStates.Visible;
        slip.AccessibilityLiveRegion = AccessibilityLiveRegion.Polite;
        window.AddView(slip, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom | GravityFlags.Start, LeftMargin = pad, BottomMargin = pad,
        });
        column.AddView(window, Spaced(DesignTokens.Space.X3));

        if (!IsCover)
        {
            column.AddView(PaperUi.Segmented(host, ["Hands-free", "Two pages", "One page"], index =>
            {
                BookStore.Way = (TakingWay)index;
                (problem, paused) = (null, false);
                watch = new HandsFree();
                changed();
            }, (int)BookStore.Way, Hue), Spaced(DesignTokens.Space.X3));
        }

        line = PaperUi.StatusLine(host, Line());
        column.AddView(line, Spaced(DesignTokens.Space.X3));
        if (showing)
        {
            host.Camera.BindBook(preview, Looked);
        }

        var scroll = new ScrollView(host) { FillViewport = true };
        scroll.AddView(column);
        return scroll;
    }

    private string Line() =>
        problem ?? (step switch
        {
            Step.Cover => "Lay the book flat and tap Take.",
            Step.TitlePage => "The page inside with the title and the author on it.",
            _ when Book is { } book && (book.Retaking is not null || book.Count.Missing.Count > 0) => BookWords.Wanted(book),
            _ when paused => "Paused. Tap Carry on when you’re ready.",
            _ => BookWords.Way(BookStore.Way),
        });

    // Board 2.
    private View CardPage()
    {
        var book = Book!;
        var card = book.Card;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.StatusLine(host, asking ? "Reading the cover…" : problem ?? "Read from the cover and title page"));

        var pictures = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        foreach (var file in new[] { BookStore.Cover(book.Id), BookStore.TitlePage(book.Id) }.Where(File.Exists))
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

    // Board 5.
    private View PagesPage()
    {
        var book = Book!;
        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        progress = PaperUi.StatusLine(host, book.Whole ? "Every page is here" : BookWords.Pages(book));
        column.AddView(progress);
        foreach (var (headline, detail) in BookWords.Troubles(book).Take(2))
        {
            column.AddView(PaperUi.WarningCard(host, $"{headline} {detail}"), Spaced(DesignTokens.Space.X2));
        }

        var cells = PageGrid.Of(book);
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X2);
        var grid = new GridView(host) { NumColumns = 4 };
        grid.SetHorizontalSpacing(gap);
        grid.SetVerticalSpacing(gap);
        grid.StretchMode = StretchMode.StretchColumnWidth;
        grid.Adapter = new PageGridAdapter(host, book.Id, cells, HoldPage);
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
            new CardAction("Take it again", () =>
            {
                store.Change(id, book => book with { Retaking = page.Id });
                Go(Step.Taking);
            }),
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

    // ---- Taking ----

    // A look at the live picture, off the UI thread.
    private void Looked(GreyPhoto frame)
    {
        if (open is null || !showing)
        {
            return;
        }

        var two = !IsCover && BookStore.Way != TakingWay.OnePage;
        var found = SpreadFinder.Find(frame, two);
        var pages = found?.Pages.Select(page => (IReadOnlyList<Spot>)[.. page.Outline.Select(spot => new Spot(spot.X / frame.Width, spot.Y / frame.Height))]).ToList() ?? [];
        var take = step == Step.Taking && BookStore.Way == TakingWay.HandsFree && !paused && !taking
            && watch.Look(frame, found is not null, TimeSpan.FromMilliseconds(Environment.TickCount64)) == HandsFreeStep.Take;
        host.RunOnUiThread(() =>
        {
            outline?.Show(pages);
            if (take)
            {
                TakePages();
            }
        });
    }

    private void TakePages()
    {
        if (open is not { } id)
        {
            return;
        }
        var way = BookStore.Way;
        shot = way == TakingWay.HandsFree ? null : TapWatch.Action(PlateKeyActions.BookPage, TimeSpan.FromSeconds(30));
        Take(BookStore.NewShot(id, DateTime.Now, way), () =>
        {
            Say(BookWords.Reading, null);
            _ = BookReading.RunAsync(id);
        });
    }

    private void TakeCover()
    {
        if (open is not { } id)
        {
            return;
        }
        var first = step == Step.Cover;
        var file = first ? BookStore.Cover(id) : BookStore.TitlePage(id);
        Take(file + ".new", async () =>
        {
            Go(first ? Step.TitlePage : Step.Card);
            await Task.Run(() =>
            {
                using var cover = BookPageReader.Cover(file + ".new");
                BookStore.WriteJpeg(cover, file, 85);
                File.Delete(file + ".new");
            });
            if (first)
            {
                return;
            }
            changed();
            AskAboutIt();
        });
    }

    private void Take(string file, Action done)
    {
        if (taking)
        {
            return;
        }
        if (host.Camera.Capture is not { } capture)
        {
            Say(null, "The camera isn’t ready yet.");
            return;
        }

        taking = true;
        click.Play(MediaActionSoundType.ShutterClick);
        var into = new ImageCapture.OutputFileOptions.Builder(new Java.IO.File(file)).Build();
        capture.TakePicture(into, ContextCompat.GetMainExecutor(host), new Shutter(
            () =>
            {
                taking = false;
                done();
            },
            error =>
            {
                taking = false;
                watch.Again();
                shot?.Failed("the camera refused");
                HeadLog.Warn("Plate", "A photo of a book couldn’t be taken", error);
                Say(null, "That picture didn’t come out. Take it again.");
            }));
    }

    private sealed class Shutter(Action saved, Action<Exception?> failed) : Java.Lang.Object, ImageCapture.IOnImageSavedCallback
    {
        public void OnImageSaved(ImageCapture.OutputFileResults? results) => saved();

        public void OnError(ImageCaptureException? exception) => failed(exception);
    }

    private void PagesRead(ShotRead read)
    {
        if (read.Numbers.Count > 0 || read.Problem is null)
        {
            shot?.Succeeded();
        }
        else
        {
            shot?.Failed("no pages");
        }
        shot = null;
        if (read.Book != open)
        {
            return;
        }
        if (step == Step.Pages)
        {
            changed();
            return;
        }
        if (step == Step.Taking)
        {
            Say(read.Numbers.Count > 0 ? BookWords.Taken(read.Numbers) : read.Problem is null ? BookWords.Already : null, read.Problem);
        }
    }

    // Says it in place, so the picture isn't redrawn under a book that is being photographed.
    private void Say(string? onSlip, string? wrong)
    {
        (taken, problem) = (onSlip, wrong);
        if (slip is not null)
        {
            slip.Text = onSlip ?? "";
            slip.Visibility = onSlip is null ? ViewStates.Gone : ViewStates.Visible;
        }
        if (line is not null && IsOpen)
        {
            line.Text = Line();
        }
        if (progress is not null && step == Step.Taking && Book is { } book)
        {
            progress.Text = BookWords.Progress(book);
        }
    }

    // ---- What the book is ----

    private async void AskAboutIt()
    {
        if (Book is not { } book || asking)
        {
            return;
        }

        asking = true;
        changed();
        try
        {
            var jpegs = new List<byte[]>();
            foreach (var file in new[] { BookStore.Cover(book.Id), BookStore.TitlePage(book.Id) }.Where(File.Exists))
            {
                jpegs.Add(await File.ReadAllBytesAsync(file));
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

    public void OnShown(bool now)
    {
        showing = now;
        if (!now)
        {
            LetGo();
        }
        else if (IsOpen && preview is not null && step is Step.Cover or Step.TitlePage or Step.Taking)
        {
            host.Camera.BindBook(preview, Looked);
        }
    }

    /// <summary>Photos Android cut short are read as Plate comes back.</summary>
    public void Resume()
    {
        foreach (var book in store.Books.Where(book => BookReading.Waiting(book.Id)))
        {
            _ = BookReading.RunAsync(book.Id);
        }
        // So is a book on its way to being made, or to Drive.
        foreach (var book in store.Books.Where(book => store.Making(book.Id) is { Going: true } or { Made: true }))
        {
            _ = BookMakingJob.RunAsync(book.Id, host.Account, asItIs: false);
        }
    }

    private void LetGo()
    {
        preview = null;
        outline = null;
        host.Camera.Release();
    }

    // ---- Small pieces ----

    private ImageView Picture(string file, int heightDp)
    {
        var picture = new ImageView(host) { Background = PaperUi.Outline(host, PaperTheme.PaperShade, PaperTheme.Ink, 0) };
        picture.ImportantForAccessibility = ImportantForAccessibility.No;
        using var bounds = new Android.Graphics.BitmapFactory.Options { InSampleSize = 3 };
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
