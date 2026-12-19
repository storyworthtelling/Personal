using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Time;

namespace Post;

/// <summary>
/// The Rolodex as the owner's approved mock-up draws it: a Most often row of paper tiles (their photo or initials and
/// name), then the address cards filed A to Z, each a paper card with the filed name and when they last wrote, the first
/// card of each letter carrying a thumb tab that steps across the cards letter by letter.
/// </summary>
internal static class RolodexDesk
{
    /// <summary>How many places across a card a thumb tab can take before it comes back to the left.</summary>
    public const int TabSlots = 6;

    /// <summary>The Most often row: up to four tiles sharing the width.</summary>
    public static View MostOften(Context context, IReadOnlyList<RolodexCard> cards, Func<RolodexCard, Bitmap?> photo, Action<RolodexCard> open)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        for (var index = 0; index < RolodexBook.MostOftenCount; index++)
        {
            var parameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent)
            {
                Weight = 1,
                LeftMargin = index == 0 ? 0 : Dp(context, DesignTokens.Space.X2),
            };
            if (index >= cards.Count)
            {
                row.AddView(new Space(context), parameters); // a short row keeps its tiles the same width
                continue;
            }
            row.AddView(Tile(context, cards[index], photo(cards[index]), open), parameters);
        }
        return row;
    }

    private static View Tile(Context context, RolodexCard card, Bitmap? photo, Action<RolodexCard> open)
    {
        var tile = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            Background = MailboxDesk.Slip(context),
            Clickable = true,
            ContentDescription = card.Name,
        };
        tile.SetGravity(GravityFlags.CenterHorizontal);
        tile.SetPadding(Dp(context, DesignTokens.Space.X1), Dp(context, DesignTokens.Space.X2),
            Dp(context, DesignTokens.Space.X1), Dp(context, DesignTokens.Space.X2));
        tile.Click += (_, _) => open(card);

        var side = Dp(context, DesignTokens.Stationery.AvatarDp);
        var avatar = MailboxDesk.Avatar(context, card.Name, card.IsGroup ? null : photo);
        avatar.ImportantForAccessibility = ImportantForAccessibility.No;
        tile.AddView(avatar, new LinearLayout.LayoutParams(side, side) { BottomMargin = Dp(context, DesignTokens.Space.X1) });

        var name = PaperUi.Secondary(context, card.Name);
        name.SetTextColor(PaperTheme.Ink);
        name.SetSingleLine(true);
        name.Ellipsize = TextUtils.TruncateAt.End;
        name.Gravity = GravityFlags.CenterHorizontal;
        name.ImportantForAccessibility = ImportantForAccessibility.No;
        tile.AddView(name, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        return tile;
    }

    /// <summary>
    /// One address card, with its thumb tab above it when it is the first of its letter. <paramref name="tabOrdinal"/>
    /// is the letter's place among the letters shown, which sets how far across the tab sits.
    /// </summary>
    public static View Card(Context context, RolodexCard card, int tabOrdinal, bool first, Action<RolodexCard> open)
    {
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        if (card.Tab is { } letter)
        {
            column.SetPadding(0, first ? 0 : Dp(context, DesignTokens.Space.X4), 0, 0);
            var tab = PaperUi.Label(context, letter);
            tab.SetTextColor(PaperTheme.PositiveMark);
            tab.Gravity = GravityFlags.Center;
            tab.Background = MailboxDesk.Slip(context);
            tab.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1),
                Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1));
            tab.ImportantForAccessibility = ImportantForAccessibility.No;
            column.AddView(tab, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                LeftMargin = Dp(context, DesignTokens.Space.X3) + RolodexBook.TabSlot(tabOrdinal, TabSlots) * Dp(context, DesignTokens.Space.X8),
            });
        }

        var paper = new LinearLayout(context)
        {
            Orientation = Orientation.Horizontal,
            Background = MailboxDesk.Slip(context),
            Clickable = true,
        };
        paper.SetGravity(GravityFlags.CenterVertical);
        paper.SetMinimumHeight(Dp(context, DesignTokens.Shape.TouchTargetDp));
        paper.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X2),
            Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X2));
        paper.Click += (_, _) => open(card);

        var name = PaperUi.Body(context, card.Filed);
        name.SetTypeface(PaperTheme.SerifSemibold(context), TypefaceStyle.Normal);
        name.SetSingleLine(true);
        name.Ellipsize = TextUtils.TruncateAt.End;
        paper.AddView(name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var when = card.Last is { } last ? RelativeTime.Format(last.LocalDateTime, DateTime.Now) : null;
        if (when is not null)
        {
            paper.AddView(PaperUi.Secondary(context, when), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { LeftMargin = Dp(context, DesignTokens.Space.X2) });
        }

        // One sentence for TalkBack: the name as it is said, and when they last wrote.
        name.ImportantForAccessibility = ImportantForAccessibility.No;
        paper.ContentDescription = when is null ? card.Name : $"{card.Name}, {when}";
        // The cards of one letter lie edge to edge, as in a card file, and a card sits on its tab's foot.
        column.AddView(paper, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = -Dp(context, DesignTokens.Shape.HairlineDp),
        });
        return column;
    }

    /// <summary>
    /// A person's card, as the approved mock-up draws it: the letter's tab, then the paper with their photo or initials,
    /// the filed name, when they last wrote and the way into the correspondence, a rule, the ruled lines (the groups
    /// line's names open each group) and a row of the ways to reach them.
    /// </summary>
    public static View Face(
        Context context, RolodexCardFace face, string name, Bitmap? photo,
        Action<string> openThread, Action<CardReach> reach)
    {
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var tab = PaperUi.Label(context, face.Tab);
        tab.SetTextColor(PaperTheme.PositiveMark);
        tab.Gravity = GravityFlags.Center;
        tab.Background = MailboxDesk.Slip(context);
        tab.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1),
            Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1));
        tab.ImportantForAccessibility = ImportantForAccessibility.No;
        column.AddView(tab, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            LeftMargin = Dp(context, DesignTokens.Space.X12) + Dp(context, DesignTokens.Space.X8),
        });

        var paper = new LinearLayout(context) { Orientation = Orientation.Vertical, Background = MailboxDesk.Slip(context) };
        paper.SetPadding(Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X4),
            Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X3));
        column.AddView(paper, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = -Dp(context, DesignTokens.Shape.HairlineDp),
        });

        var head = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        head.SetGravity(GravityFlags.CenterVertical);
        var side = Dp(context, DesignTokens.Space.X12) + Dp(context, DesignTokens.Space.X2);
        var avatar = MailboxDesk.Avatar(context, name, photo);
        avatar.ImportantForAccessibility = ImportantForAccessibility.No;
        head.AddView(avatar, new LinearLayout.LayoutParams(side, side) { RightMargin = Dp(context, DesignTokens.Space.X3) });

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var filed = PaperUi.Title(context, face.Filed);
        filed.ContentDescription = name;
        PaperUi.Headed(filed);
        words.AddView(filed);
        var wrote = PaperUi.Secondary(context, face.Wrote);
        if (face.OpenThread is { } thread)
        {
            const string open = "Open the correspondence";
            wrote.TextFormatted = Linked($"{face.Wrote} · {open}", [(face.Wrote.Length + 3, open.Length, () => openThread(thread))]);
            wrote.MovementMethod = new LinkText.TapOnlyMethod();
        }
        words.AddView(wrote);
        head.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        paper.AddView(head);

        paper.AddView(Rule(context, PaperTheme.InkSoft), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, Dp(context, DesignTokens.Shape.HairlineDp))
        {
            TopMargin = Dp(context, DesignTokens.Space.X3),
        });

        for (var index = 0; index < face.Lines.Count; index++)
        {
            var line = face.Lines[index];
            var text = line.Kind == CardLineKind.Birthday ? PaperUi.Secondary(context, line.Words) : PaperUi.Body(context, line.Words);
            text.SetPadding(0, Dp(context, DesignTokens.Space.X1), 0, Dp(context, DesignTokens.Space.X1));
            text.SetTextIsSelectable(line.Kind is CardLineKind.Phone or CardLineKind.Email);
            if (line.Kind == CardLineKind.Groups)
            {
                var spans = new List<(int Start, int Length, Action Open)>();
                var at = "Groups: ".Length;
                foreach (var group in line.Groups)
                {
                    var key = group.ThreadKey;
                    spans.Add((at, group.Title.Length, () => openThread(key)));
                    at += group.Title.Length + ", ".Length;
                }
                text.TextFormatted = Linked(line.Words, spans);
                text.MovementMethod = new LinkText.TapOnlyMethod();
            }
            paper.AddView(text);
            if (index < face.Lines.Count - 1)
            {
                paper.AddView(Rule(context, PaperTheme.Hairline), new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent, Dp(context, DesignTokens.Shape.HairlineDp)));
            }
        }

        if (face.Reach.Count > 0)
        {
            var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
            for (var index = 0; index < face.Reach.Count; index++)
            {
                var way = face.Reach[index];
                row.AddView(PaperUi.SecondaryButton(context, Words(way), () => reach(way)),
                    new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent)
                    {
                        Weight = 1,
                        LeftMargin = index == 0 ? 0 : Dp(context, DesignTokens.Space.X2),
                    });
            }
            paper.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = Dp(context, DesignTokens.Space.X3),
            });
        }
        return column;
    }

    private static string Words(CardReach way) => way switch
    {
        CardReach.Call => "Call",
        CardReach.Text => "Text",
        _ => "Email",
    };

    private static View Rule(Context context, Color colour)
    {
        var rule = new View(context);
        rule.SetBackgroundColor(colour);
        return rule;
    }

    // The mock-up's links: underlined in the Rolodex's ink, each calling back rather than opening anything itself.
    private static ISpanned Linked(string text, IReadOnlyList<(int Start, int Length, Action Open)> links)
    {
        var spannable = new SpannableString(text);
        foreach (var (start, length, open) in links)
        {
            spannable.SetSpan(new CardLink(open), start, start + length, SpanTypes.ExclusiveExclusive);
        }
        return spannable;
    }

    private sealed class CardLink(Action open) : Android.Text.Style.ClickableSpan
    {
        public override void OnClick(View widget) => open();

        public override void UpdateDrawState(TextPaint ds)
        {
            base.UpdateDrawState(ds);
            ds.Color = PaperTheme.PositiveMark;
            ds.UnderlineText = true;
            ds.FakeBoldText = true;
        }
    }

    private static int Dp(Context context, int dp) => PaperTheme.Dp(context, dp);
}

/// <summary>The Rolodex's cards, each built fresh with its tab's place among the letters shown.</summary>
internal sealed class RolodexAdapter(IReadOnlyList<RolodexCard> cards, Func<RolodexCard, int, bool, View> build) : BaseAdapter
{
    private readonly int[] ordinals = Ordinals(cards);

    public override int Count => cards.Count;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override bool IsEnabled(int position) => false;

    public override View GetView(int position, View? convertView, ViewGroup? parent) =>
        build(cards[position], ordinals[position], position == 0);

    private static int[] Ordinals(IReadOnlyList<RolodexCard> cards)
    {
        var ordinals = new int[cards.Count];
        var letter = -1;
        for (var index = 0; index < cards.Count; index++)
        {
            if (cards[index].Tab is not null)
            {
                letter++;
            }
            ordinals[index] = Math.Max(letter, 0);
        }
        return ordinals;
    }
}
