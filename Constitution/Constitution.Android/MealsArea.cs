using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Constitution.Domain.Diagnostics;
using Constitution.Domain.Groceries;
using Constitution.Domain.Meals.Screens;
using Constitution.Domain.Notices;
using Constitution.Domain.Recipes;
using Constitution.Domain.Recipes.Links;
using Constitution.Domain.Recipes.Screens;
using Constitution.Domain.Today;
using Constitution.MealsTab;
using Constitution.Services;
using Constitution.Settings;
using Constitution.WorkoutsTab;
using Constitution.WeeklyMeals;
using Constitution.Domain.Meals;
using Storyworthtelling.Materials;
using MealPantryRead = Constitution.Domain.Meals.Pipeline.MealPantryRead;

namespace Constitution;

/// <summary>
/// The Meals tab (book pp.13-14): the on-page switcher between This week, the Recipe box and Staples (D184). The area owns what the box
/// shows: the cards as the source last read them, the search, the card out of its pile, what each card's Cook this soon says,
/// and a cuisine move waiting out its undo window. Every decision is in <see cref="RecipeBoxScreenModel"/>,
/// <see cref="PileLayout"/>, <see cref="CardSelection"/>, <see cref="CardPickModel"/>, <see cref="CookSoon"/>,
/// <see cref="CuisineChoices"/> and <see cref="CuisineMoveUndo"/>; this reads, hands them over, and paints.
///
/// <para>Where there is no household file, <see cref="Source"/> answers so and the box says it in a sentence, with nothing
/// invented. The cards are read off the UI thread and the page says so in a sentence while it waits.</para>
///
/// <para>Scanning a recipe card (book p.14, D176): the pinned bar's Scan a recipe card opens the camera (Plate's on the owner's phone,
/// the system's on the partner's) through <see cref="CameraCaptureLauncher"/>, one photo per page with Add a page between. Each page is
/// shrunk and re-encoded into memory and its file deleted at once; Read the recipe sends the pages, in order, to
/// <see cref="IRecipePhotoReader"/> (Claude), whose title, ingredients and steps fill the same three editable boxes typing uses
/// (<see cref="TypedEntry.Fill"/>). Backstory, tips and page numbers are left out by the read. Keep the card goes to
/// <see cref="Keeper"/>, the only way a card is kept; Let go waits out the dog-ear's undo window. No photograph is kept.</para>
///
/// <para>Moving a card's cuisine happens on the page at once and folds the shell's one dog-ear (the shared notice board) for
/// the undo window; a turn of the fold applies the move's inverse. Cook this soon is the card changing to "Planned for next
/// week": no toast. This week reads the approved week through <see cref="WeekSource"/> and says so plainly when there is none.</para>
/// </summary>
public sealed class MealsArea : ConstitutionAreaBase, IUndoableArea
{
    private readonly Handler handler = new(Looper.MainLooper!);
    private readonly CuisineMoveUndo undo = new();
    private readonly TypedEntryUndo typedUndo = new();
    private readonly TypedEntry typed = new();
    private readonly Dictionary<RecipeId, CookSoonState> cooks = [];

    private IRecipeBoxSource source = new NoRecipeBoxSource();
    private IRecipeKeeper keeper = new NoRecipeKeeper();
    private IRecipePhotoReader photoReader;
    private CameraCaptureLauncher? capture;
    private RecipePhotoLoop? photoLoop;
    private bool reading;
    private bool keeping;
    private bool cameraBusy;
    private bool typing;
    private bool signingIn;
    private Android.Webkit.WebView? signInWeb;
    private string? linkAddress;
    private InstallRole role = InstallRole.Unknown;
    private RecipePickerModel? picker;
    private RecipeBoxRead? read;
    private IMealWeekSource weekSource = new NoMealWeekSource();
    private MealWeekScreenRead? weekRead;
    private MealsView view = MealsView.ThisWeek;
    private string query = string.Empty;
    private CardSelection selection = CardSelection.None;
    private RecipeBoxPage? boxPage;
    private CuisineCardView? cuisineCard;
    private string? notice;
    private int loadNumber;
    private AteSomethingElseFlow? ate;
    private KeepShareRun? share;
    private bool sharing;
    private bool shareWhenReady;
    private readonly StapleUndo stapleUndo = new();
    private IStapleBook? staples;
    private MealPantryRead? pantryRead;
    private int staplesScroll;
    private int stapleEdits;
    private Task stapleWork = Task.CompletedTask;
    private IReadOnlyList<string> clearedByTheList = [];

    public MealsArea(Activity host)
        : base(host, "meals", TabGlyphs.Bowl)
    {
        photoReader = RecipeReaderServices.ReaderOf(host);
    }

    /// <summary>The "I ate something else" flow the bar opens on This week and whose lines sit on its cards; shared with Today.</summary>
    public AteSomethingElseFlow? Ate
    {
        get => ate;
        set
        {
            ate = value;
            if (value is not null)
            {
                value.Changed += RaiseChanged;
            }
        }
    }

    /// <summary>Builds the grocery list Share the list hands to Keep (D112); null leaves the button disabled. Set by whoever wires the household file.</summary>
    public KeepShareRun? Share
    {
        get => share;
        set => share = value;
    }

    /// <summary>Where the staples are kept (D184); set by whoever wires the household file.</summary>
    public IStapleBook? Staples
    {
        get => staples;
        set => staples = value;
    }

    /// <summary>Where the cards come from and where a change goes; set by whoever wires the household file.</summary>
    public IRecipeBoxSource Source
    {
        get => source;
        set => source = value;
    }

