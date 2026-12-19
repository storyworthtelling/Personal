using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

namespace Post;

/// <summary>
/// Filed's results as the owner's approved mock-up draws them: each is the piece itself on its own paper, stamped with
/// the day it was filed beside its postmark, the sender's photo or initials to its left, and under it a pencilled note on
/// why it matched and Put back. The mock-up sets the note in italics; it is set in the soft ink instead, because Serif
/// Italic keeps its one role, the empty state (DESIGN.md §4, the owner's ruling).
/// </summary>
internal static class FiledDesk
{
    /// <summary>
    /// One result. <paramref name="open"/> answers a tap on the piece; <paramref name="putBack"/> answers Put back.
    /// </summary>
    public static View Result(Context context, FiledCard card, string who, Bitmap? photo, Action open, Action putBack)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetPadding(0, Dp(context, DesignTokens.Space.X2), 0, Dp(context, DesignTokens.Space.X3));

        var avatar = MailboxDesk.Avatar(context, who, photo);
        avatar.ImportantForAccessibility = ImportantForAccessibility.No;
        var side = Dp(context, DesignTokens.Stationery.AvatarDp);
        row.AddView(avatar, new LinearLayout.LayoutParams(side, side) { RightMargin = Dp(context, DesignTokens.Space.X2) });

        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        column.AddView(Piece(context, card, open), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        column.AddView(Foot(context, card, who, putBack), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        row.AddView(column, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        return row;
    }

    // The piece on its paper, with the stamp and the postmark at its top right and the words clear of both.
    private static View Piece(Context context, FiledCard card, Action open)
    {
        var paper = new FrameLayout(context) { Background = MailboxDesk.Paper(context, card.Kind), Clickable = true };
        paper.Click += (_, _) => open();

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        words.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Stationery.PostmarkHeightDp + DesignTokens.Space.X2),
            Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X3));
        if (card.Heading is { } heading)
        {
            var top = card.Kind is PieceKind.Letter or PieceKind.Parcel ? PaperUi.Heading(context, heading) : PaperUi.Body(context, heading);
            if (card.Kind == PieceKind.Envelope)
            {
                top.SetTypeface(PaperTheme.SansSemibold(context), TypefaceStyle.Normal);
            }
            words.AddView(top);
        }
        if (card.Words.Length > 0)
        {
            words.AddView(PaperUi.Body(context, card.Words));
        }
        words.AddView(PaperUi.Secondary(context, card.Signed));
        paper.AddView(words, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var marks = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        marks.SetGravity(GravityFlags.CenterVertical);
        marks.AddView(Stamp(context, card.Stamp), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        marks.AddView(new Postmark(context), new LinearLayout.LayoutParams(
            Dp(context, DesignTokens.Stationery.PostmarkWidthDp), Dp(context, DesignTokens.Stationery.PostmarkHeightDp)));
        paper.AddView(marks, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.End)
        {
            TopMargin = Dp(context, DesignTokens.Space.X1),
            RightMargin = Dp(context, DesignTokens.Space.X1),
        });

        // One sentence for TalkBack in place of the parts.
        words.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        marks.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        paper.ContentDescription = string.Join(' ', new[] { card.Heading, card.Words, card.Signed, card.Stamp }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part!.TrimEnd('.') + "."));
        return paper;
    }

    // "Filed Nov 30", struck in the Filed tab's ink inside a pencilled box, a little askew.
    internal static View Stamp(Context context, string words)
    {
        var stamp = PaperUi.Label(context, words);
        stamp.SetTextColor(PaperTheme.CautionMark);
        stamp.Background = new PencilOutlineDrawable(
            PaperTheme.CautionMark, null, DesignTokens.Stationery.RadiusDp, DesignTokens.Shape.HairlineDp * 2,
            context.Resources!.DisplayMetrics!.Density);
        stamp.SetPadding(Dp(context, DesignTokens.Space.X1), 0, Dp(context, DesignTokens.Space.X1), 0);
        stamp.Rotation = DesignTokens.Stationery.FiledStampTurnDegrees;
        return stamp;
    }

    // The pencilled note on why it matched, and Put back.
    private static View Foot(Context context, FiledCard card, string who, Action putBack)
    {
        var foot = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        foot.SetGravity(GravityFlags.CenterVertical);
        var note = PaperUi.Secondary(context, card.Matched);
        foot.AddView(note, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var back = PaperUi.QuietButton(context, "Put back", putBack);
        back.SetTextColor(PaperTheme.PostText);
        back.PaintFlags |= PaintFlags.UnderlineText;
        back.ContentDescription = $"Put back {who}’s piece in the Mailbox";
        back.SetMinimumHeight(Dp(context, DesignTokens.Shape.TouchTargetDp));
        foot.AddView(back, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        return foot;
    }

    private static int Dp(Context context, int dp) => PaperTheme.Dp(context, dp);
}

/// <summary>Filed's results, each built fresh: a search shows five at a time, so there is nothing worth recycling.</summary>
internal sealed class FiledAdapter(IReadOnlyList<FiledCard> cards, Func<FiledCard, View> build) : BaseAdapter
{
    public override int Count => cards.Count;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override bool IsEnabled(int position) => false;

    public override View GetView(int position, View? convertView, ViewGroup? parent) => build(cards[position]);
}
