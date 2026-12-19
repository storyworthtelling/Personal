using System.Collections.Concurrent;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Codex.Domain.Calls;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Materials;
using Storyworthtelling.Materials.Android;
using Storyworthtelling.Time;
using Color = Android.Graphics.Color;

namespace Post;

/// <summary>
/// The Mailbox as bundles on the desk (Phase 2 design, the owner's approved mock-up 1). The ground under the list is the
/// owner's own drawn wood (Folio's desk tile, linked into this head), and each correspondence lies on it as a bundle of
/// stationery tied with twine (the approved twine mock-up, Dec 2026): the newest piece on top, its return address at
/// the upper left (their photo or initials and their name, wrapping to three lines), the kinds waiting, when the newest
/// came and the postmark along the same line, then the twine across, then the piece in full; the corners of up to two
/// older pieces behind. People come first; businesses and
/// lists lie below in a quieter pile, one line each. <b>Nothing is lettered on the wood</b>: every word lies on paper.
/// </summary>
internal static class MailboxDesk
{
    public static readonly Color Card = Color.ParseColor(DesignTokens.Stationery.Card);
    public static readonly Color CardEdge = Color.ParseColor(DesignTokens.Stationery.CardEdge);
    private static readonly Color Manila = Color.ParseColor(DesignTokens.Stationery.Manila);
    private static readonly Color ManilaEdge = Color.ParseColor(DesignTokens.Stationery.ManilaEdge);
    private static readonly Color Kraft = Color.ParseColor(DesignTokens.Stationery.Kraft);
    private static readonly Color KraftEdge = Color.ParseColor(DesignTokens.Stationery.KraftEdge);

    /// <summary>A piece of stationery of a kind: its paper and edge, grained, nearly square.</summary>
    public static Drawable Paper(Context context, PieceKind kind)
    {
        var (fill, edge) = kind switch
        {
            PieceKind.Envelope => (Manila, ManilaEdge),
            PieceKind.Parcel => (Kraft, KraftEdge),
            _ => (Card, CardEdge),
        };
        return Sheet(context, fill, edge);
    }

    /// <summary>A plain paper slip: the empty Mailbox's line and the businesses pile's label lie on one.</summary>
    public static Drawable Slip(Context context) => Sheet(context, Card, CardEdge);

    /// <summary>A sheet of any paper, grained, nearly square.</summary>
    public static Drawable Sheet(Context context, Color fill, Color edge) =>
        new PaperCardDrawable(fill, true, edge, DesignTokens.Stationery.RadiusDp, DesignTokens.Shape.HairlineDp, 0, Density(context));