    /// <summary>Where a checked scan is kept; set by whoever wires the household file. Until then it says there is no file.</summary>
    public IRecipeKeeper Keeper
    {
        get => keeper;
        set => keeper = value;
    }

    /// <summary>
    /// Whose phone this is, which decides the scan row (Plate on the owner's, the camera on the partner's). Set by whoever reads the
    /// household file; until it is known the owner's row is offered, and Plate answers or says it is absent.
    /// </summary>
    public InstallRole Role
    {
        get => role;
        set
        {
            role = value;
            picker = null;
        }
    }

    /// <summary>Reads a recipe off its page photographs (D176); Claude over the shared key unless a test or wiring says otherwise.</summary>
    public IRecipePhotoReader PhotoReader
    {
        get => photoReader;
        set => photoReader = value;
    }

    /// <summary>Where the approved week comes from; set by whoever wires the weekly meal run's saved week.</summary>
    public IMealWeekSource WeekSource
    {
        get => weekSource;
        set => weekSource = value;
    }

    /// <summary>
    /// Raised by the pinned bar's button with the action's words. Scan a recipe card is carried out here as well; Add a recipe
    /// (the picker, C-6.5.4) listens, and until it does that button is drawn disabled.
    /// </summary>
    public event Action<string>? PrimaryActionRequested;

    // The partner's camera row is live where the phone has a camera (D105); the paste row reads an NYT Cooking link by code (D181).
    private RecipePickerModel Picker() => picker ??= RecipePickerModel.For(role, cameraCanRead: HasCamera(), pasteAllowed: true);

    private bool HasCamera() => Host.PackageManager?.HasSystemFeature(PackageManager.FeatureCameraAny) == true;

    // On Staples the count of what is ticked stands beside whatever was last said ("The list went to Keep. Nothing to buy yet.").
    public override string? Subtitle => view == MealsView.Staples && !typing && !signingIn && HeldStaples() is { } pantry
        ? string.Join(' ', new[] { notice, StaplesModel.Build(pantry).Line }.Where(part => !string.IsNullOrEmpty(part)))
        : notice;

    protected override string LoadingSentence => "Reading the recipe box.";

    // ---- the page ----

    protected override View BuildPage()
    {
        boxPage = null;
        if (signingIn && signInWeb is not null)
        {
            return new NytSignInPage(Host, signInWeb);
        }

        if (typing)
        {
            return new PickerTypedPage(Host, typed);
        }

        View body;
        if (view == MealsView.ThisWeek)
        {
            body = ThisWeekBody();
        }
        else if (view == MealsView.Staples)
        {
            body = StaplesBody();
        }
        else
        {
            body = read switch
            {
                RecipeBoxRead.Ready ready => BoxBody(ready.Snapshot),
                RecipeBoxRead.NoHouseholdFile none => PageFurniture.Sentence(Host, none.Sentence),
                RecipeBoxRead.Unavailable unavailable => PageFurniture.Sentence(Host, unavailable.Reason),
                _ => PageFurniture.StatusSentence(Host, LoadingSentence),
            };
        }

        return new MealsPage(Host, Tab.Hue, view, OnSwitch, body);
    }

    private View ThisWeekBody()
    {
        if (weekRead is null)
        {
            return PageFurniture.StatusSentence(Host, LoadingSentence);
        }

        var model = MealsWeekModel.Build(weekRead, DateOnly.FromDateTime(DateTime.Now));
        return model.State == WeekState.Planned ? new ThisWeekPage(Host, model, AteCards.Lines(Ate, DateOnly.FromDateTime(DateTime.Now)), AteCards.Status(Ate, DateOnly.FromDateTime(DateTime.Now))) : PageFurniture.Sentence(Host, model.Status);
    }

    private View BoxBody(RecipeBoxSnapshot snapshot)
    {
        var page = new RecipeBoxPage(Host, ScreenFor(snapshot), query, OnQuery, OnTap, OnHold, OnCook, OnPutBack);
        boxPage = page;
        return page;
    }

    private BoxScreen ScreenFor(RecipeBoxSnapshot snapshot)
    {
        var cards = undo.Show(snapshot.Cards);
        var planned = PlannedNow(snapshot);
        var model = RecipeBoxScreenModel.Build(cards, query, planned);
        CardFace? face = null;
        if (selection.Picked is { } picked && cards.FirstOrDefault(card => card.Id == picked) is { } card)
        {
            face = CardPickModel.Face(card, snapshot.HistoryOf(picked), cooks.TryGetValue(picked, out var state) ? state : CookSoon.StateOf(picked, planned), DateOnly.FromDateTime(DateTime.Now));
        }

        return new BoxScreen(model, face, face is null ? null : selection.Picked, planned);
    }

    private HashSet<RecipeId> PlannedNow(RecipeBoxSnapshot snapshot)
    {
        var planned = new HashSet<RecipeId>(snapshot.PlannedNextWeek);
        foreach (var (card, state) in cooks)
        {
            if (state == CookSoonState.Planned)
            {
                planned.Add(card);
            }
        }

        return planned;
    }

