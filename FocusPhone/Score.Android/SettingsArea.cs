using Storyworthtelling.Updates;
using Codex.Domain.Diagnostics;
using System.Globalization;
using Android.Text;
using Android.Views;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Tablet;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Time;
using Storyworthtelling.Materials;

namespace Score;

/// <summary>
/// Settings, gathered from the four screens they were scattered across.
///
/// Built on one rule: <b>a working thing takes almost no space</b>. A signed-in
/// account is a line, not a form; a chosen folder is a line, not a picker. What is
/// broken or unset is what gets room. That is what makes a settings screen readable
/// at a glance instead of a wall of switches you have to check.
///
/// There is deliberately no "whose install is this" setting. The bound Google account
/// <i>is</i> the identity — the Drive folder, the taste profile and the vault section
/// are already keyed to it — so a stored flag could only ever agree with it or be
/// wrong. Deleting the row deleted the worst screen in the design with it.
///
/// There is also no manual update check: a button that usually does nothing teaches
/// you to press it for reassurance rather than for a reason. Rescan is the one
/// exception — it lives here rather than in the Music tab because it is a library
/// operation, not a browsing one, and moving it here freed the Music header for
/// browsing controls only.
/// </summary>
public sealed class SettingsArea : ScoreArea
{
    private readonly MusicLibrary library;

    public SettingsArea(Android.App.Activity host, MusicLibrary library) : base(host)
    {
        this.library = library;

        // So the status line updates live if a scan is already running (or one this
        // screen starts) — the same wiring MusicArea uses.
        library.Changed += Invalidate;
    }

    public override BinderArea Tab => new("Settings", TabGlyphs.Settings, PaperTheme.ResolvedMark, PaperTheme.ResolvedFill);

    private SettingsAccordion? accordion;

    public override View BuildView()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        // The suite's anatomy (audit W8.4b): Connections, Vault, Score's own, Diagnostics, then the build line.
        var sections = new List<SettingsSection>
        {
            new(SettingsAnatomy.Connections, null, body =>
            {
                body.AddView(AccountRow());
                body.AddView(TidalRow());
                TabletPairingRows.AddTo(body, ChartSend.Pairing, Invalidate, PaperTheme.Dp(Host, DesignTokens.Space.X3));
            }),
            new(SettingsAnatomy.Vault, null, body =>
            {
                body.AddView(PaperUi.Secondary(Host,
                    "The one secret that isn’t in the vault — set the same passphrase in every app and each " +
                    "restores its own keys. Shown in the clear on purpose, so it can be read back and copied."));
                var passphrase = PaperUi.MonoField(Host, "Vault passphrase");
                passphrase.Text = VaultPassphraseStore.Passphrase;
                // Persisted as it is typed rather than on blur: there is no Save on this
                // screen, and leaving by a binder tab never blurs a field.
                PaperUi.CommitsAsTyped(passphrase, text => VaultPassphraseStore.Passphrase = text);
                body.AddView(passphrase);
            }),
            new("Library", null, body =>
            {
                body.AddView(FolderRow());
                body.AddView(LibraryRow());
            }),
            new("Listening", CrossfadeWords.Line(MusicSettingsStore.Crossfade.Seconds), body =>
            {
                body.AddView(CrossfadeRows());
                body.AddView(StackSizeRow());
            }),
            new("Downloads", null, body => body.AddView(PaperUi.SecondaryButton(Host, "Manage downloads",
                () => Host.StartActivity(new Android.Content.Intent(Host, typeof(DownloadsActivity)))))),
        };

        // Only where there is one. A phone with no equalizer had a Sound group whose
        // single button led to a screen that said so — a row spent telling you it is
        // useless, on the screen whose rule is that a working thing takes almost no space.
        if (AudioEffects.HasEqualizer)
        {
            sections.Add(new("Sound", null, body => body.AddView(PaperUi.SecondaryButton(Host, "Equalizer",
                () => Host.StartActivity(new Android.Content.Intent(Host, typeof(EqualizerActivity)))))));
        }

        sections.Add(new("Podcasts", null, body => body.AddView(PaperUi.SecondaryButton(Host, "Manage subscriptions",
            () => Host.StartActivity(new Android.Content.Intent(Host, typeof(ManageSubscriptionsActivity)))))));
        sections.Add(new(SettingsAnatomy.Diagnostics, null, body =>
        {
            body.AddView(PaperUi.Secondary(Host,
                "Score keeps its recent failures here, so they can be read and shared."));
            body.AddView(PaperUi.SecondaryButton(Host, "Recent failures",
                () => Host.StartActivity(new Android.Content.Intent(Host, typeof(AudioDiagnosticsActivity)))));

            // What the last update check did (orphan audit §19). Shown only once one has run: on the
            // locked phone Flyleaf installs for the suite, and the line says so rather than staying silent.
            if (UpdateLine() is { } updates)
            {
                body.AddView(PaperUi.Secondary(Host, updates));
            }
        }));

