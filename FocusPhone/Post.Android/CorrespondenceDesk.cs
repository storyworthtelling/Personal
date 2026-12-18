using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Ui;
using Color = Android.Graphics.Color;

namespace Post;

/// <summary>
/// A correspondence opened on the desk (Phase 2 design, the owner's approved mock-up). The pieces lie on the owner's drawn
/// wood in the order they came, a pencilled day label on a slip before each day: a text is a postcard (a picture text half
/// picture, half words), a mail a letter or parcel with its subject, its first lines and "Read the whole letter", a call or
/// voicemail a manila envelope with how it went, its length and its transcript. Theirs lie to the left; the owner's own
/// postcards lie to the right, tinted. Each piece is signed and postmarked. <b>Nothing is lettered on the wood.</b>
/// </summary>
internal static class CorrespondenceDesk
{
    private static readonly Color Sent = Color.ParseColor(DesignTokens.Stationery.Sent);

    /// <summary>A day's pencilled label, on a small slip in the middle of the desk.</summary>
    public static View DayLabel(Context context, string day)
    {
        var holder = new FrameLayout(context);
        holder.SetPadding(0, Dp(context, DesignTokens.Space.X3), 0, Dp(context, DesignTokens.Space.X1));
        var label = PaperUi.Label(context, day);
        label.SetTextColor(PaperTheme.Ink);
        PaperUi.Headed(label);
        label.Background = MailboxDesk.Slip(context);
        label.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1), Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X1));
        holder.AddView(label, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.CenterHorizontal));
        return holder;
    }

    /// <summary>
    /// One piece. <paramref name="loadPicture"/> is asked for a picture postcard's picture and answers on any thread;
    /// <paramref name="picked"/> lays the selection band under a piece chosen in Choose mode.
    /// </summary>
    public static View Piece(Context context, CorrespondencePiece piece, bool picked, Action<Action<Bitmap?>>? loadPicture)
    {
        var holder = new FrameLayout(context);
        var near = Dp(context, DesignTokens.Space.X4);
        var far = Dp(context, DesignTokens.Stationery.PieceInsetDp);
        holder.SetPadding(piece.Outgoing ? far : near, Dp(context, DesignTokens.Space.X2), piece.Outgoing ? near : far, Dp(context, DesignTokens.Space.X2));
        if (picked)
        {
            holder.Background = PaperUi.Highlight(context, PaperTheme.PostMark);
        }

        var paper = new FrameLayout(context)
        {
            Background = piece.Outgoing && piece.Kind == PieceKind.Postcard ? Tinted(context) : MailboxDesk.Paper(context, piece.Kind),
        };
        var words = Words(context, piece);
        if (piece.HasPicture && loadPicture is not null)
        {
            paper.AddView(PictureAndWords(context, words, loadPicture), new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }
        else
        {
            words.SetPadding(Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X3),
                Dp(context, DesignTokens.Stationery.PostmarkWidthDp + DesignTokens.Space.X2), Dp(context, DesignTokens.Space.X3));
            paper.AddView(words, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }

        paper.AddView(new Postmark(context), new FrameLayout.LayoutParams(
            Dp(context, DesignTokens.Stationery.PostmarkWidthDp), Dp(context, DesignTokens.Stationery.PostmarkHeightDp),
            GravityFlags.Top | GravityFlags.End)
        {
            TopMargin = Dp(context, DesignTokens.Space.X1),
            RightMargin = Dp(context, DesignTokens.Space.X1),
        });
        holder.AddView(paper, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // One sentence for TalkBack in place of the parts.
        paper.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        holder.ContentDescription = Description(piece, picked);
        return holder;
    }

    private static LinearLayout Words(Context context, CorrespondencePiece piece)
    {
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        if (piece.Heading is { } heading)
        {
            var top = piece.Kind is PieceKind.Letter or PieceKind.Parcel ? PaperUi.Heading(context, heading) : PaperUi.Body(context, heading);
            if (piece.Kind == PieceKind.Envelope)
            {
                top.SetTypeface(PaperTheme.SansSemibold(context), TypefaceStyle.Normal);
            }
            column.AddView(top);
        }
        if (piece.Words.Length > 0)
        {
            column.AddView(piece.Kind == PieceKind.Envelope ? PaperUi.Secondary(context, piece.Words) : PaperUi.Body(context, piece.Words));
        }
        if (piece.ReadsOn)
        {
            var readOn = PaperUi.Label(context, "Read the whole letter");
            readOn.SetTextColor(PaperTheme.PostText);
            readOn.SetPadding(0, Dp(context, DesignTokens.Space.X1), 0, 0);
            column.AddView(readOn);
        }
        var signed = PaperUi.Secondary(context, $"{piece.From} · {piece.When}");
        signed.SetPadding(0, Dp(context, DesignTokens.Space.X2), 0, 0);
        column.AddView(signed);
        return column;
    }

    // A picture postcard: the picture on the left half, the words on the right.
    private static View PictureAndWords(Context context, LinearLayout words, Action<Action<Bitmap?>> loadPicture)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        var picture = new ImageView(context);
        picture.SetScaleType(ImageView.ScaleType.CenterCrop);
        picture.ImportantForAccessibility = ImportantForAccessibility.No;
        row.AddView(picture, new LinearLayout.LayoutParams(0, Dp(context, DesignTokens.Stationery.PictureHeightDp)) { Weight = 1 });
        loadPicture(bitmap =>
        {
            if (bitmap is not null)
            {
                picture.Post(() => picture.SetImageBitmap(bitmap));
            }
        });

        words.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Stationery.PostmarkHeightDp + DesignTokens.Space.X1),
            Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X2));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        return row;
    }

    private static string Description(CorrespondencePiece piece, bool picked)
    {
        var parts = new List<string>();
        if (picked)
        {
            parts.Add("Chosen.");
        }
        parts.Add($"{piece.From}, {piece.When}.");
        if (piece.HasPicture)
        {
            parts.Add("A picture.");
        }
        if (piece.Heading is { } heading)
        {
            parts.Add(heading + ".");
        }
        if (piece.Words.Length > 0)
        {
            parts.Add(piece.Words);
        }
        if (piece.ReadsOn)
        {
            parts.Add("Read the whole letter.");
        }
        return string.Join(' ', parts);
    }

    private static Android.Graphics.Drawables.Drawable Tinted(Context context) => MailboxDesk.Sheet(context, Sent, MailboxDesk.CardEdge);

    private static int Dp(Context context, int dp) => PaperTheme.Dp(context, dp);
}

/// <summary>An open correspondence's list over the desk: day labels and pieces.</summary>
internal sealed class CorrespondenceAdapter(IReadOnlyList<CorrespondenceLine> lines, Func<CorrespondenceLine, View> build)
    : BaseAdapter
{
    public override int Count => lines.Count;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override bool IsEnabled(int position) => lines[position].Piece is not null;

    public override bool AreAllItemsEnabled() => false;

    // Each piece is built fresh: pieces differ in shape too much to recycle, and a correspondence is a page, not a feed.
    public override View GetView(int position, View? convertView, ViewGroup? parent) => build(lines[position]);
}