    public override View? BuildBottomBar()
    {
        if (signingIn)
        {
            var notNow = PaperUi.SecondaryButton(Host, RecipePasteText.NotNowAction, EndSignIn);
            var done = PaperUi.PrimaryButton(Host, RecipePasteText.SignedInAction, SignedIn);
            return PaperUi.BottomBar(Host, notNow, done);
        }

        if (typing)
        {
            var letGo = PaperUi.SecondaryButton(Host, TypedEntry.LetGoAction, LetGoOfTyping);
            letGo.Enabled = !keeping;
            var keep = PaperUi.PrimaryButton(Host, TypedEntry.KeepAction, KeepTyped);
            keep.Enabled = !keeping;
            return PaperUi.BottomBar(Host, letGo, keep);
        }

        if (photoLoop is not null)
        {
            // One photo per page: Add a page opens the camera again, Read the recipe sends the pages to be read.
            var addPage = PaperUi.SecondaryButton(Host, photoLoop.AddPageAction, OpenCamera);
            addPage.Enabled = !cameraBusy && !reading && photoLoop.CanAddPage;
            var done = PaperUi.PrimaryButton(Host, photoLoop.DoneAction, FinishCamera);
            done.Enabled = photoLoop.CanFinish && !cameraBusy && !reading;
            return PaperUi.BottomBar(Host, addPage, done);
        }

        if (view == MealsView.ThisWeek)
        {
            return ThisWeekBar();
        }

        if (view == MealsView.Staples)
        {
            var add = PaperUi.PrimaryButton(Host, StapleWords.AddTitle, AddStaples);
            add.Enabled = HeldStaples() is not null;
            return PaperUi.BottomBar(Host, add);
        }

        if (view != MealsView.RecipeBox || read is not RecipeBoxRead.Ready ready)
        {
            return null;
        }

        var action = RecipeBoxScreenModel.Build(ready.Snapshot.Cards, null).PrimaryAction;
        var button = PaperUi.PrimaryButton(Host, action, () => OnPrimary(action));
        button.Enabled = action != RecipeBoxText.ScanAction || !cameraBusy;
        if (action == RecipeBoxText.ScanAction)
        {
            // Short of ten the scan is the page's one invitation; typing is still always there beside it.
            var typeIt = PaperUi.SecondaryButton(Host, RecipePickerText.TypeInTitle, OpenTyping);
            return PaperUi.BottomBar(Host, typeIt, button);
        }

        var bar = PaperUi.BottomBar(Host, button);
        return Picker().IsOpen ? new PickerSheet(Host, Picker().Rows, OnPick, bar) : bar;
    }

    // "I ate something else" stays in the bar on this view (book p.13) and opens the same camera flow as Today's (book p.15).
    private View? ThisWeekBar()
    {
        if (weekRead is not MealWeekScreenRead.Ready)
        {
            return null;
        }

        var flow = Ate;
        var button = PaperUi.SecondaryButton(Host, MealsWeekModel.ActionLabel, () => flow?.Start());
        button.Enabled = flow is { CanStart: true };
        var shareButton = PaperUi.PrimaryButton(Host, KeepShareRun.ActionLabel, ShareList);
        shareButton.Enabled = share is not null && read is RecipeBoxRead.Ready && !sharing && PlannedWeek() is not null;
        return PaperUi.BottomBar(Host, button, shareButton);
    }

    // Share the list (D112): the reads and the build run off the UI thread, the one intent starts on it, and the answer is the page's inline line, never a toast.
    private void ShareList()
    {
        if (share is not { } run || sharing || read is not RecipeBoxRead.Ready box)
        {
            return;
        }

        // Nothing starts until the plan exists: a week the planner stopped has no list to send.
        if (weekRead is not MealWeekScreenRead.Ready week || PlannedWeek() is null)
        {
            notice = NoWeekToShopFor;
            RaiseChanged();
            return;
        }

        sharing = true;
        notice = null;
        RaiseChanged();
        var kept = week.Snapshot.Week;
        var cards = box.Snapshot.Cards;
        _ = Task.Run(() =>
        {
            KeepSharePrepared prepared;
            try
            {
                prepared = run.Prepare(kept, cards);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // The type only, never the message; the failure rides in the report with its stack.
                prepared = new KeepSharePrepared.Settled(new KeepShareReport(
                    KeepShareOutcome.ListNotBuilt, "The list couldn’t be built just now (" + e.GetType().Name + "), so it wasn’t sent.") { Failure = e });
            }

            Host.RunOnUiThread(() => ShareDone(prepared, week, kept.WeekStart));
        });
    }

    private void ShareDone(KeepSharePrepared prepared, MealWeekScreenRead week, DateOnly weekStart)
    {
        sharing = false;
        var report = prepared switch
        {
            KeepSharePrepared.Ready ready => KeepShareRun.Finish(ready, KeepIntentSender.Start(Host, ready.Decision)),
            KeepSharePrepared.Settled settled => settled.Report,
            _ => throw new InvalidOperationException("The list came back as neither ready nor settled."),
        };
        notice = report.Sentence;
        if (report.Outcome == KeepShareOutcome.Sent)
        {
            // The list went: the hand-off for this week is taken away and not offered again (a small local write, off the UI thread).
            _ = Task.Run(() => KeepHandoffNotice.Sent(Host, week, weekStart));
            if (prepared is KeepSharePrepared.Ready { Restocked: { Count: > 0 } restocked })
            {
                // What was ticked is on its way to being bought. The undo waits for the person to come back from Keep.
                clearedByTheList = restocked;
                EditStaples(book => book.Need(restocked, false), pantry => Ticked(pantry, restocked, false));
            }
        }

        RaiseChanged();
    }

    private const string NoWeekToShopFor = "There’s no planned week to shop for yet, so no list was sent.";

    private MealWeek? PlannedWeek() =>
        weekRead is MealWeekScreenRead.Ready { Snapshot.Week: { IsPlanned: true } week } ? week : null;

    private void OnSwitch(MealsView chosen)
    {
        view = chosen;
        selection = CardSelection.None;
        Picker().Close();
        RaiseChanged();
    }

    // ---- reading ----

