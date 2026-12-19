using Android.App;
using Android.Content;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;
using Storyworthtelling.Materials;

namespace Post;

/// <summary>
/// The Rolodex: the address book, and where a new correspondence starts. Post is
/// person-first — you find who, then choose how to reach them (§D18/D19) — which is why
/// there is no cold compose button on the Mailbox.
/// </summary>
public sealed class RolodexArea(Activity host) : PostArea(host)
{
    private IReadOnlyList<ContactPicker.Person> people = [];
    private IReadOnlyList<RolodexGroup> groups = [];
    private IReadOnlyList<Correspondence> correspondence = [];
    private string query = string.Empty;
    private FilterField? filter;
    private (int Total, int WithoutPhoto) photos;
    private ContactPicker.Person? openPerson;

    public override BinderArea Tab =>
        new("Rolodex", TabGlyphs.Rolodex, PaperTheme.PositiveMark, PaperTheme.PositiveFill);

    public override void Resume()
    {
        try
        {
            people = ContactPicker.People(Host);
            photos = ContactPicker.PhotoCoverage(Host);
        }
        catch (Java.Lang.SecurityException)
        {
            people = []; // READ_CONTACTS not granted yet; manual entry still works.
            photos = (0, 0);
        }
        groups = Groups();
        // A card that was open stays open, read again so an edit in the contacts app shows.
        if (openPerson is { Id: not 0 } open)
        {
            openPerson = people.FirstOrDefault(person => person.Id == open.Id);
        }
        LoadCorrespondence();
    }

    // Who was written with this year, from the Mailbox and Filed alike, read off the UI thread with the Most often faces.
    private void LoadCorrespondence()
    {
        var shownPeople = people;
        var shownGroups = groups;
        Task.Run(() =>
        {
            try
            {
                var since = DateTimeOffset.UtcNow - RolodexBook.Year;
                using var database = TimelineDatabase.Open(Host);
                var threads = RolodexBook.Threads(database.Cache.Correspondence(since).Concat(database.Filing.Correspondence(since)));
                var page = RolodexBook.Lay(Entries(shownPeople, shownGroups), threads, string.Empty, DateTimeOffset.UtcNow);
                foreach (var card in page.MostOften.Where(card => !card.IsGroup))
                {
                    if (PersonOf(shownPeople, card.Id) is { } person && KeysOf(person).FirstOrDefault() is { } key)
                    {
                        ContactPhotos.Read(Host, key);
                    }
                }
                Host.RunOnUiThread(() =>
                {
                    correspondence = threads;
                    Invalidate();
                });
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Rolodex", "Could not count this year’s correspondence", e); // not copy: a log line
            }
        });
    }

    // Every group Google Messages has, named as the Mailbox names it (Phase 2, release 1).
    private IReadOnlyList<RolodexGroup> Groups()
    {
        try
        {
            return RolodexGroups.Rows(
                KnownConversationStore.Load(Host),
                GroupNameStore.Load(Host),
                key => ContactNameResolver.DisplayName(Host, key));
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Rolodex", "Could not list the groups", e); // not copy: a log line
            return [];
        }
    }

    // A person is filed under every way to reach them; a group under its own thread.
    private static IReadOnlyList<RolodexEntry> Entries(IReadOnlyList<ContactPicker.Person> people, IReadOnlyList<RolodexGroup> groups) =>
        people.Select((person, index) => new RolodexEntry(PersonId(index), person.Name, KeysOf(person)))
            .Concat(groups.Select(group => new RolodexEntry(group.ThreadKey, group.Title, [group.ThreadKey], IsGroup: true, Also: group.Members)))
            .ToList();

    private static string PersonId(int index) => "person:" + index; // not copy: an id

    private static ContactPicker.Person? PersonOf(IReadOnlyList<ContactPicker.Person> people, string id) =>
        id.StartsWith("person:", StringComparison.Ordinal) // not copy: an id
        && int.TryParse(id.AsSpan("person:".Length), out var index) && index >= 0 && index < people.Count // not copy: an id
            ? people[index]
            : null;

    private static IReadOnlyList<string> KeysOf(ContactPicker.Person person) =>
        person.Phones.Concat(person.Emails).Select(ContactKeyNormalizer.NormalizeAny).Distinct(StringComparer.Ordinal).ToList();

    public override void OnPermissionsResult()
    {
        Resume();
        Invalidate();
    }