    /// <summary>One bundle: older corners behind, then the top piece, tied.</summary>
    public static View Bundle(Context context, MailboxBundle bundle, string name, Bitmap? photo, string when)
    {
        var frame = new FrameLayout(context);
        var gap = Dp(context, DesignTokens.Space.X2);
        frame.SetPadding(Dp(context, DesignTokens.Space.X4), gap, Dp(context, DesignTokens.Space.X4), gap);
        frame.SetClipChildren(false);
        frame.SetClipToPadding(false);

        // The corners of older pieces, turned a little either way, peeking out under the top one.
        for (var corner = bundle.CornersBehind; corner >= 1; corner--)
        {
            var behind = new View(context) { Background = Paper(context, bundle.Marks.Count > corner ? bundle.Marks[corner] : bundle.Top.Kind) };
            behind.Rotation = corner % 2 == 1 ? DesignTokens.Stationery.CornerTurnDegrees : -DesignTokens.Stationery.CornerTurnDegrees;
            behind.ImportantForAccessibility = ImportantForAccessibility.No;
            var offset = Dp(context, DesignTokens.Space.X1) * corner;
            frame.AddView(behind, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
            {
                LeftMargin = offset,
                TopMargin = offset,
                RightMargin = -offset,
                BottomMargin = -offset,
            });
        }

        var front = new LinearLayout(context) { Orientation = Orientation.Vertical };
        front.SetClipChildren(false);
        front.AddView(Piece(context, bundle, name, photo, when),
            new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        frame.AddView(front, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // One sentence for TalkBack in place of the parts.
        front.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        frame.ContentDescription = bundle.Top.From is { } from
            ? $"{name}, {when}. {from}: {bundle.Top.Words}"
            : $"{name}, {when}. {bundle.Top.Words}";
        return frame;
    }

    /// <summary>The quieter pile's label, on its own slip.</summary>
    public static View PileLabel(Context context)
    {
        var holder = new FrameLayout(context);
        holder.SetPadding(Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X4), 0, Dp(context, DesignTokens.Space.X1));
        var label = PaperUi.Label(context, "Businesses and lists");
        PaperUi.Headed(label);
        label.Background = Slip(context);
        label.SetPadding(Dp(context, DesignTokens.Space.X2), Dp(context, DesignTokens.Space.X1), Dp(context, DesignTokens.Space.X2), Dp(context, DesignTokens.Space.X1));
        holder.AddView(label, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        return holder;
    }

    /// <summary>A business or list in the quieter pile: one line of name, subject and when, on a slip of its paper.</summary>
    public static View BusinessLine(Context context, MailboxBundle bundle, string name, string when)
    {
        var holder = new FrameLayout(context);
        holder.SetPadding(Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X1), Dp(context, DesignTokens.Space.X4), Dp(context, DesignTokens.Space.X1));

        var line = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        line.SetGravity(GravityFlags.CenterVertical);
        line.Background = Paper(context, bundle.Top.Kind);
        line.SetPadding(Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X2), Dp(context, DesignTokens.Space.X3), Dp(context, DesignTokens.Space.X2));
        line.SetMinimumHeight(Dp(context, DesignTokens.Shape.TouchTargetDp));

        var who = PaperUi.Body(context, name);
        who.SetTypeface(PaperTheme.SansSemibold(context), TypefaceStyle.Normal);
        who.SetSingleLine(true);
        who.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        line.AddView(who, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            RightMargin = Dp(context, DesignTokens.Space.X2),
        });

        var subject = PaperUi.Secondary(context, bundle.Top.Words);
        subject.SetSingleLine(true);
        subject.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        line.AddView(subject, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        line.AddView(PaperUi.Secondary(context, when), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            LeftMargin = Dp(context, DesignTokens.Space.X2),
        });

        holder.AddView(line, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        line.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        holder.ContentDescription = $"{name}, {when}. {bundle.Top.Words}";
        return holder;
    }

    /// <summary>When the newest piece came, the suite's relative time.</summary>
    public static string When(DateTimeOffset newest) => RelativeTime.Format(newest.LocalDateTime, DateTime.Now);

    // The top piece: its return address, the twine across under it, then the piece itself.
    private static View Piece(Context context, MailboxBundle bundle, string name, Bitmap? photo, string when)
    {
        var piece = bundle.Top;
        var frame = new FrameLayout(context) { Background = Paper(context, piece.Kind) };
        frame.SetClipChildren(false);
        var column = new LinearLayout(context) { Orientation = Orientation.Vertical };
        column.SetClipChildren(false);
        var side = Dp(context, DesignTokens.Space.X4);
        column.SetPadding(side, Dp(context, DesignTokens.Space.X3), side, side);

        column.AddView(ReturnAddress(context, bundle, name, photo, when),
            new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // Past both edges of the piece, the corners behind included, as string round a bundle is.
        var past = side + Dp(context, DesignTokens.Space.X4);
        column.AddView(new TwineView(context, name), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, Dp(context, DesignTokens.Stationery.TwineGapDp))
        {
            LeftMargin = -past,
            RightMargin = -past,
        });

        if (piece.From is { } from)
        {
            column.AddView(PaperUi.Label(context, from));
        }
        column.AddView(PaperUi.Body(context, piece.Words));
        frame.AddView(column, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        return frame;
    }

    // The return address along the piece's top: photo or initials, the name (three lines at most), the kinds waiting,
    // when, and the postmark, all small.
    private static View ReturnAddress(Context context, MailboxBundle bundle, string name, Bitmap? photo, string when)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);

        var avatar = Dp(context, DesignTokens.Stationery.ReturnAvatarDp);
        row.AddView(Avatar(context, name, photo, DesignTokens.Stationery.ReturnAvatarDp), new LinearLayout.LayoutParams(avatar, avatar)
        {
            RightMargin = Dp(context, DesignTokens.Space.X2),
        });