    public override void Resume()
    {
        Ate?.LoadOnce();
        ExpireMove();
        if (clearedByTheList.Count > 0)
        {
            var cleared = clearedByTheList;
            clearedByTheList = [];
            ConnectionNoticeBoard.With(board =>
            {
                stapleUndo.Cleared(board, cleared, DateTimeOffset.UtcNow);
                return true;
            });
        }

        if (read is null)
        {
            Loading = true;
        }

        Load();
        ScheduleExpiry();
    }

    public override void Pause()
    {
        handler.RemoveCallbacksAndMessages(null);
        cuisineCard?.Dismiss();
    }

    /// <summary>Reads the box again, as when the household file has just changed under it (a pass brought records home, the role became known).</summary>
    public void Reload() => Load();

    private void Load()
    {
        var number = Interlocked.Increment(ref loadNumber);
        var current = source;
        var currentWeek = weekSource;
        var currentStaples = staples;
        _ = Task.Run(() =>
        {
            var week = ReadWeek(currentWeek);

            // Whether this week's list is waiting for Keep (D90): stated wherever the week is read, so the dog-ear says it without a pass.
            KeepHandoffNotice.Refresh(Host, week);
            RecipeBoxRead result;
            try
            {
                result = current.Read();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // The type only, never the message: the page keeps what it had, or says the box cannot be read.
                result = read ?? new RecipeBoxRead.Unavailable("The recipe box couldn’t be read just now (" + e.GetType().Name + ").");
            }

            var pantry = currentStaples is null ? null : ReadPantry(currentStaples);
            Host.RunOnUiThread(() => Adopt(result, week, pantry, number));
        });
    }

