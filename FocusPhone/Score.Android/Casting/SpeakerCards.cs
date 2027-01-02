using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Codex.Domain.Design;
using Codex.Infrastructure.Casting;
using Codex.Ui;
using Storyworthtelling.Cast;
using Storyworthtelling.Materials;

namespace Score;

/// <summary>Where the sound is, pencilled at the right of Playing's "From" line (the approved boards 1 and 3). A room's name stays out of the log.</summary>
internal sealed class WhereChip : TextView, ITapNamed
{
    private readonly Color hue;

    public WhereChip(Context context, Color hue, Action open) : base(context)
    {
        this.hue = hue;
        Typeface = PaperTheme.SansSemibold(context);
        SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Label);
        SetTextColor(PaperTheme.Ink);
        SetMaxLines(1);
        Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        SetMaxWidth(PaperTheme.Dp(context, 200));
        Gravity = GravityFlags.CenterVertical;
        SetMinHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));
        var side = PaperTheme.Dp(context, DesignTokens.Space.X2);
        SetPadding(side, 0, side, 0);
        CompoundDrawablePadding = PaperTheme.Dp(context, DesignTokens.Space.X1);
        Clickable = true;
        Click += (_, _) => open();
        Show();
    }

    public string? TapName => "where it plays"; // not copy: a log line

    public void Show()
    {
        var on = Speakers.Current;
        var asked = Speakers.Connecting;
        Text = asked is not null ? $"Asking {asked.Name}" : on?.Name ?? SpeakerWords.ThisPhone;
        ContentDescription = asked is not null ? Text : $"Playing on {on?.Name ?? "this phone"}. Choose where.";
        Background = PaperUi.FilterChip(Context!, on is null ? PaperTheme.InkMuted : hue, hue, on is not null);
        SetCompoundDrawables(SpeakerCards.Glyph(Context!, (asked ?? on)?.Kind), null, null, null);
    }
}

/// <summary>Score's cards for the speakers: where to play, and how loud (the approved boards 2 and 4), and its two notices.</summary>
internal static class SpeakerCards
{
    /// <summary>On the phone, where to play; on a speaker, how loud and where next.</summary>
    public static void Open(Activity host, FrameLayout overlay, Color hue)
    {
        if (Speakers.Current is { } speaker)
        {
            ShowVolume(host, overlay, speaker, hue);
        }
        else
        {
            Choose(host, overlay, hue);
        }
    }

    public static Drawable Glyph(Context context, SpeakerKind? kind)
    {
        var drawable = new PencilGlyphDrawable(context, kind switch
        {
            null => TabGlyphs.Phone,
            SpeakerKind.Group => TabGlyphs.Loudspeakers,
            SpeakerKind.Display => TabGlyphs.Display,
            SpeakerKind.Television => TabGlyphs.Television,
            _ => TabGlyphs.Loudspeaker,
        });
        var side = PaperTheme.Dp(context, DesignTokens.Space.X6);
        drawable.SetBounds(0, 0, side, side);
        return drawable;
    }

    private static void Choose(Activity host, FrameLayout overlay, Color hue)
    {
        var list = new LinearLayout(host) { Orientation = Orientation.Vertical };
        Fill();
        Speakers.Changed += Fill;
        list.ViewDetachedFromWindow += (_, _) =>
        {
            Speakers.Changed -= Fill;
            Speakers.StopLooking();
        };
        Speakers.Look(host);
        ActionCard.ShowBody(host, overlay, "Play on", "What’s on moves there and keeps its place", list);

        void Fill()
        {
            list.RemoveAllViews();
            var on = Speakers.Current;
            list.AddView(Row(host, null, SpeakerWords.ThisPhone, "And the headphones it’s using", on is null, hue, () => Pick(() => Speakers.ComeHome(play: true))));
            Section("Groups", Speakers.Found.Where(speaker => speaker.Kind == SpeakerKind.Group), on);
            Section("Speakers and screens", Speakers.Found.Where(speaker => speaker.Kind != SpeakerKind.Group), on);
            if (Speakers.Found.Count == 0)
            {
                list.AddView(PaperUi.StatusLine(host, "Looking for speakers on your Wi-Fi."));
            }
        }

        void Section(string name, IEnumerable<Speaker> speakers, Speaker? on)
        {
            var all = speakers.ToList();
            if (all.Count == 0)
            {
                return;
            }

            var heading = PaperUi.Heading(host, name);
            heading.SetPadding(0, PaperTheme.Dp(host, DesignTokens.Space.X3), 0, PaperTheme.Dp(host, DesignTokens.Space.X1));
            list.AddView(heading);
            foreach (var speaker in all)
            {
                list.AddView(Row(host, speaker.Kind, speaker.Name, SpeakerWords.Detail(speaker, Speakers.Groups.GetValueOrDefault(speaker.Id)),
                    speaker.Id == on?.Id, hue, () => Pick(() => Speakers.PlayOn(host, speaker))));
            }
        }

        void Pick(Action act)
        {
            ActionCard.Dismiss(overlay);
            act();
        }
    }