        var title = PaperUi.Label(context, name);
        title.Typeface = PaperTheme.SerifSemibold(context);
        title.SetTextColor(PaperTheme.Ink);
        title.SetMaxLines(3);
        title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        row.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var mark = Dp(context, DesignTokens.Stationery.ReturnMarkDp);
        foreach (var kind in bundle.Marks)
        {
            var glyph = new ImageView(context);
            glyph.SetImageDrawable(new PencilGlyphDrawable(context, Glyph(kind)) { Ink = PaperTheme.InkSoft });
            row.AddView(glyph, new LinearLayout.LayoutParams(mark, mark) { LeftMargin = Dp(context, DesignTokens.Space.X1) });
        }

        row.AddView(PaperUi.Label(context, when), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            LeftMargin = Dp(context, DesignTokens.Space.X1),
        });

        row.AddView(new Postmark(context), new LinearLayout.LayoutParams(
            Dp(context, DesignTokens.Stationery.ReturnPostmarkWidthDp), Dp(context, DesignTokens.Stationery.ReturnPostmarkHeightDp))
        {
            LeftMargin = Dp(context, DesignTokens.Space.X1),
        });
        return row;
    }

    /// <summary>Their photo cut round, or their initials on a round card.</summary>
    public static View Avatar(Context context, string name, Bitmap? photo, int sizeDp = DesignTokens.Stationery.AvatarDp)
    {
        if (photo is not null)
        {
            var picture = new ImageView(context);
            picture.SetImageDrawable(new RoundPhoto(photo));
            picture.ImportantForAccessibility = ImportantForAccessibility.No;
            return picture;
        }

        var initials = PaperUi.Label(context, CallerBrief.Initials(name));
        initials.Gravity = GravityFlags.Center;
        initials.SetTextColor(PaperTheme.Ink);
        if (sizeDp < DesignTokens.Stationery.AvatarDp)
        {
            initials.SetTextSize(Android.Util.ComplexUnitType.Px, Dp(context, sizeDp) / 2f); // fits its smaller card
        }
        initials.Background = new PaperCardDrawable(Card, true, CardEdge, sizeDp / 2, DesignTokens.Shape.HairlineDp, 0, Density(context));
        return initials;
    }

    private static string Glyph(PieceKind kind) => kind switch
    {
        PieceKind.Postcard => TabGlyphs.Postcard,
        PieceKind.Envelope => TabGlyphs.Envelope,
        PieceKind.Parcel => TabGlyphs.Parcel,
        _ => TabGlyphs.Letter,
    };

    private static float Density(Context context) => context.Resources!.DisplayMetrics!.Density;

    private static int Dp(Context context, int dp) => PaperTheme.Dp(context, dp);

    /// <summary>A contact's photo, cut round.</summary>
    private sealed class RoundPhoto(Bitmap photo) : Drawable
    {
        // The photo is cut to the circle its own box makes.
        private readonly Paint paint = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);

        public override void Draw(Canvas canvas)
        {
            var box = Bounds;
            var shader = new BitmapShader(photo, Shader.TileMode.Clamp!, Shader.TileMode.Clamp!);
            var scale = Math.Max(box.Width() / (float)photo.Width, box.Height() / (float)photo.Height);
            var matrix = new Matrix();
            matrix.SetScale(scale, scale);
            matrix.PostTranslate(box.Left + (box.Width() - photo.Width * scale) / 2f, box.Top + (box.Height() - photo.Height * scale) / 2f);
            shader.SetLocalMatrix(matrix);
            paint.SetShader(shader);
            canvas.DrawCircle(box.ExactCenterX(), box.ExactCenterY(), Math.Min(box.Width(), box.Height()) / 2f, paint);
        }

        public override void SetAlpha(int alpha) => paint.Alpha = alpha;

        public override void SetColorFilter(ColorFilter? colorFilter) => paint.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
        public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
    }
}

/// <summary>
/// The twine across a bundle (the approved twine mock-up, Dec 2026): a two-ply string drawn in colored pencil along
/// <see cref="Twine.Path"/>, knotted where <see cref="Twine.Knot"/> says, its two ends hanging from the knot.
/// Decoration only.
/// </summary>
internal sealed class TwineView : View
{
    private readonly string key;
    private readonly Paint pencil = new();
    private readonly Android.Graphics.Path line = new();