    private MealWeekScreenRead ReadWeek(IMealWeekSource current)
    {
        try
        {
            return current.Read(DateTimeOffset.Now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // The type only, never the message: the page keeps the week it had, or says it cannot be read.
            return weekRead ?? new MealWeekScreenRead.Unavailable("The week couldn’t be read just now (" + e.GetType().Name + ").");
        }
    }

    private void Adopt(RecipeBoxRead result, MealWeekScreenRead week, MealPantryRead? pantry, int number)
    {
        if (number != Volatile.Read(ref loadNumber))
        {
            return;
        }

        read = result;
        weekRead = week;
        if (stapleEdits == 0)
        {
            // With a change still being kept, the page already shows it and this read may not have it yet.
            pantryRead = pantry;
        }

        Loading = false;
        RaiseChanged();
        if (shareWhenReady)
        {
            shareWhenReady = false;
            ShareList();
        }
    }

    /// <summary>
    /// The Waiting page's Send to Keep (D90): turns to This week and shares the list as soon as the week and the box have been read, the same share
    /// Share the list makes. With no planned week to shop for, the page says so.
    /// </summary>
    public void ShareWhenReady()
    {
        view = MealsView.ThisWeek;
        if (Loading || read is null || weekRead is null)
        {
            shareWhenReady = true;
        }
        else
        {
            ShareList();
        }

        RaiseChanged();
    }

    /// <summary>The Waiting page's Scan a card: turns to the recipe box, where the scan starts.</summary>
    public void ShowBox()
    {
        view = MealsView.RecipeBox;
        selection = CardSelection.None;
        RaiseChanged();
    }

    // ---- search, picking, putting back ----

    private void OnQuery(string text)
    {
        query = text;
        if (read is RecipeBoxRead.Ready ready)
        {
            boxPage?.Show(ScreenFor(ready.Snapshot));
        }
    }

    private void OnTap(Recipe card)
    {
        selection = selection.Tap(card.Id);
        Redraw();
    }

    private void OnPutBack()
    {
        selection = selection.PutBack();
        Redraw();
    }

    private void Redraw()
    {
        if (read is RecipeBoxRead.Ready ready && boxPage is not null)
        {
            boxPage.Show(ScreenFor(ready.Snapshot));
        }
        else
        {
            RaiseChanged();
        }
    }

    // ---- Cook this soon ----

    private void OnCook()
    {
        if (selection.Picked is not { } picked || read is not RecipeBoxRead.Ready ready)
        {
            return;
        }

        var current = cooks.TryGetValue(picked, out var state) ? state : CookSoon.StateOf(picked, PlannedNow(ready.Snapshot));
        var current2 = source;
        var cooking = TapWatch.Action(ConstitutionKeyActions.CookSoon, KeyActs.Local);
        _ = Task.Run(() =>
        {
            CookSoonState settled;
            string? sentence = null;
            try
            {
                settled = CookSoon.Press(current2, picked, current);
                cooking.Succeeded();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                settled = current;
                sentence = CookSoon.NotKeptWords + " (" + e.GetType().Name + ")";
                cooking.Failed(e.GetType().Name);
            }

            Host.RunOnUiThread(() => CookDone(picked, settled, sentence));
        });
    }

    private void CookDone(RecipeId card, CookSoonState settled, string? sentence)
    {
        cooks[card] = settled;
        notice = sentence;
        // The card now reads "Planned for next week" in place. Nothing else says so.
        Redraw();
        if (sentence is not null)
        {
            RaiseChanged();
        }
    }

    // ---- scanning a recipe card ----

    private void OnPrimary(string action)
    {
        if (action == RecipeBoxText.ScanAction)
        {
            StartScan();
        }
        else
        {
            Picker().Toggle();
            RaiseChanged();
        }

        PrimaryActionRequested?.Invoke(action);
    }

    // A row of the picker was tapped. A row that cannot be used leaves the picker open and says why in the header.
    private void OnPick(PickerSource source)
    {
        var choice = Picker().Choose(source);
        Begin(choice);
    }

    private void Begin(PickerChoice choice)
    {
        switch (choice.Started)
        {
            case PickerSource.Plate:
            case PickerSource.Camera:
                // Both phones photograph the pages; the owner's in Plate, the partner's in its own camera (D176).
                StartCamera();
                break;
            case PickerSource.Paste:
                PasteLink();
                break;
            case PickerSource.TypeIn:
                OpenTyping();
                break;
            default:
                // Nothing started: the row's own sentence says why, and a row that is not there says nothing.
                notice = choice.Sentence;
                RaiseChanged();
                break;
        }
    }

    // ---- reading a recipe from a link (D181) ----

    // The link is the one on the clipboard, which the Cooking app's Share button or a long press on the address puts there. The page is
    // read once, now, off the UI thread; the recipe is parsed by code and fills the same three boxes a scan does.
    private void PasteLink()
    {
        if (reading)
        {
            return;
        }

        var clip = (Host.GetSystemService(Context.ClipboardService) as ClipboardManager)?.PrimaryClip;
        var text = clip is { ItemCount: > 0 } ? clip.GetItemAt(0)?.CoerceToText(Host) : null;
        var link = RecipeLink.Read(text);
        if (link.Address is null)
        {
            HeadLog.Info("RecipeLink", clip is null ? "Paste: the clipboard was empty or unreadable" : "Paste: the clipboard held no recipe link");
            notice = RecipePasteText.CopyFirstSentence;
            RaiseChanged();
            return;
        }

        HeadLog.Info("RecipeLink", "Paste: a recipe link was on the clipboard");
        ReadLink(link.Address);
    }

    private void ReadLink(string address)
    {
        linkAddress = address;
        reading = true;
        notice = RecipePasteText.ReadingSentence;
        RaiseChanged();
        var fetcher = new RecipePageFetcher(Host);
        _ = Task.Run(async () =>
        {
            string? html = null;
            Exception? failure = null;
            try
            {
                html = await fetcher.FetchAsync(address).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
            {
                HeadLog.Warn("RecipeLink", "Read: failed with " + e.GetType().Name);
                failure = e;
            }
            finally
            {
                Host.RunOnUiThread(() => PageRead(html, failure));
            }
        });
    }

    private void PageRead(string? html, Exception? failure)
    {
        reading = false;
        if (html is null)
        {
            notice = RecipePasteText.NotReadPrefix + PlainError.Describe(failure ?? new HttpRequestException(), "NYT Cooking");
            RaiseChanged();
            return;
        }

        var page = RecipePageReader.Read(html);
        HeadLog.Info("RecipeLink", "Parse: " + (page.Payload is { } read
            ? $"a recipe, {read.Ingredients.Count} ingredients, {read.Steps.Count} steps"
            : page.Sentence == RecipePageReader.NotSignedInSentence ? "signed out"
            : page.Sentence == RecipePageReader.NoRecipeSentence ? "no recipe data on the page"
            : page.Sentence == RecipePageReader.TooLongSentence ? "recipe too long" : "not read"));
        if (page.Payload is { } payload)
        {
            typed.FillFromPage(payload);
            typing = true;
            notice = null;
            linkAddress = null;
        }
        else if (page.Sentence == RecipePageReader.NotSignedInSentence)
        {
            // Signed out: NYT's own sign-in opens here, and the same link is read again once it is done.
            signInWeb = NytSignInPage.Open(Host);
            signingIn = true;
            notice = page.Sentence;
        }
        else
        {
            notice = page.Sentence;
        }

        RaiseChanged();
    }

    private void SignedIn()
    {
        if (!NytSignInPage.IsSignedIn())
        {
            notice = RecipePasteText.NotYetSentence;
            RaiseChanged();
            return;
        }

        var address = linkAddress;
        EndSignIn();
        if (address is not null)
        {
            ReadLink(address);
        }
    }

    /// <summary>The shell is going: a half-finished sign-in's web view is let go with it.</summary>
    public void Release()
    {
        signInWeb?.Destroy();
        signInWeb = null;
    }

    private void EndSignIn()
    {
        signingIn = false;
        signInWeb?.Destroy();
        signInWeb = null;
        notice = null;
        RaiseChanged();
    }

    // ---- photographing the pages (C-6.5.2, D105, D176) ----

    // The scan row was tapped. The permission is asked for here, at the tap, after a sentence that says why; a phone without a
    // camera is told so. Nothing is asked at install or at launch.
    private void StartCamera()
    {
        if (cameraBusy)
        {
            return;
        }

        switch (CameraAccess.Decide(HasCamera(), CameraAllowed()))
        {
            case CameraStep.NoCamera:
                notice = CameraAccess.NoCameraSentence;
                RaiseChanged();
                break;
            case CameraStep.AskFirst:
                notice = CameraAccess.AskingSentence;
                RaiseChanged();
                AskForCamera(CameraCaptureLauncher.PermissionRequestCode);
                break;
            default:
                OpenCamera();
                break;
        }
    }

    /// <summary>
    /// Whether the camera is allowed right now. The one place the camera permission is checked, so "I ate something else" asks through
    /// here too (D105 keeps the permission to one asking place) rather than naming it again.
    /// </summary>
    public bool CameraAllowed() => Host.CheckSelfPermission(Android.Manifest.Permission.Camera) == Permission.Granted;

    /// <summary>The one place the camera permission is requested; the answer comes back to the shell under <paramref name="requestCode"/>.</summary>
    public void AskForCamera(int requestCode) => Host.RequestPermissions([Android.Manifest.Permission.Camera], requestCode);

    /// <summary>The camera permission's answer, handed over by the shell. A denial is said plainly and typing stays in the picker.</summary>
    public void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        if (requestCode != CameraCaptureLauncher.PermissionRequestCode)
        {
            return;
        }

        if (grantResults.Length > 0 && grantResults[0] == Permission.Granted)
        {
            notice = null;
            OpenCamera();
            return;
        }

        notice = CameraAccess.DeniedSentence;
        photoLoop = null;
        RecordCamera(CameraEvent.PermissionDenied, null);
        RaiseChanged();
    }

    // One photo per page: opens the camera for the next page (Plate's on the owner's phone). Pages already taken are kept if the
    // camera cannot open.
    private void OpenCamera()
    {
        if (cameraBusy || reading)
        {
            return;
        }

        photoLoop ??= new RecipePhotoLoop();
        capture = new CameraCaptureLauncher(Host, CameraCaptureLauncher.RequestCode, role == InstallRole.Partner ? null : PlateCamera.Package);
        var opening = TapWatch.Action(ConstitutionKeyActions.ScanRecipe, TimeSpan.FromSeconds(15));
        if (capture.Start() is { } sentence)
        {
            opening.Failed(sentence);
            notice = sentence;
            if (!photoLoop.CanFinish)
            {
                photoLoop = null;
            }

            RaiseChanged();
            return;
        }

        opening.Succeeded();
        notice = null;
        cameraBusy = true;
    }

    // The camera has answered. A backed-out capture leaves the pages taken so far as they were and the photograph deleted.
    private void OnCameraResult(Result resultCode)
    {
        // An app the phone ended while the camera was open has lost its loop; the page just taken still counts as the first.
        photoLoop ??= new RecipePhotoLoop();
        capture ??= new CameraCaptureLauncher(Host);
        if (resultCode != Result.Ok)
        {
            capture.Discard();
            cameraBusy = false;
            notice = photoLoop.CanFinish ? photoLoop.Status : RecipeScanText.CancelledSentence;
            if (!photoLoop.CanFinish)
            {
                photoLoop = null;
            }

            RaiseChanged();
            return;
        }

        cameraBusy = true;
        notice = null;
        RaiseChanged();
        TakePhoto(capture.PhotoPath);
    }

    // The photograph is shrunk into the pieces Claude reads in full (turned upright first) and re-encoded into memory off the UI thread, and its file deleted whatever that came to.
    private void TakePhoto(string photo)
    {
        _ = Task.Run(() =>
        {
            RecipePage? page = null;
            Exception? failure = null;
            try
            {
                page = RecipePageScaler.Read(photo) ?? new RecipePage([]);
            }
            catch (Exception e) when (e is IOException or ArgumentException or Java.Lang.Exception)
            {
                // The type only is recorded and the sentence is fixed.
                failure = e;
            }
            finally
            {
                var gone = CameraCaptureLauncher.Delete(photo);
                RecordCamera(gone ? CameraEvent.PhotoDeleted : CameraEvent.PhotoKept, null);
                Host.RunOnUiThread(() => PhotoTaken(page, failure));
            }
        });
    }

    private void PhotoTaken(RecipePage? page, Exception? failure)
    {
        cameraBusy = false;
        photoLoop ??= new RecipePhotoLoop();
        if (page is null)
        {
            RecordCamera(CameraEvent.ReadFailed, failure);
            notice = RecipePhotoLoop.EmptyPhotoSentence;
        }
        else
        {
            var added = photoLoop.AddPage(page);
            RecordCamera(added ? CameraEvent.PageRead : CameraEvent.NothingRead, null);
            notice = photoLoop.Status;
        }

        if (!photoLoop.CanFinish)
        {
            photoLoop = null;
        }

        RaiseChanged();
    }

    // Read the recipe: the pages go to the reader, in order, off the UI thread; what comes back fills the three boxes to be edited.
    private void FinishCamera()
    {
        if (photoLoop is null || !photoLoop.CanFinish || cameraBusy || reading)
        {
            return;
        }

        var pages = photoLoop.Take();
        var reader = photoReader;
        reading = true;
        notice = RecipePhotoText.ReadingSentence(pages.Count);
        RaiseChanged();
        _ = Task.Run(async () =>
        {
            RecipePhotoRead? answer = null;
            Exception? failure = null;
            try
            {
                answer = await reader.ReadAsync(pages, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException)
            {
                failure = e;
            }
            finally
            {
                Host.RunOnUiThread(() => PagesRead(answer, failure));
            }
        });
    }

    private void PagesRead(RecipePhotoRead? answer, Exception? failure)
    {
        reading = false;
        photoLoop = null;
        switch (answer)
        {
            case RecipePhotoRead.Read read:
                RecordCamera(CameraEvent.RecipeRead, null);
                typed.Fill(read.Payload);
                typing = true;
                notice = null;
                break;
            case RecipePhotoRead.Unavailable unavailable:
                notice = unavailable.Sentence;
                break;
            case RecipePhotoRead.Unreadable unreadable:
                RecordCamera(CameraEvent.NothingRead, null);
                notice = unreadable.Sentence;
                break;
            default:
                RecordCamera(CameraEvent.ReadFailed, failure);
                notice = failure is null
                    ? RecipePhotoText.UnreadableSentence
                    : RecipeScanText.NotReadPrefix + PlainError.Describe(failure, "Claude");
                break;
        }

        RaiseChanged();
    }

    // The camera trail: the step and, for a failure, the exception's type. Never a word of the card and never a path.
    private void RecordCamera(CameraEvent step, Exception? failure) =>
        new ConstitutionVaultLog(Host.ApplicationContext ?? Host).Outcome(RecipeCameraTrail.LogPhrase(step, failure));

    // Scan a recipe card from the bar: this install's scan row, chosen without opening the picker.
    private void StartScan()
    {
        if (cameraBusy || reading)
        {
            return;
        }

        Begin(Picker().ScanChoice());
    }

    /// <summary>The camera's answer, handed over by the shell. A back-out is a sentence; a page taken is added to the loop.</summary>
    public void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == CameraCaptureLauncher.RequestCode)
        {
            OnCameraResult(resultCode);
        }
    }