    // An open card's header: the way back to the card file.
    public override View? HeaderLead() =>
        openPerson is null ? null : PaperUi.IconButton(Host, "‹", "Back to the Rolodex", CloseCard);

    public override bool GoBack()
    {
        if (openPerson is null)
        {
            return false;
        }
        CloseCard();
        return true;
    }

    private void OpenCard(ContactPicker.Person person)
    {
        openPerson = person;
        Invalidate();
    }

    private void CloseCard()
    {
        openPerson = null;
        Invalidate();
    }

    public override View BuildView() => openPerson is { } person ? BuildCardView(person) : BuildFileView();

    // A person's card (the approved mock-up): their photo or initials, the filed name, when they last wrote, every number,
    // address and group, their birthday, and Call, Text and Email.
    private View BuildCardView(ContactPicker.Person person)
    {
        var face = RolodexCardFaces.For(
            person.Name,
            person.Numbers ?? person.Phones.Select(phone => new ContactNumber(phone, false, 0)).ToList(),
            person.Emails,
            person.Birthday,
            groups,
            correspondence,
            DateTimeOffset.Now,
            TimeZoneInfo.Local);
        var photo = KeysOf(person).Select(ContactPhotos.Known).FirstOrDefault(known => known is not null);
        var card = RolodexDesk.Face(Host, face, person.Name, person.Id == 0 ? null : photo,
            thread => (Host as PostActivity)?.OpenCorrespondence(thread),
            way => Reach(person, way));
        var scroll = new ScrollView(Host);
        scroll.AddView(card);
        return scroll;
    }

    private void Reach(ContactPicker.Person person, CardReach way)
    {
        switch (way)
        {
            case CardReach.Call when person.Phones.Count > 0:
                Dispatch(Channel.Call, person.Phones[0]);
                break;
            case CardReach.Text when person.Phones.Count > 0:
                Dispatch(Channel.Text, person.Phones[0]);
                break;
            case CardReach.Email when person.Emails.Count > 0:
                Dispatch(Channel.Email, person.Emails[0]);
                break;
        }
    }