    public TwineView(Context context, string key) : base(context)
    {
        this.key = key;
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var density = Resources!.DisplayMetrics!.Density;
        var mid = Height / 2f;
        line.Reset();
        var first = true;
        foreach (var (x, y) in Twine.Path(Width, key))
        {
            if (first)
            {
                line.MoveTo(x, mid + (y * density));
                first = false;
            }
            else
            {
                line.LineTo(x, mid + (y * density));
            }
        }

        var thick = DesignTokens.Stationery.TwineLineDp * density;
        MaterialPainters.Pencil(pencil, Color.ParseColor(DesignTokens.Stationery.Twine), density);
        pencil.SetStyle(Paint.Style.Stroke);
        pencil.StrokeCap = Paint.Cap.Round;
        pencil.StrokeWidth = thick;
        canvas.DrawPath(line, pencil);

        // The lighter ply twisted along it.
        MaterialPainters.Pencil(pencil, Color.ParseColor(DesignTokens.Stationery.TwinePly), density);
        pencil.StrokeWidth = thick / 2.5f;
        pencil.SetPathEffect(new DashPathEffect([thick * 1.4f, thick * 1.4f], 0));
        canvas.DrawPath(line, pencil);
        pencil.SetPathEffect(null);

        // The knot, and its two ends.
        var knot = Twine.Knot(Width, key);
        MaterialPainters.Pencil(pencil, Color.ParseColor(DesignTokens.Stationery.Twine), density);
        pencil.SetStyle(Paint.Style.Fill);
        canvas.DrawOval(knot - (thick * 2), mid - (thick * 1.5f), knot + (thick * 2), mid + (thick * 1.5f), pencil);
        pencil.SetStyle(Paint.Style.Stroke);
        pencil.StrokeWidth = thick * 0.8f;
        var ends = new Android.Graphics.Path();
        ends.MoveTo(knot, mid);
        ends.QuadTo(knot - (thick * 3), mid + (thick * 3), knot - (thick * 6), mid + (thick * 2.5f));
        ends.MoveTo(knot, mid);
        ends.QuadTo(knot + (thick * 3), mid + (thick * 3.5f), knot + (thick * 5.5f), mid + (thick * 2.5f));
        canvas.DrawPath(ends, pencil);
    }
}

/// <summary>
/// The postmark every piece carries (the owner's approved mock-up): a ring and three wavy cancel lines, in Post's mark at
/// a little under half strength, drawn in colored pencil. Decoration only.
/// </summary>
internal sealed class Postmark : View
{
    private readonly Paint pencil = new();
    private readonly Android.Graphics.Path waves = new();

    public Postmark(Context context) : base(context)
    {
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var density = Resources!.DisplayMetrics!.Density;
        var unit = Width / (float)DesignTokens.Stationery.PostmarkWidthDp;
        var ink = new Color(PaperTheme.PostMark.R, PaperTheme.PostMark.G, PaperTheme.PostMark.B, DesignTokens.Stationery.PostmarkAlpha);
        MaterialPainters.Pencil(pencil, ink, density);
        pencil.SetStyle(Paint.Style.Stroke);
        pencil.StrokeWidth = PaperUi.PencilLineDp * density;

        // On the mock-up's 40 x 28 grid: the ring at the right, the cancel lines running out of it to the left.
        canvas.DrawCircle(26 * unit, 14 * unit, 11 * unit, pencil);
        waves.Reset();
        foreach (var y in new[] { 9f, 14f, 19f })
        {
            waves.MoveTo(1 * unit, y * unit);
            waves.QuadTo(3.5f * unit, (y - 3) * unit, 6 * unit, y * unit);
            waves.QuadTo(8.5f * unit, (y + 3) * unit, 11 * unit, y * unit);
            waves.QuadTo(13.5f * unit, (y - 3) * unit, 16 * unit, y * unit);
        }
        canvas.DrawPath(waves, pencil);
    }
}

/// <summary>
/// The desk: the owner's drawn wood, one tile spanning the width and repeated down (as Folio's desk draws it), the tile
/// read once a process. With no tile it is the wood's flat tone.
/// </summary>
internal sealed class DeskGround(Context context) : Drawable
{
    private static Bitmap? tile;
    private static bool tried;
    private readonly Paint paint = new(PaintFlags.FilterBitmap);
    private static readonly Color Fallback = Color.ParseColor(DesignTokens.Stationery.Desk);