    private static void ShowVolume(Activity host, FrameLayout overlay, Speaker speaker, Color hue)
    {
        var group = speaker.Kind == SpeakerKind.Group;
        var body = new LinearLayout(host) { Orientation = Orientation.Vertical };
        body.AddView(Slider(host, group ? "All of them" : "How loud", Speakers.Volume / (double)SpeakerStage.VolumeSteps, hue,
            level => Speakers.SetVolume((int)Math.Round(level * SpeakerStage.VolumeSteps))));
        var rooms = new LinearLayout(host) { Orientation = Orientation.Vertical };
        body.AddView(rooms);
        body.AddView(Row(host, null, "Play somewhere else", null, false, hue, () => Choose(host, overlay, hue), icon: false));
        body.AddView(Row(host, null, "Bring it back to this phone", null, false, hue, () =>
        {
            ActionCard.Dismiss(overlay);
            Speakers.ComeHome(play: true);
        }, icon: false));

        if (group)
        {
            Speakers.Look(host); // each room is asked for itself, so its own address is wanted
            body.ViewDetachedFromWindow += (_, _) => Speakers.StopLooking();
            _ = FillRoomsAsync(host, rooms, hue);
        }

        ActionCard.ShowBody(host, overlay, speaker.Name, SpeakerWords.Detail(speaker, Speakers.Groups.GetValueOrDefault(speaker.Id)), body);
    }

    private static async Task FillRoomsAsync(Activity host, LinearLayout rooms, Color hue)
    {
        foreach (var member in await Speakers.MembersAsync())
        {
            rooms.AddView(Slider(host, member.Name, member.Volume, hue, level => Speakers.SetVolume(member, level)));
        }
    }

    /// <summary>A speaker that isn't playing what it was asked to, or null.</summary>
    /// <param name="playHere">Plays what is waiting on this phone.</param>
    public static DogEar.Notice? Trouble(Activity host, Action playHere)
    {
        if (Speakers.Notice is not { } notice)
        {
            return null;
        }

        var (headline, detail) = SpeakerWords.Trouble(notice.Trouble, notice.Speaker, notice.Song, notice.At);
        var again = new DogEar.NoticeAct(SpeakerWords.TryAgain(notice.Speaker),
            () => Speakers.PlayOn(host, notice.Speaker, play: notice.Song is not null));
        return notice.Song is null
            ? new DogEar.Notice(headline, detail, DogEar.Hues.Problem, again.Label, again.OnAction)
            : new DogEar.Notice(headline, detail, DogEar.Hues.Problem, "Play it here", () =>
            {
                Speakers.Forget();
                playHere();
            }, Also: [again]);
    }

    /// <summary>The streamed songs the speaker stepped past, counted once, or null.</summary>
    public static DogEar.Notice? PassedOver(Activity host, FrameLayout overlay)
    {
        if (Speakers.Passed is not { } passed)
        {
            return null;
        }

        var (headline, detail) = SpeakerWords.PassedOver(passed.Titles.Count, passed.Speaker.Name, StreamingService.Current.Name);
        return new DogEar.Notice(headline, detail, DogEar.Hues.Caution, "Show which",
            () => ActionCard.ShowText(host, overlay, headline, string.Join("\n", passed.Titles)));
    }

    private static View Row(
        Context context, SpeakerKind? kind, string name, string? detail, bool here, Color hue, Action act, bool icon = true)
    {
        var row = new RoomRow(context) { Orientation = Orientation.Horizontal, Clickable = true };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));
        var side = PaperTheme.Dp(context, DesignTokens.Space.X1);
        row.SetPadding(0, side, 0, side);
        if (icon)
        {
            var picture = new ImageView(context) { ImportantForAccessibility = ImportantForAccessibility.No };
            picture.SetImageDrawable(Glyph(context, kind));
            row.AddView(picture, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                MarginEnd = PaperTheme.Dp(context, DesignTokens.Space.X3),
            });
        }

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Body(context, name));
        if (detail is not null)
        {
            words.AddView(PaperUi.Secondary(context, detail));
        }

        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        if (here)
        {
            var tag = PaperUi.Label(context, "Playing here");
            tag.SetTextColor(PaperTheme.Ink);
            tag.Background = PaperUi.Highlight(context, hue);
            tag.SetPadding(PaperTheme.Dp(context, DesignTokens.Space.X2), side, PaperTheme.Dp(context, DesignTokens.Space.X2), side);
            row.AddView(tag);
        }

        row.Click += (_, _) => act();
        return row;
    }

    private static View Slider(Context context, string name, double level, Color hue, Action<double> set)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(PaperUi.Body(context, name), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var bar = new SeekBar(context) { Max = SpeakerStage.VolumeSteps };
        bar.ProgressDrawable = new PencilTrack(context, hue);
        var thumb = new GradientDrawable();
        thumb.SetShape(ShapeType.Oval);
        thumb.SetColor(hue);
        var dot = PaperTheme.Dp(context, DesignTokens.Space.X3);
        thumb.SetSize(dot, dot);
        bar.SetThumb(thumb);
        bar.SplitTrack = false;
        bar.Progress = (int)Math.Round(level * SpeakerStage.VolumeSteps);
        bar.ContentDescription = $"How loud: {name}";
        bar.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));
        bar.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
            {
                set(e.Progress / (double)SpeakerStage.VolumeSteps);
            }
        };
        row.AddView(bar, new LinearLayout.LayoutParams(0, PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp)) { Weight = 2 });
        return row;
    }

    private sealed class RoomRow(Context context) : LinearLayout(context), ITapNamed
    {
        public string? TapName => "speaker row"; // not copy: a log line
    }
}