    private View BuildFileView()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X3);

        var said = PaperUi.BodyMuted(Host, "Everyone you’ve corresponded with this year");
        said.SetPadding(0, 0, 0, gap);
        column.AddView(said);

        filter = new FilterField(Host, "Search everyone", PaperTheme.PositiveMark);
        filter.SetQuery(query);
        // Filter on commit (focus leaves the field), not per letter: each change rebuilds this
        // view, which would otherwise tear the field down under the owner's fingers mid-word.
        filter.Committed += text =>
        {
            if (text == query)
            {
                return;
            }
            query = text;
            Invalidate();
        };
        column.AddView(filter, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // Forwarding a picture from the viewer: the next tap on a group or a person sends it (Phase 2, release 1).
        if (PostActivity.PendingForward is { } forwarding)
        {
            var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
            row.AddView(PaperUi.StatusLine(Host, MediaForward.Prompt(forwarding.IsVideo)),
                new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
            row.AddView(PaperUi.QuietButton(Host, "Don’t forward", () =>
            {
                PostActivity.PendingForward = null;
                Invalidate();
            }));
            column.AddView(row, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }

        // The faces the Mailbox is missing. Because every row there leads with one, a gap is
        // something the owner sees constantly — so this is a countable, clearable task like
        // filing, not a setting buried somewhere. It appears only when there is something
        // to do about it.
        if (photos.WithoutPhoto > 0)
        {
            var pass = PaperUi.SecondaryButton(
                Host,
                $"{photos.WithoutPhoto} of {photos.Total} have no photo",
                StartPhotoPass);
            column.AddView(pass, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = gap });
        }

        var page = RolodexBook.Lay(Entries(people, groups), correspondence, query, DateTimeOffset.UtcNow);

        if (page.MostOften.Count > 0)
        {
            column.AddView(Label("Most often", gap));
            column.AddView(RolodexDesk.MostOften(Host, page.MostOften, PhotoOf, Open), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }

        column.AddView(Label(page.Searching ? "Everyone, A to Z" : "This year, A to Z", gap));

        var frame = new FrameLayout(Host);
        var list = new ListView(Host);
        PaperUi.StylePaperList(Host, list);
        list.Divider = null;
        list.SetPadding(0, 0, 0, gap);
        list.SetClipToPadding(false);
        list.Adapter = new RolodexAdapter(page.Cards, (card, ordinal, first) => RolodexDesk.Card(Host, card, ordinal, first, Open));
        frame.AddView(list, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        var empty = PaperUi.EmptyState(Host,
            people.Count + groups.Count == 0 ? "No contacts yet.\n\nGrant contacts access, or add a person below."
            : page.Searching ? "No one by that name."
            : "No correspondence this year.\n\nSearch everyone to find someone.");
        frame.AddView(empty, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        list.EmptyView = empty;

        column.AddView(frame, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return column;
    }

    private TextView Label(string words, int above)
    {
        var label = PaperUi.Label(Host, words);
        label.SetPadding(0, above, 0, PaperTheme.Dp(Host, DesignTokens.Space.X1));
        PaperUi.Headed(label);
        return label;
    }

    private Android.Graphics.Bitmap? PhotoOf(RolodexCard card) =>
        PersonOf(people, card.Id) is { } person
            ? KeysOf(person).Select(ContactPhotos.Known).FirstOrDefault(photo => photo is not null)
            : null;

    // A tap on a card or a tile: a group opens its correspondence, a person offers the ways to reach them;
    // while a picture is being forwarded, the tap sends it there instead.
    private void Open(RolodexCard card)
    {
        if (card.IsGroup)
        {
            if (PostActivity.PendingForward is { } pending)
            {
                ForwardToGroup(pending, card.Id);
                return;
            }
            (Host as PostActivity)?.OpenCorrespondence(card.Id);
            return;
        }
        if (PersonOf(people, card.Id) is not { } person)
        {
            return;
        }
        if (PostActivity.PendingForward is { } forward)
        {
            ForwardToPerson(forward, person);
            return;
        }
        OpenCard(person);
    }

    // The Rolodex is the one area with a pinned primary action, because reaching someone
    // who is not in the book is a thing you do to the screen rather than to a row. An open card's
    // bar is its edit; a number typed in, not yet in the book, is offered a place in it.
    public override View? BuildBottomBar() => openPerson switch
    {
        { Id: 0 } typed => PaperUi.BottomBar(Host, PaperUi.SecondaryButton(Host, "Add to the Rolodex", () => AddToRolodex(typed))),
        { } person => PaperUi.BottomBar(Host, PaperUi.SecondaryButton(Host, "Edit the card", () => ShowEdits(person))),
        null => PaperUi.BottomBar(Host,
            PaperUi.PrimaryButton(Host, "New person", ShowManualEntry),
            PaperUi.SecondaryButton(Host, "Read a card", ReadCardInPlate)),
    };

    // A business card is read by Plate, which is the suite's camera; Post only names its guarded
    // reading screen and saves what comes back. Nothing is saved until the owner sends it back from Plate.
    private void ReadCardInPlate()
    {
        var intent = new Intent(ReadRequest.ReadCard).SetClassName(PlatePackage, ReadRequest.PaperActivity);
        try
        {
            Host.StartActivityForResult(intent, RequestCardCode);
            PostDiagnostics.LogInfo("Rolodex", "Card read sent to Plate");
        }
        catch (ActivityNotFoundException)
        {
            PostDiagnostics.LogInfo("Rolodex", "Card read refused: Plate’s reading screen is not installed");
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
                "Plate isn’t on this phone yet.",
                "Reading a business card is Plate’s job, and Post doesn’t have a camera of its own.",
                PaperTheme.CautionMark));
        }
        catch (Java.Lang.SecurityException)
        {
            PostDiagnostics.LogInfo("Rolodex", "Card read refused: Post does not hold Plate’s reading permission");
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
                "Plate wouldn’t read a card for Post.",
                "Post is missing Plate’s reading permission. Updating both apps puts it back.",
                PaperTheme.ProblemMark));
        }
    }

    private void SaveCard(Result resultCode, Intent? data)
    {
        if (resultCode != Result.Ok || data is null)
        {
            return;
        }

        var contact = CardContact.From(
            data.GetStringExtra(ReadRequest.NameExtra),
            data.GetStringExtra(ReadRequest.PhoneExtra),
            data.GetStringExtra(ReadRequest.EmailExtra));
        if (contact is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
                "The card had no number or email.",
                "Plate read the card but found no way to reach anyone on it, so nothing was saved.",
                PaperTheme.CautionMark));
            return;
        }

        try
        {
            ContactPicker.CreateContact(Host, contact.Name, contact.Addresses);
            PostDiagnostics.LogInfo("Rolodex", $"Card saved as a contact with {contact.Addresses.Count} addresses");
            Resume();
            Invalidate();
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Rolodex", "Could not save the card Plate read as a contact", e);
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
                "Couldn’t save that card.",
                "Plate read it, but the phone wouldn’t add the contact.",
                PaperTheme.ProblemMark));
        }
    }

    // Google first, then Plate, then something already on the phone. Google-first is what
    // turns a hundred missing faces from a photo shoot into a hundred taps: most of these
    // people already have a picture in the owner's own Google contacts, and the phone is
    // simply not showing it.
    private void StartPhotoPass()
    {
        ActionCard.Show(Host, Overlay, "Faces", (photos.WithoutPhoto == 1 ? "1 contact has" : $"{Storyworthtelling.Time.Quantities.Number(photos.WithoutPhoto)} contacts have") + " no photo",
            new CardAction(
                "Ask Google for them",
                SyncPhotosFromGoogle,
                Lead: true,
                Detail: "Most are probably already there — this brings them down in one pass."),
            new CardAction(
                "Take them in Plate",
                OpenPlateForPhotos,
                Detail: "For the ones Google doesn’t have."),
            new CardAction(
                "Not now",
                () => { },
                Detail: "The Rolodex will still say how many are missing."));
    }

    // Contacts photos live in the owner's Google account, so the fix is to make the
    // account sync rather than to ask them to take a hundred pictures. Post opens the
    // system's own account screen: it is the only thing that can start that sync, and
    // pretending otherwise would be Post claiming a power it has not got.
    private void SyncPhotosFromGoogle()
    {
        try
        {
            Host.StartActivity(new Intent(Android.Provider.Settings.ActionSyncSettings));
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Rolodex", "Could not open the account sync settings", e);
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Photos, new DogEar.Notice(
                "Post couldn’t open your account settings.",
                "Contact photos come down with your Google account. The phone wouldn’t open "
                + "the screen that starts that sync.",
                PaperTheme.ProblemMark));
        }
    }

    // Plate is the suite's photo app and the scan mode that would take a face from a
    // business card is P8's work — so this hands over rather than pretending Post has a
    // camera, and says plainly when Plate is not there yet.
    private void OpenPlateForPhotos()
    {
        var plate = Host.PackageManager?.GetLaunchIntentForPackage(PlatePackage);
        if (plate is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Photos, new DogEar.Notice(
                "Plate isn’t on this phone yet.",
                "Taking a face for a contact is Plate’s job, and Post doesn’t have a camera "
                + "of its own. Google’s copies are the other route.",
                PaperTheme.CautionMark));
            return;
        }

        Host.StartActivity(plate);
    }

    private const string PlatePackage = PolicyContext.PlatePackage;

    private void ForwardToGroup(PendingForward pending, string threadKey)
    {
        if (KnownConversationStore.Load(Host).ForThreadKey(threadKey) is not { } group)
        {
            PostDiagnostics.LogWarning("Forward", "A group chosen to forward to is no longer known"); // not copy: a log line
            DogEar.ShowNotices(Host, Overlay, [TextDeliveryNotice.NotSent("Google Messages no longer lists that group.")]);
            return;
        }
        Forward(pending, MediaForward.ToGroup(group), threadKey);
    }

    private void ForwardToPerson(PendingForward pending, ContactPicker.Person person)
    {
        if (MediaForward.ToPerson(person.Phones) is not { } target)
        {
            DogEar.ShowNotices(Host, Overlay, [TextDeliveryNotice.NotSent($"{person.Name} has no number to send it to.")]);
            return;
        }
        Forward(pending, target, ContactKeyNormalizer.NormalizeAny(target.Recipients[0]));
    }

    // By the road a reply takes (TextCourier): into the Messages conversation, else a text or one MMS. Once it has
    // gone the correspondence opens, so the picture is seen where it was sent; a failure folds into the dog-ear here.
    private void Forward(PendingForward pending, ForwardTarget target, string threadKey)
    {
        PostActivity.PendingForward = null;
        Invalidate();
        Task.Run(() =>
        {
            TextDelivery delivery;
            try
            {
                using var database = TimelineDatabase.Open(Host);
                var item = database.Cache.Find(pending.SourceId)
                    ?? throw new InvalidOperationException("The message the picture came in is gone.");
                var attachment = item.Attachments.FirstOrDefault(a => a.Id == pending.AttachmentId)
                    ?? throw new InvalidOperationException("The message no longer carries that picture.");
                var media = new MmsOutboundPart(MediaActs.OutboundName(attachment), attachment.MimeType,
                    AttachmentCache.Bytes(Host, item, attachment));
                delivery = TextCourier.DeliverMedia(Host, target.Recipients, target.ConversationId, media, TextSending.FromTapGroup);
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Forward", "Could not forward a picture or clip", e); // not copy: a log line
                delivery = new TextDelivery(TextSendPath.GroupMms, BridgeTried: false, e);
            }
            Host.RunOnUiThread(() =>
            {
                if (TextDeliveryNotice.Problem(delivery) is { } problem)
                {
                    DogEar.ShowNotices(Host, Overlay, [problem]);
                    return;
                }
                PostDiagnostics.LogInfo("Forward", $"A picture or clip was forwarded by {delivery.Path}"); // not copy: a log line
                Syncs.After(Host, PostAction.Sent);
                (Host as PostActivity)?.OpenCorrespondence(threadKey);
            });
        });
    }

    private enum Channel { Call, Text, Email }

    // The card's edits: its words in the contacts app, a face from Plate for someone with none, and the Index account their
    // statements update.
    private void ShowEdits(ContactPicker.Person person)
    {
        var actions = new List<CardAction>
        {
            new("Edit in Contacts", () => EditInContacts(person), Lead: true),
        };

        // Offered only for someone with no photo — the path to take a photo and set it on this contact.
        if (!person.HasPhoto)
        {
            actions.Add(new CardAction(
                "Take their photo in Plate",
                () => TakePhotoFor(person),
                Detail: "Sets what Plate takes as this contact’s photo."));
        }

        // Statements by email can only be linked for someone with an address; the link names the Index account they update.
        if (person.Emails.Count > 0)
        {
            var linked = StatementLinkStore.Load(Host).AnyFor(person.Emails);
            actions.Add(new CardAction(
                linked is null ? "Update an Index account from their statements" : "Change the Index account their statements update",
                () => LinkStatements(person),
                Detail: linked is null ? null : $"Now: {linked}."));
        }

        ActionCard.Show(Host, Overlay, "Edit the card", subtitle: person.Name, [.. actions]);
    }

    private void EditInContacts(ContactPicker.Person person)
    {
        var contact = Android.Content.ContentUris.WithAppendedId(Android.Provider.ContactsContract.Contacts.ContentUri!, person.Id);
        var intent = new Intent(Intent.ActionEdit).SetData(contact);
        if (Host.PackageManager?.ResolveActivity(intent, Android.Content.PM.PackageInfoFlags.MatchDefaultOnly) is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
                "There’s no contacts app to edit the card in.",
                "Post reads the phone’s contacts but doesn’t write a card itself.",
                PaperTheme.CautionMark));
            return;
        }
        Host.StartActivity(intent);
    }

    // A number typed into New person becomes a contact once it has a name; the card then reads it back from the book.
    private void AddToRolodex(ContactPicker.Person typed)
    {
        ActionCard.AskText(Host, Overlay, "Add to the Rolodex", typed.Name, "Their name", null, "Add", name =>
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Give them a name.";
            }
            try
            {
                ContactPicker.CreateContact(Host, name.Trim(), [.. typed.Phones, .. typed.Emails]);
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Rolodex", "Could not add a contact", e); // not copy: a log line
                return "Post couldn’t add them to the phone’s contacts.";
            }
            Resume();
            var key = typed.Phones.Concat(typed.Emails).Select(ContactKeyNormalizer.NormalizeAny).FirstOrDefault();
            openPerson = people.FirstOrDefault(person => KeysOf(person).Contains(key ?? string.Empty)) ?? typed;
            Invalidate();
            return null;
        });
    }

    private void LinkStatements(ContactPicker.Person person)
    {
        var current = StatementLinkStore.Load(Host).AnyFor(person.Emails);
        ActionCard.AskText(Host, Overlay, "Which Index account?", person.Name, "The account’s name in Index", current, "Link",
            typed =>
            {
                StatementLinkStore.Save(Host, StatementLinkStore.Load(Host).Link(person.Emails, typed));
                return null;
            });
    }

    private const int RequestContactPhotoCode = 4802;
    private const int RequestCardCode = 4803;
    private long pendingContactPhotoId;
    private Android.Net.Uri? pendingContactPhotoUri;

    // The same "attachments" cache folder and FileProvider Post already shares fetched
    // attachments through (AttachmentProvider/AttachmentCache) — reused here rather than
    // declaring a second provider or widening that one's scope, since a contact-photo capture
    // is exactly as temporary as an attachment: read once, then left for the system to reclaim.
    private void TakePhotoFor(ContactPicker.Person person)
    {
        var directory = new Java.IO.File(Host.CacheDir, "attachments");
        directory.Mkdirs();
        var file = new Java.IO.File(directory, $"contact-{person.Id}.jpg");
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(
            Host, $"{Host.PackageName}.attachments", file);

        var intent = new Intent(Android.Provider.MediaStore.ActionImageCapture)
            .SetPackage(PlatePackage)
            .PutExtra(Android.Provider.MediaStore.ExtraOutput, uri)
            .AddFlags(ActivityFlags.GrantWriteUriPermission);

        if (Host.PackageManager?.ResolveActivity(intent, Android.Content.PM.PackageInfoFlags.MatchDefaultOnly)
            is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Photos, new DogEar.Notice(
                "Plate isn’t on this phone yet.",
                "Taking a face for a contact is Plate’s job, and Post doesn’t have a camera "
                + "of its own. Google’s copies are the other route.",
                PaperTheme.CautionMark));
            return;
        }

        pendingContactPhotoId = person.Id;
        pendingContactPhotoUri = uri;
        Host.StartActivityForResult(intent, RequestContactPhotoCode);
    }

    public override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode == RequestCardCode)
        {
            SaveCard(resultCode, data);
            return;
        }

        if (requestCode != RequestContactPhotoCode)
        {
            return;
        }

        var uri = pendingContactPhotoUri;
        var contactId = pendingContactPhotoId;
        pendingContactPhotoUri = null;
        pendingContactPhotoId = 0;

        if (resultCode != Result.Ok || uri is null)
        {
            return;
        }

        try
        {
            using var input = Host.ContentResolver!.OpenInputStream(uri)!;
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);

            if (ContactPicker.SetPhoto(Host, contactId, buffer.ToArray()))
            {
                Resume();
                Invalidate();
            }
            else
            {
                DogEar.SetNotice(Host, Overlay, NoticeKeys.Photos, new DogEar.Notice(
                    "Couldn’t set that as their photo.",
                    "The picture came back from Plate but Post couldn’t write it to the contact.",
                    PaperTheme.ProblemMark));
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Rolodex", "Could not read the photo Plate handed back", e);
        }
    }

    private void ShowManualEntry()
    {
        var field = ActionCard.AskText(Host, Overlay, "New person", null, "Number or email", null, "Go", raw =>
        {
            if (raw.Contains('@') && RecipientInput.TryCreateEmail(raw, out var email))
            {
                Dispatch(Channel.Email, email);
                return null;
            }

            if (RecipientInput.TryCreatePhone(raw, out var phone))
            {
                OpenCard(new ContactPicker.Person(phone, [phone], []));
                return null;
            }

            return "Enter a phone number or an email address.";
        });
        field.Typeface = PaperTheme.Mono(Host);
    }

    private void Dispatch(Channel kind, string address)
    {
        switch (kind)
        {
            case Channel.Call:
                if (RecipientInput.TryCreatePhone(address, out var callNumber))
                {
                    Host.StartActivity(new Intent(Intent.ActionCall, Android.Net.Uri.Parse($"tel:{callNumber}")));
                }
                break;
            case Channel.Text:
                if (RecipientInput.TryCreatePhone(address, out var textNumber))
                {
                    // Aimed at Post's own router, never the phone's texting app: a text starts in
                    // Post's Mailbox like every reply does, whoever holds the texting role.
                    var compose = new Intent(Host, typeof(SmsSendToActivity));
                    compose.SetAction(Intent.ActionSendto);
                    compose.SetData(Android.Net.Uri.Parse($"smsto:{textNumber}"));
                    Host.StartActivity(compose);
                }
                break;
            case Channel.Email:
                EmailComposeDialog.Show(Host, address, ContactNameResolver.DisplayName(Host, address));
                break;
        }
    }
}