    public override void Draw(Canvas canvas)
    {
        var box = Bounds;
        if (Tile(context) is not { } wood || wood.Width == 0)
        {
            canvas.DrawColor(Fallback);
            return;
        }

        var height = box.Width() * wood.Height / (float)wood.Width;
        var source = new Rect(0, 0, wood.Width, wood.Height);
        for (var y = (float)box.Top; y < box.Bottom; y += height)
        {
            canvas.DrawBitmap(wood, source, new RectF(box.Left, y, box.Right, y + height), paint);
        }
    }

    public override void SetAlpha(int alpha) => paint.Alpha = alpha;

    public override void SetColorFilter(ColorFilter? colorFilter) => paint.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
    public override int Opacity => (int)Format.Opaque;
#pragma warning restore CS0672

    private static Bitmap? Tile(Context context)
    {
        if (tried)
        {
            return tile;
        }
        tried = true;
        try
        {
            using var stream = context.Assets!.Open("desk-wood-tile.png"); // not copy: the asset's file name
            tile = BitmapFactory.DecodeStream(stream);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Mailbox", "The desk tile would not load; the desk is drawn flat", e);
        }
        return tile;
    }
}

/// <summary>Contacts' photos for the bundles' bands, read off the main thread once a process and kept small.</summary>
internal static class ContactPhotos
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new(StringComparer.Ordinal);

    /// <summary>A photo already read, or null.</summary>
    public static Bitmap? Known(string contactKey) => Cache.TryGetValue(contactKey, out var photo) ? photo : null;

    /// <summary>Reads a contact's thumbnail once; a key with no card or no photo is remembered as none.</summary>
    public static void Read(Context context, string contactKey)
    {
        if (Cache.ContainsKey(contactKey))
        {
            return;
        }
        Cache[contactKey] = Load(context, contactKey);
    }

    private static Bitmap? Load(Context context, string contactKey)
    {
        try
        {
            Android.Net.Uri? lookup;
            string idColumn;
            if (contactKey.Contains('@'))
            {
                lookup = Android.Net.Uri.WithAppendedPath(ContactsContract.CommonDataKinds.Email.ContentLookupUri!, Android.Net.Uri.Encode(contactKey));
                idColumn = ContactsContract.CommonDataKinds.Email.InterfaceConsts.ContactId;
            }
            else if (contactKey.All(char.IsAsciiDigit) && contactKey.Length >= 7)
            {
                lookup = Android.Net.Uri.WithAppendedPath(ContactsContract.PhoneLookup.ContentFilterUri!, Android.Net.Uri.Encode(contactKey));
                idColumn = ContactsContract.PhoneLookup.InterfaceConsts.Id;
            }
            else
            {
                return null;
            }

            using var cursor = context.ContentResolver!.Query(lookup!, [idColumn], null, null, null);
            if (cursor is null || !cursor.MoveToFirst())
            {
                return null;
            }
            var contact = ContentUris.WithAppendedId(ContactsContract.Contacts.ContentUri!, cursor.GetLong(0));
            using var stream = ContactsContract.Contacts.OpenContactPhotoInputStream(context.ContentResolver, contact, false);
            return stream is null ? null : BitmapFactory.DecodeStream(stream);
        }
        catch (Java.Lang.SecurityException)
        {
            HeadLog.Denied("READ_CONTACTS");
            return null;
        }
    }
}

/// <summary>What the Mailbox list holds, in order: people's bundles, then the pile's label, then its lines.</summary>
internal sealed record DeskEntry(DeskEntryKind Kind, int Row);

internal enum DeskEntryKind
{
    Bundle,
    PileLabel,
    Business,
}

/// <summary>The Mailbox's list over the desk: a bundle a person, the quieter pile below.</summary>
internal sealed class BundleAdapter(IReadOnlyList<DeskEntry> entries, Func<int, View?, DeskEntryKind, View> build)
    : BaseAdapter
{
    public override int Count => entries.Count;

    public override int ViewTypeCount => 3;

    public override int GetItemViewType(int position) => (int)entries[position].Kind;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override bool IsEnabled(int position) => entries[position].Kind != DeskEntryKind.PileLabel;

    public override bool AreAllItemsEnabled() => false;

    public override View GetView(int position, View? convertView, ViewGroup? parent) =>
        build(entries[position].Row, convertView, entries[position].Kind);
}

