using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Infrastructure.Email;
using Codex.Ui;
using Codex.Ui.Voice;

namespace Post;

/// <summary>
/// A letter, written on paper on the desk (Release 2, the owner's approved board 11): To takes several people as
/// chips (an address typed or pasted, or a name from the address book) with "Add someone" under them, Cc reads
/// "Nobody" until someone is copied, the Subject in the Serif, the words on ruled lines, each attachment a Parcel line,
/// and the bar is Attach and Send. It goes by whichever road Post's mail takes (the Gmail API when signed in, else the
/// app password), as one message to everyone on it. A reply rides in with its subject and In-Reply-To. Launched by
/// <see cref="EmailComposeDialog"/>.
/// </summary>
[Activity(
    Label = "Email",
    Exported = false,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class EmailComposeActivity : Activity
{
    public const string ExtraTo = "to";
    public const string ExtraToAll = "toAll";
    public const string ExtraName = "name";
    public const string ExtraSubject = "subject";
    public const string ExtraInReplyTo = "inReplyTo";

    private const int PickAttachment = 1;

    private readonly List<string> attachmentPaths = [];
    private IReadOnlyList<string> to = [];
    private string? inReplyTo;
    private WrapRow? chips;
    private EditText? addSomeone;
    private TextView? addProblem;
    private EditText? subject;
    private EditText? cc;
    private EditText? body;
    private LinearLayout? parcels;
    private TextView? status;
    private Button? sendButton;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        to = Intent?.GetStringArrayExtra(ExtraToAll) is { Length: > 0 } all
            ? all
            : Intent?.GetStringExtra(ExtraTo) is { Length: > 0 } one ? [one] : [];
        inReplyTo = Intent?.GetStringExtra(ExtraInReplyTo);
        var heading = inReplyTo is null ? NewLetter.Heading : NewLetter.ReplyHeading;

        if (Route() == MailTransport.None)
        {
            // Said on the page that was asked for, with the way to fix it (audit W8.2).
            SetContentView(BuildNotSetUp(heading));
            return;
        }

        SetContentView(BuildLayout(heading));
        subject!.Text = Intent?.GetStringExtra(ExtraSubject) ?? "";
        ShowChips();
    }

    private MailTransport Route() => MailRoute.Choose(VoiceGoogleAccount.IsSignedIn, new AccountStore(this).IsConfigured);

    private View BuildNotSetUp(string heading)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        content.AddView(PaperUi.ProblemLine(this,
            "Gmail isn’t set up on this phone yet, so this letter can’t be sent."), Row());

        var framed = BinderFrame.Wrap(
            this, heading, PostShellAreas.All[PostShellAreas.Mailbox].Hue, content,
            PostShellAreas.All, PostShellAreas.Mailbox, SwitchArea);
        root.AddView(framed, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        BinderFrame.SetBar(framed, PaperUi.BottomBar(this,
            PaperUi.PrimaryButton(this, "Set up Gmail", () => SwitchArea(PostShellAreas.Settings))));
        return root;
    }

    private View BuildLayout(string heading)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };

        // The letter: one sheet of paper with its postmark, lying on the desk.
        var sheet = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = MailboxDesk.Slip(this) };
        sheet.SetPadding(Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X3), Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X4));

        chips = new WrapRow(this, Dp(DesignTokens.Space.X1));
        addSomeone = Bare(NewLetter.AddSomeone);
        addSomeone.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationEmailAddress;
        addSomeone.ImeOptions = ImeAction.Done;
        addSomeone.EditorAction += (_, e) =>
        {
            e.Handled = e.ActionId == ImeAction.Done || e.Event?.KeyCode == Keycode.Enter;
            if (e.Handled)
            {
                AddTyped();
            }
        };
        addSomeone.FocusChange += (_, e) =>
        {
            if (!e.HasFocus)
            {
                AddTyped();
            }
        };
        addProblem = PaperUi.ProblemLine(this, string.Empty);
        addProblem.Visibility = ViewStates.Gone;
        var toColumn = new LinearLayout(this) { Orientation = Orientation.Vertical };
        toColumn.AddView(chips);
        toColumn.AddView(addSomeone);
        toColumn.AddView(addProblem);
        sheet.AddView(Line("To", toColumn, rule: true));

        cc = Bare(NewLetter.CcLine([]));
        cc.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationEmailAddress;
        sheet.AddView(Line("Cc", cc, rule: true));

        subject = Bare("Subject");
        subject.SetTypeface(PaperTheme.SerifSemibold(this), TypefaceStyle.Normal);
        subject.SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Heading);
        sheet.AddView(Line("Subject", subject, rule: true));

        body = new LinedText(this) { Hint = "Write here" };
        body.SetSingleLine(false);
        body.SetMinLines(9);
        body.Gravity = GravityFlags.Top | GravityFlags.Start;
        body.Background = null;
        body.SetTextColor(PaperTheme.Ink);
        body.SetHintTextColor(PaperTheme.InkSoft);
        body.SetTypeface(PaperTheme.SansRegular(this), TypefaceStyle.Normal);
        body.SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Body);
        sheet.AddView(body, Row());

        parcels = new LinearLayout(this) { Orientation = Orientation.Vertical };
        sheet.AddView(parcels, Row());

        status = PaperUi.StatusLine(this, string.Empty);
        status.Visibility = ViewStates.Gone;
        sheet.AddView(status, Row());

        var paper = new FrameLayout(this);
        paper.AddView(sheet, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        paper.AddView(new Postmark(this), new FrameLayout.LayoutParams(
            Dp(DesignTokens.Stationery.PostmarkWidthDp), Dp(DesignTokens.Stationery.PostmarkHeightDp), GravityFlags.Top | GravityFlags.End)
        {
            TopMargin = Dp(DesignTokens.Space.X1),
            RightMargin = Dp(DesignTokens.Space.X1),
        });

        // The desk under it, as the correspondence lies (the board).
        var desk = new LinearLayout(this) { Orientation = Orientation.Vertical, Background = new DeskGround(this) };
        desk.SetPadding(Dp(DesignTokens.Space.X3), Dp(DesignTokens.Space.X3), Dp(DesignTokens.Space.X3), Dp(DesignTokens.Space.X4));
        desk.AddView(paper);
        var scroll = new ScrollView(this) { FillViewport = true };
        scroll.AddView(desk);

        var framed = BinderFrame.Wrap(
            this, heading, PostShellAreas.All[PostShellAreas.Mailbox].Hue, scroll,
            PostShellAreas.All, PostShellAreas.Mailbox, SwitchArea);
        root.AddView(framed, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        sendButton = PaperUi.PrimaryButton(this, "Send", Send);
        BinderFrame.SetBar(framed, PaperUi.BottomBar(this, PaperUi.SecondaryButton(this, "Attach", PickFile), sendButton));
        return root;
    }

    // A labelled line of the letter: the label quiet at the left, what it holds beside it, a hairline under it.
    private View Line(string label, View value, bool rule)
    {
        var line = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        line.SetGravity(GravityFlags.CenterVertical);
        line.SetPadding(0, Dp(DesignTokens.Space.X2), 0, Dp(DesignTokens.Space.X2));
        var name = PaperUi.Secondary(this, label);
        name.LabelFor = value.Id == View.NoId ? GenerateId(value) : value.Id;
        line.AddView(name, new LinearLayout.LayoutParams(Dp(DesignTokens.Stationery.LetterLabelDp), ViewGroup.LayoutParams.WrapContent));
        line.AddView(value, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        if (!rule)
        {
            return line;
        }
        var ruled = new LinearLayout(this) { Orientation = Orientation.Vertical };
        ruled.AddView(line);
        var hairline = new View(this);
        hairline.SetBackgroundColor(PaperTheme.Hairline);
        ruled.AddView(hairline, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(1)));
        return ruled;
    }

    private static int GenerateId(View view)
    {
        view.Id = View.GenerateViewId();
        return view.Id;
    }

    // A field written straight on the paper: no box, the soft ink for its hint.
    private EditText Bare(string hint)
    {
        var field = new EditText(this) { Hint = hint, Background = null };
        field.SetSingleLine(true);
        field.SetPadding(0, Dp(DesignTokens.Space.X1), 0, Dp(DesignTokens.Space.X1));
        field.SetTextColor(PaperTheme.Ink);
        field.SetHintTextColor(PaperTheme.InkSoft);
        field.SetTypeface(PaperTheme.SansRegular(this), TypefaceStyle.Normal);
        field.SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Body);
        return field;
    }

    private void ShowChips()
    {
        chips!.RemoveAllViews();
        foreach (var address in to)
        {
            chips.AddView(Chip(address));
        }
        chips.Visibility = to.Count == 0 ? ViewStates.Gone : ViewStates.Visible;
        sendButton!.Enabled = NewLetter.CanSend(to);
    }

    // One person on the letter: their name in a pencilled chip, and its cross to take them off.
    private View Chip(string address)
    {
        var name = NameOf(address);
        var chip = new LinearLayout(this) { Orientation = Orientation.Horizontal, Background = PaperUi.Chip(this, PaperTheme.Ink) };
        chip.SetGravity(GravityFlags.CenterVertical);
        chip.SetPadding(Dp(DesignTokens.Space.X3), 0, 0, 0);
        var words = PaperUi.Label(this, name);
        words.SetTextColor(PaperTheme.Ink);
        chip.AddView(words);
        chip.AddView(PaperUi.IconButton(this, "×", $"Take {name} off the letter", () =>
        {
            to = NewLetter.Remove(to, address);
            ShowChips();
        }));
        return chip;
    }

    private string NameOf(string address)
    {
        var name = ContactNameResolver.DisplayName(this, Codex.Domain.Timeline.ContactKeyNormalizer.NormalizeEmail(address));
        return string.IsNullOrWhiteSpace(name) ? address : name;
    }

    // What was typed under the chips: addresses (a pasted list split), or a name from the address book.
    private void AddTyped()
    {
        var typed = addSomeone!.Text?.Trim() ?? "";
        if (typed.Length == 0)
        {
            addProblem!.Visibility = ViewStates.Gone;
            return;
        }
        var (people, refused) = NewLetter.Add(to, typed);
        if (refused is not null && people.Count == to.Count && FromAddressBook(refused))
        {
            return;
        }
        to = people;
        addSomeone.Text = refused ?? "";
        addProblem!.Text = refused is null ? "" : NewLetter.Refusal(refused);
        addProblem.Visibility = refused is null ? ViewStates.Gone : ViewStates.Visible;
        ShowChips();
    }

    // A name from the address book: one person with one address is added; more than one is a choice on a card.
    private bool FromAddressBook(string typed)
    {
        var matches = ContactPicker.People(this)
            .Where(person => person.Emails.Count > 0 && person.Name.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .SelectMany(person => person.Emails.Select(email => (person.Name, Email: email)))
            .Take(12)
            .ToList();
        if (matches.Count == 0)
        {
            return false;
        }
        if (matches.Count == 1)
        {
            Take(matches[0].Email);
            return true;
        }
        var host = Window?.DecorView as FrameLayout;
        if (host is null)
        {
            return false;
        }
        ActionCard.Show(this, host, NewLetter.Whom, null,
            [.. matches.Select(match => new CardAction($"{match.Name} · {match.Email}", () => Take(match.Email), Personal: true))]);
        return true;
    }

    private void Take(string address)
    {
        to = NewLetter.Add(to, address).People;
        addSomeone!.Text = "";
        addProblem!.Visibility = ViewStates.Gone;
        ShowChips();
    }

    // Names the tab PostActivity should land on once this screen finishes (see PostActivity.PendingArea).
    private void SwitchArea(int index)
    {
        PostActivity.PendingArea = index;
        var intent = new Intent(this, typeof(PostActivity));
        intent.AddFlags(ActivityFlags.ReorderToFront);
        StartActivity(intent);
        Finish();
    }

    private LinearLayout.LayoutParams Row()
    {
        var row = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        row.TopMargin = Dp(DesignTokens.Space.X3);
        return row;
    }

    private int Dp(int dp) => PaperTheme.Dp(this, dp);

    private void PickFile()
    {
        var intent = new Intent(Intent.ActionGetContent);
        intent.SetType("*/*");
        intent.AddCategory(Intent.CategoryOpenable);
        StartActivityForResult(Intent.CreateChooser(intent, "Attach"), PickAttachment);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickAttachment || resultCode != Result.Ok || data?.Data is null)
        {
            return;
        }
        var path = CopyToCache(data.Data);
        if (path is null)
        {
            parcels!.AddView(PaperUi.ProblemLine(this, "That file couldn’t be attached. It may have moved, or the app that holds it wouldn’t hand it over."));
            return;
        }
        attachmentPaths.Add(path);
        parcels!.AddView(PaperUi.Secondary(this, NewLetter.Parcel(System.IO.Path.GetFileName(path), new System.IO.FileInfo(path).Length)));
    }

    // SendAsync attaches by file path, so copy the picked content into app cache.
    private string? CopyToCache(Android.Net.Uri uri)
    {
        try
        {
            var name = QueryDisplayName(uri) ?? $"attachment-{Guid.NewGuid():N}";
            var destination = System.IO.Path.Combine(CacheDir!.AbsolutePath, name);
            using var input = ContentResolver!.OpenInputStream(uri);
            if (input is null)
            {
                return null;
            }
            using var output = System.IO.File.Create(destination);
            input.CopyTo(output);
            return destination;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Email", "Attachment copy failed", e);
            return null;
        }
    }

    private string? QueryDisplayName(Android.Net.Uri uri)
    {
        // "_display_name" is the stable OpenableColumns name for a content Uri.
        using var cursor = ContentResolver!.Query(uri, ["_display_name"], null, null, null);
        return cursor is not null && cursor.MoveToFirst() && !cursor.IsNull(0) ? cursor.GetString(0) : null;
    }

    private void Send()
    {
        AddTyped();
        if (!NewLetter.CanSend(to))
        {
            return;
        }
        var (ccList, ccRefused) = NewLetter.Add([], cc!.Text);
        if (ccRefused is not null)
        {
            Say(NewLetter.Refusal(ccRefused), problem: true);
            return;
        }
        var account = new AccountStore(this);
        var route = Route();
        var recipients = to.ToList();
        var subjectText = subject!.Text ?? "";
        var bodyText = body!.Text ?? "";
        var paths = attachmentPaths.ToList();

        // §7: in flight, the button disables and a status line says what is happening.
        sendButton!.Enabled = false;
        Say("Sending…", problem: false);

        System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                switch (route)
                {
                    case MailTransport.GmailApi:
                        await MailAccess.Api(this, account)
                            .SendAsync(recipients, subjectText, bodyText, cc: ccList, attachmentPaths: paths, inReplyTo: inReplyTo);
                        break;
                    default:
                        await new GmailClient(account.GmailAddress!, account.GmailAppPassword!)
                            .SendAsync(recipients, subjectText, bodyText, cc: ccList, attachmentPaths: paths, inReplyTo: inReplyTo);
                        break;
                }
                PostDiagnostics.LogInfo("Email", PostLogLines.LetterSent(recipients.Count, ccList.Count, paths.Count, inReplyTo is not null));
                // The sent copy lives at the source, so fetch it rather than wait for the next screen-open: a letter
                // that does not appear in the correspondence reads as one that did not send.
                Syncs.After(this, PostAction.Sent);
                RunOnUiThread(Finish);
            }
            catch (Exception e)
            {
                RunOnUiThread(() =>
                {
                    sendButton!.Enabled = NewLetter.CanSend(to);
                    Say($"Not sent: {Storyworthtelling.Diagnostics.PlainError.Describe(e, "Gmail")}", problem: true);
                });
            }
        });
    }

    private void Say(string sentence, bool problem)
    {
        status!.Text = sentence;
        status.SetTextColor(problem ? PaperTheme.ProblemText : PaperTheme.ProgressText);
        status.Visibility = ViewStates.Visible;
    }

    /// <summary>The letter's words on ruled lines: a hairline under every line, down to the foot of the field.</summary>
    private sealed class LinedText(Context context) : EditText(context)
    {
        private readonly Paint rule = new() { Color = PaperTheme.Hairline, StrokeWidth = 1f };

        protected override void OnDraw(Canvas? canvas)
        {
            if (canvas is not null && LineHeight > 0)
            {
                // Under each line's baseline, a little below where the letters sit.
                var under = Paint!.Descent();
                for (var baseline = PaddingTop + LineHeight - under; baseline < Height - PaddingBottom; baseline += LineHeight)
                {
                    canvas.DrawLine(PaddingLeft, baseline + under, Width - PaddingRight, baseline + under, rule);
                }
            }
            base.OnDraw(canvas);
        }
    }
}