    // ---- typing a card in ----

    private void OpenTyping()
    {
        notice = null;
        typing = true;
        RaiseChanged();
    }

    // Let go: the fields empty at once and the dog-ear holds the words for its window; a fold turned brings them back.
    private void LetGoOfTyping()
    {
        ConnectionNoticeBoard.With(board =>
        {
            typedUndo.Begin(board, typed, DateTimeOffset.UtcNow);
            return true;
        });
        typing = false;
        notice = null;
        RaiseChanged();
        ScheduleExpiry();
    }

    // Keep the card: the three boxes, as the owner left them, become a card and go through the keeper off the UI thread. Only a
    // kept card leaves the page; anything that stops it is said in the status line and the words stay to be fixed.
    private void KeepTyped()
    {
        if (keeping)
        {
            return;
        }

        var read = typed.Read();
        if (read.Payload is not { } payload)
        {
            notice = read.Sentence;
            RaiseChanged();
            return;
        }

        var draft = ScanConfirmModel.From(payload, null, typed.Origin);
        var target = keeper;
        var taken = ExistingIds();
        keeping = true;
        RaiseChanged();
        _ = Task.Run(() =>
        {
            ScanKeepResult result;
            try
            {
                result = draft.Keep(target, taken);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                result = new ScanKeepResult(ScanKeepOutcome.NotKept, null, ScanConfirmModel.NotKeptSentence + " (" + e.GetType().Name + ")");
            }

            Host.RunOnUiThread(() => KeepDone(result));
        });
    }