        accordion ??= new SettingsAccordion(Host, Invalidate);
        accordion.Draw(column, sections);

        column.AddView(PaperUi.BuildNumber(Host, "Score"), BuildLineParams());

        var scroll = new ScrollView(Host);
        scroll.AddView(column);
        return scroll;
    }

    // A settled account is a sentence. Only an unset one gets a button.
    private View AccountRow()
    {
        if (MusicSettingsStore.GoogleAccountEmail is { Length: > 0 } email)
        {
            return Settled(GoogleSignInHealth.NeedsSignIn() ? $"Google turned the sign-in for {email} away" : $"Signed in as {email}",
                "Sign in again", () => _ = library.SignInAsync());
        }

        var unset = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        unset.AddView(PaperUi.PrimaryButton(Host, "Sign in with Google", () => _ = library.SignInAsync()));
        if (library.Problem is { } problem)
        {
            unset.AddView(PaperUi.ProblemLine(Host, problem));
        }

        return unset;
    }

    private View FolderRow()
    {
        if (!library.HasFolder)
        {
            return PaperUi.Secondary(Host, "No music folder chosen yet — the Music tab will ask.");
        }

        return Settled("Music folder chosen", "Change", () =>
        {
            MusicSettingsStore.MusicFolderId = null;
            Invalidate();
        });
    }

    // Signing in/out both happen on TidalPairingActivity — sign-out is offered there
    // too (SignOut needs no confirmation dialog per §7, but the browser round trip
    // genuinely needs its own screen). This row only ever needs to say which state
    // that screen last left things in — including, per the credential-health seam
    // every other app's Settings already uses, whether the vault actually has a
    // TIDAL client id/secret to sign in with at all.
    private View TidalRow()
    {
        var health = HeadCredentialHealth.Store().Load().Get(Codex.Domain.Credentials.CredentialIds.Tidal);

        if (new TidalAccountStore(Host).Load() is null)
        {
            var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
            column.AddView(PaperUi.PrimaryButton(Host, "Sign in to TIDAL",
                () => Host.StartActivity(new Android.Content.Intent(Host, typeof(TidalPairingActivity)))));
            if (health.Status == Storyworthtelling.Voice.Health.CredentialStatus.Failing)
            {
                column.AddView(PaperUi.Secondary(Host, health.Message));
            }

            return column;
        }

        return Settled("Signed in to TIDAL", "Manage",
            () => Host.StartActivity(new Android.Content.Intent(Host, typeof(TidalPairingActivity))));
    }

    // Idle shows the button; a running scan shows its own status instead — pressing
    // Rescan while one is already going would just enqueue-with-Keep and do nothing,
    // which reads worse than not offering the button at all. A large library can take
    // several chained WorkManager runs to finish (see MusicScanWorker); the status line
    // tracks that automatically, the same way the Music tab used to.
    private View LibraryRow()
    {
        if (!library.HasFolder)
        {
            return PaperUi.Secondary(Host, "Choose a music folder in the Music tab first.");
        }

        return string.IsNullOrEmpty(library.Status)
            ? PaperUi.SecondaryButton(Host, "Rescan", () => KeyActs.Run(
                TapWatch.Action(ScoreKeyActions.Rescan, KeyActs.Local), () => _ = library.ScanAsync()))
            : PaperUi.Secondary(Host, library.Status);
    }

    // The Score card's board 7, above the pile's size: a pencil slider from Off to twelve seconds a second at a time,
    // then two ticks. Each saves as it changes; the group's quiet line follows once the finger lifts.
    private View CrossfadeRows()
    {
        var settings = MusicSettingsStore.Crossfade;
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.Label(Host, "Crossfade"));

        var where = PaperUi.Secondary(Host, CrossfadeWords.Slider(settings.Seconds));
        where.Gravity = GravityFlags.CenterHorizontal;
        var slider = new SeekBar(Host) { Max = CrossfadeSettings.Longest, Progress = settings.Seconds };
        slider.ProgressDrawable = new PencilTrack(Host, Tab.Hue);
        var thumb = new Android.Graphics.Drawables.GradientDrawable();
        thumb.SetShape(Android.Graphics.Drawables.ShapeType.Oval);
        thumb.SetColor(Tab.Hue);
        var dot = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        thumb.SetSize(dot, dot);
        slider.SetThumb(thumb);
        slider.SplitTrack = false;
        slider.ContentDescription = "Crossfade";
        slider.StateDescription = CrossfadeWords.Slider(settings.Seconds);
        slider.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));
        slider.ProgressChanged += (_, e) =>
        {
            var words = CrossfadeWords.Slider(e.Progress);
            where.Text = words;
            slider.StateDescription = words;
            MusicSettingsStore.Crossfade = MusicSettingsStore.Crossfade with { Seconds = e.Progress };
        };
        slider.StopTrackingTouch += (_, _) => Invalidate();
        column.AddView(slider, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var scale = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        scale.AddView(PaperUi.Secondary(Host, "Off"));
        scale.AddView(where, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        scale.AddView(PaperUi.Secondary(Host, CrossfadeSettings.Longest.ToString(CultureInfo.InvariantCulture)));
        scale.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        column.AddView(scale);

        column.AddView(TickRow("Play albums straight through",
            "No gap and no crossfade between songs of one album played in order",
            settings.AlbumsStraightThrough,
            on => MusicSettingsStore.Crossfade = MusicSettingsStore.Crossfade with { AlbumsStraightThrough = on }));
        column.AddView(TickRow("Crossfade podcasts",
            "Off, so an episode never talks over the next",
            settings.Podcasts,
            on => MusicSettingsStore.Crossfade = MusicSettingsStore.Crossfade with { Podcasts = on }));
        return column;
    }

    // A tick and its words, the row the target (§7): the title in the body, what it means under it.
    private View TickRow(string title, string note, bool picked, Action<bool> save)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        var vertical = PaperTheme.Dp(Host, DesignTokens.Space.X2);
        row.SetPadding(0, vertical, 0, vertical);
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));

        var tick = new Checkbox(Host) { ImportantForAccessibility = ImportantForAccessibility.No };
        tick.SetPicked(picked);
        var size = PaperTheme.Dp(Host, DesignTokens.Shape.CheckboxDp);
        row.AddView(tick, new LinearLayout.LayoutParams(size, size) { MarginEnd = PaperTheme.Dp(Host, DesignTokens.Space.X3) });

        var words = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Body(Host, title));
        words.AddView(PaperUi.Secondary(Host, note));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        row.Clickable = true;
        row.ContentDescription = title + ". " + note;
        row.StateDescription = picked ? "On" : "Off";
        var on = picked;
        row.Click += (_, _) =>
        {
            on = !on;
            tick.SetPicked(on);
            row.StateDescription = on ? "On" : "Off";
            save(on);
        };
        return row;
    }

    // Two counts, typed in rather than picked from a ladder: the owner knows the number
    // they want, and a list of rungs only ever offered a handful of them. Each is saved as
    // it is typed, clamped on the way in, for the same reason the vault passphrase is —
    // there is no Save on this screen, and leaving by a binder tab never blurs a field.
    private View StackSizeRow()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(CountRow("Songs and albums",
            MusicSettingsStore.FridayMusicCount, count => MusicSettingsStore.FridayMusicCount = count));
        column.AddView(CountRow("Podcast shows",
            MusicSettingsStore.FridayPodcastCount, count => MusicSettingsStore.FridayPodcastCount = count));
        column.AddView(PaperUi.Secondary(Host,
            $"How many of each the Friday crate holds, from {FridayStack.Smallest} to {FridayStack.Largest}. Zero leaves that kind out."));
        return column;
    }

    private View CountRow(string label, int inForce, Action<int> save)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));
        row.AddView(PaperUi.Body(Host, label),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var field = PaperUi.Field(Host, "0");
        field.InputType = InputTypes.ClassNumber;
        field.Text = inForce.ToString(CultureInfo.InvariantCulture);
        // A half-typed or cleared field is not a value: only a number that parses is saved,
        // and anything outside the range is held to it rather than refused.
        field.TextChanged += (_, _) =>
        {
            if (int.TryParse(field.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                save(FridayStack.Clamp(count));
            }
        };
        row.AddView(field, new LinearLayout.LayoutParams(PaperTheme.Dp(Host, CountFieldDp), ViewGroup.LayoutParams.WrapContent));
        return row;
    }

    private const int CountFieldDp = 96;

    private string? UpdateLine()
    {
        var status = new ScoreUpdateStatusStore(Host);
        if (status.LastRunUtc is not { } runUtc || status.LastSummary is not { } summary)
        {
            return null;
        }
        return $"Last checked {RelativeTime.Format(runUtc.ToLocalTime(), DateTime.Now)}: {summary}";
    }

    // The shape a working thing takes: what is true, and the way to change it.
    private View Settled(string state, string action, Action onAction)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));

        var text = PaperUi.Body(Host, state);
        text.SetSingleLine(true);
        text.Ellipsize = Android.Text.TextUtils.TruncateAt.Middle;
        row.AddView(text, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(PaperUi.QuietButton(Host, action, onAction));
        return row;
    }

    // The quiet foot line: which build is actually on the phone. The channel installs
    // silently and most updates change nothing visible, so without it "did that land?" has
    // no answer on the device.
    private LinearLayout.LayoutParams BuildLineParams()
    {
        var lp = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        lp.TopMargin = PaperTheme.Dp(Host, DesignTokens.Space.X8);
        return lp;
    }
}