    private void KeepDone(ScanKeepResult result)
    {
        keeping = false;
        if (result.Outcome is ScanKeepOutcome.Kept or ScanKeepOutcome.AlreadyKept)
        {
            // The card is in the box now; the page goes back to the box and reads it again, so the card shows in its pile.
            typing = false;
            typed.Clear();
            notice = null;
            view = MealsView.RecipeBox;
            Load();
            return;
        }

        notice = result.Sentence;
        RaiseChanged();
    }

    private HashSet<RecipeId> ExistingIds() =>
        read is RecipeBoxRead.Ready ready ? ready.Snapshot.Cards.Select(card => card.Id).ToHashSet() : [];

    // ---- staples (D184) ----

    private Pantry? HeldStaples() => pantryRead switch
    {
        MealPantryRead.Ready ready => ready.Pantry,
        MealPantryRead.NoneYet => Pantry.Empty,
        _ => null,
    };

    private MealPantryRead ReadPantry(IStapleBook book)
    {
        try
        {
            return book.Read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return pantryRead ?? new MealPantryRead.Unreadable("The staples couldn’t be read just now (" + e.GetType().Name + ").");
        }
    }

    private View StaplesBody()
    {
        if (HeldStaples() is not { } pantry)
        {
            return pantryRead is MealPantryRead.Unreadable damaged ? PageFurniture.Sentence(Host, damaged.Reason) : PageFurniture.StatusSentence(Host, LoadingSentence);
        }

        return new StaplesPage(Host, StaplesModel.Build(pantry), Tab.Hue, staplesScroll, top => staplesScroll = top, TickStaple, HoldStaple);
    }

    private void TickStaple(StapleRow row)
    {
        var needed = !row.Needed;
        notice = null;
        EditStaples(book => book.Need([row.Item.Name], needed), pantry => Ticked(pantry, [row.Item.Name], needed));
    }

    private void AddStaples()
    {
        if (HeldStaples() is not { } pantry)
        {
            return;
        }

        var cards = read is RecipeBoxRead.Ready ready ? ready.Snapshot.Cards : [];
        StapleAddCard.Show(Host, StapleSuggestions.From(cards, pantry), names =>
        {
            notice = null;
            EditStaples(book => book.Add(names), current => names.Aggregate(current, (held, name) =>
                held.Find(name) is null ? held.With(new Staple(name, Aisles.Of(name), needMore: false)) : held));
        });
    }

    private void HoldStaple(StapleRow row)
    {
        var frame = StapleAddCard.FrameOf(Host);
        ActionCard.Show(Host, frame, row.Name, null,
            new CardAction(StapleWords.RenameTitle, () => RenameStaple(row)),
            new CardAction(StapleWords.MoveTitle, () => MoveStaple(row), Detail: StapleWords.NowIn(row.Item.Aisle)),
            new CardAction(StapleWords.RemoveTitle, () => RemoveStaple(row), Detail: StapleWords.RemoveDetail));
    }

    private void RenameStaple(StapleRow row) =>
        ActionCard.AskText(Host, StapleAddCard.FrameOf(Host), StapleWords.RenameTitle, null, row.Name, row.Name, StapleWords.RenameAction, typedName =>
        {
            var to = typedName.Trim();
            if (to.Length == 0)
            {
                return StapleWords.NeedsAName;
            }

            var same = IngredientNames.Key(to) == IngredientNames.Key(row.Item.Name);
            if (!same && HeldStaples()?.Find(to) is not null)
            {
                return StapleWords.AlreadyKept;
            }

            notice = null;
            EditStaples(book => book.Rename(row.Item.Name, to), pantry => Without(pantry, row.Item).With(row.Item with { Name = to }));
            return null;
        });

    private void MoveStaple(StapleRow row) =>
        ActionCard.Show(Host, StapleAddCard.FrameOf(Host), StapleWords.MoveTitle, row.Name, Aisles.All
            .Where(aisle => aisle != row.Item.Aisle)
            .Select(aisle => new CardAction(Aisles.Label(aisle), () =>
            {
                notice = null;
                EditStaples(book => book.Move(row.Item.Name, aisle), pantry => pantry.With(row.Item with { Aisle = aisle }));
            }))
            .ToArray());

    private void RemoveStaple(StapleRow row)
    {
        ConnectionNoticeBoard.With(board =>
        {
            stapleUndo.Removed(board, row.Item, DateTimeOffset.UtcNow);
            return true;
        });
        notice = null;
        EditStaples(book => book.Remove(row.Item.Name), pantry => Without(pantry, row.Item));
        ScheduleExpiry();
    }

    private static Pantry Ticked(Pantry pantry, IReadOnlyList<string> names, bool needed) => names.Aggregate(pantry, (held, name) =>
        held.Find(name) is { } staple ? held.With(staple with { NeedMore = needed }) : held);

    private static Pantry Without(Pantry pantry, Staple staple) =>
        Pantry.From(pantry.Items.Where(item => IngredientNames.Key(item.Name) != IngredientNames.Key(staple.Name)));

    // The page changes at once; the change is kept off the UI thread, one at a time in the order made, and the list is read again after the last.
    private void EditStaples(Func<IStapleBook, string?> keep, Func<Pantry, Pantry> show)
    {
        if (staples is not { } book)
        {
            return;
        }

        if (HeldStaples() is { } pantry)
        {
            pantryRead = new MealPantryRead.Ready(show(pantry), 0);
        }

        stapleEdits++;
        RaiseChanged();
        stapleWork = stapleWork.ContinueWith(
            _ =>
            {
                string? sentence;
                try
                {
                    sentence = keep(book);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
                {
                    HeadLog.Quiet("Staples", "A staple change wasn’t kept", e);
                    sentence = StapleWords.NotKept;
                }

                Host.RunOnUiThread(() =>
                {
                    stapleEdits--;
                    notice = sentence ?? notice;
                    if (stapleEdits == 0)
                    {
                        Load();
                    }
                });
            },
            CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    // ---- moving a card's cuisine, with undo ----

    private void OnHold(Recipe card)
    {
        if (read is not RecipeBoxRead.Ready)
        {
            return;
        }

        cuisineCard?.Dismiss();
        cuisineCard = new CuisineCardView(Host, CuisineChoices.For(card), cuisine => BeginMove(card, cuisine), () => cuisineCard = null);
    }

    private void BeginMove(Recipe card, Cuisine cuisine)
    {
        cuisineCard?.Dismiss();
        if (read is not RecipeBoxRead.Ready ready)
        {
            return;
        }

        var shown = undo.Show(ready.Snapshot.Cards);
        var move = new RecipeBox(shown).Move(card, cuisine);
        if (move is null)
        {
            return;
        }

        ConnectionNoticeBoard.With(board =>
        {
            undo.Begin(board, move, DateTimeOffset.UtcNow);
            return true;
        });
        notice = null;
        Redraw();
        KeepMove(move, CuisineMoveUndo.NotKeptSentence);
        ScheduleExpiry();
    }

    /// <summary>The shell turned the fold and the board gave back this act: the card goes back to where it was filed.</summary>
    public void UndoTurned(string actKey)
    {
        if (typedUndo.Reverse(actKey) is { } words)
        {
            // The words that were let go come back into the fields, and the page with them.
            typed.Restore(words);
            typing = true;
            handler.RemoveCallbacksAndMessages(null);
            return;
        }

        if (stapleUndo.Reverse(actKey) is { } reversal)
        {
            handler.RemoveCallbacksAndMessages(null);
            if (reversal.PutBack is { } staple)
            {
                EditStaples(book => book.PutBack(staple), pantry => pantry.With(staple));
            }
            else
            {
                EditStaples(book => book.Need(reversal.TickAgain, true), pantry => Ticked(pantry, reversal.TickAgain, true));
            }

            return;
        }

        if (undo.Reverse(actKey) is { } inverse)
        {
            handler.RemoveCallbacksAndMessages(null);
            KeepMove(inverse, CuisineMoveUndo.NotUndoneSentence);
        }
    }

    // Writes a move (or its inverse) down off the UI thread, then reads the box again so the page shows what is kept.
    private void KeepMove(CuisineMove move, string sentenceIfNotKept)
    {
        var current = source;
        _ = Task.Run(() =>
        {
            string? sentence = null;
            try
            {
                current.Move(move);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                sentence = sentenceIfNotKept + " (" + e.GetType().Name + ")";
            }

            Host.RunOnUiThread(() =>
            {
                notice = sentence;
                Load();
            });
        });
    }

    private void ScheduleExpiry()
    {
        if (undo.Pending is null && typedUndo.Pending is null && stapleUndo.Pending is null)
        {
            return;
        }

        handler.RemoveCallbacksAndMessages(null);
        handler.PostDelayed(() =>
        {
            ExpireMove();
            Redraw();
        }, (long)NoticeBoard.UndoWindow.TotalMilliseconds + 1);
    }

    private void ExpireMove()
    {
        var now = DateTimeOffset.UtcNow;
        undo.Expire(now);
        typedUndo.Expire(now);
        stapleUndo.Expire(now);
    }
}
