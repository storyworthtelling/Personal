using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;

namespace Codex.Ui;

/// <param name="ArtworkPath">
/// A local cover file, or null. Present only where the art distinguishes one row
/// from the next (DESIGN.md §7 Artwork slot) — a song list, not an album's tracks.
/// </param>
/// <param name="Picked">
/// Whether this row is chosen, while the list is in selection mode. Ignored
/// otherwise — a list that is not picking has no picked rows to show.
/// </param>
/// <param name="Media">
/// Pictures and clips this row draws in place under its words (a text thread's photos). Each is fetched and
/// decoded by the adapter's loader, off the main thread, and drawn when it arrives.
/// </param>
public sealed record PaperListRow(
    string Primary, string? Secondary = null, string? ArtworkPath = null, bool Picked = false, bool Links = false,
    IReadOnlyList<MediaSlot>? Media = null);

/// <summary>One picture or clip a row draws. <paramref name="Key"/> names it for the loader and is stable per attachment.</summary>
public sealed record MediaSlot(string Key, bool IsVideo);

/// <summary>
/// The DESIGN.md list-row recipe, replacing the stock SimpleListItem layouts:
/// 56dp minimum height, Sans primary line in ink, Sans secondary line in
/// muted ink. Pair with Ui.StylePaperList for hairline dividers.
/// </summary>
public class PaperListAdapter : BaseAdapter
{
    private readonly Context context;
    private readonly IReadOnlyList<PaperListRow> rows;
    private readonly bool picking;
    private readonly Action<string>? openLink;
    private readonly Action<MediaSlot, Action<Bitmap?>>? loadMedia;

    // The tallest a picture draws in a row; a taller one is scaled down to fit, never cropped.
    private const int MediaMaxHeightDp = 240;

    /// <param name="loadMedia">
    /// Gets a slot's bitmap (any thread) and calls back with it, or null when it could not be had. A row whose
    /// picture never arrives simply has none: the failure is the loader's to log, not the row's to show.
    /// </param>
    /// <param name="openLink">
    /// Where a tapped link in a row that asked for <see cref="PaperListRow.Links"/> goes.
    /// The platform's own URL span would open the default browser; the caller decides instead.
    /// </param>
    /// <param name="picking">
    /// Selection mode: the leading slot becomes a checkbox and cover art comes off.
    /// The art is dropped rather than squeezed beside the box — at this row height
    /// both crush the title, and while you are picking, the title is the thing you
    /// are reading.
    /// </param>
    public PaperListAdapter(Context context, IReadOnlyList<PaperListRow> rows, bool picking = false, Action<string>? openLink = null,
        Action<MediaSlot, Action<Bitmap?>>? loadMedia = null)
    {
        this.openLink = openLink;
        this.loadMedia = loadMedia;
        this.context = context;
        this.rows = rows;
        this.picking = picking;
    }

    public override int Count => rows.Count;

    public override Java.Lang.Object? GetItem(int position) => null;

    public override long GetItemId(int position) => position;

    public override View GetView(int position, View? convertView, ViewGroup? parent)
    {
        var view = convertView as RowView ?? new RowView(context);
        view.Bind(rows[position], picking, openLink, loadMedia);
        return view;
    }

    private sealed class RowView : LinearLayout
    {
        private readonly TextView primary;
        private readonly TextView secondary;
        private readonly ArtworkWindow artwork;
        private readonly LinearLayout lines;
        private readonly Checkbox checkbox;
        private readonly LinearLayout media;

        // Bumped on every bind: a bitmap that arrives for a row this view has since been recycled to is dropped.
        private int bindVersion;

        public RowView(Context context) : base(context)
        {
            Orientation = Orientation.Horizontal;
            SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.ListRowMinHeightDp));
            SetGravity(GravityFlags.CenterVertical);
            var horizontal = PaperTheme.Dp(context, DesignTokens.Space.X4);
            var vertical = PaperTheme.Dp(context, DesignTokens.Space.X3);
            SetPadding(horizontal, vertical, horizontal, vertical);

            // The window is built once and hidden when a row has no art, rather than
            // added and removed — a row that changes width as you scroll past it is
            // worse than one that reserves the space.
            checkbox = new Checkbox(context) { Visibility = ViewStates.Gone };
            var box = PaperTheme.Dp(context, DesignTokens.Shape.CheckboxDp);
            var boxParams = new LayoutParams(box, box);
            boxParams.SetMargins(0, 0, PaperTheme.Dp(context, DesignTokens.Space.X3), 0);
            AddView(checkbox, boxParams);

            var size = PaperTheme.Dp(context, ArtworkWindow.RowSizeDp);
            artwork = new ArtworkWindow(context) { Visibility = ViewStates.Gone };
            var art = new LayoutParams(size, size);
            art.SetMargins(0, 0, PaperTheme.Dp(context, DesignTokens.Space.X3), 0);
            AddView(artwork, art);

            lines = new LinearLayout(context) { Orientation = Orientation.Vertical };
            AddView(lines, new LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

            primary = new TextView(context)
            {
                TextSize = DesignTokens.TypeSp.Body,
                Typeface = PaperTheme.SansRegular(context),
            };
            primary.SetTextColor(PaperTheme.Ink);
            lines.AddView(primary);

            secondary = new TextView(context)
            {
                TextSize = DesignTokens.TypeSp.Secondary,
                Typeface = PaperTheme.SansRegular(context),
            };
            secondary.SetTextColor(PaperTheme.InkSoft);
            lines.AddView(secondary);

            media = new LinearLayout(context) { Orientation = Orientation.Vertical, Visibility = ViewStates.Gone };
            lines.AddView(media, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }

        private void BindMedia(IReadOnlyList<MediaSlot>? slots, Action<MediaSlot, Action<Bitmap?>>? load)
        {
            bindVersion++;
            media.RemoveAllViews();
            media.Visibility = ViewStates.Gone;
            if (slots is null || slots.Count == 0 || load is null)
            {
                return;
            }

            var version = bindVersion;
            var gap = PaperTheme.Dp(Context!, DesignTokens.Space.X2);
            var maxHeight = PaperTheme.Dp(Context!, MediaMaxHeightDp);
            foreach (var slot in slots)
            {
                var picture = new ImageView(Context!) { Visibility = ViewStates.Gone };
                picture.SetAdjustViewBounds(true);
                picture.SetMaxHeight(maxHeight);
                picture.SetScaleType(ImageView.ScaleType.FitStart);
                picture.ContentDescription = slot.IsVideo ? "Video" : "Photo";
                var parameters = new LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
                parameters.SetMargins(0, gap, 0, 0);
                media.AddView(picture, parameters);

                load(slot, bitmap =>
                {
                    if (bitmap is null)
                    {
                        return;
                    }
                    // The loader calls back from a worker; the view is only touched on the main thread.
                    new Android.OS.Handler(Android.OS.Looper.MainLooper!).Post(() =>
                    {
                        if (version != bindVersion)
                        {
                            return;
                        }
                        picture.SetImageBitmap(bitmap);
                        picture.Visibility = ViewStates.Visible;
                        media.Visibility = ViewStates.Visible;
                    });
                });
            }
        }

        public void Bind(PaperListRow row, bool picking, Action<string>? openLink, Action<MediaSlot, Action<Bitmap?>>? loadMedia)
        {
            BindMedia(row.Media, loadMedia);
            if (row.Links && openLink is not null && !picking)
            {
                primary.TextFormatted = LinkText.Build(row.Primary, openLink);
                primary.MovementMethod = new LinkText.TapOnlyMethod();
                // Not clickable, so a tap that misses every link falls through to the row.
                primary.Clickable = false;
                primary.LongClickable = false;
            }
            else
            {
                primary.MovementMethod = null;
                primary.Text = row.Primary;
            }
            secondary.Text = row.Secondary;
            secondary.Visibility = row.Secondary is null ? ViewStates.Gone : ViewStates.Visible;

            // Set every time, both ways: the view is recycled, so a row that is not
            // picked has to actively say so or it inherits the last one's wash.
            checkbox.Visibility = picking ? ViewStates.Visible : ViewStates.Gone;
            checkbox.SetPicked(row.Picked);
            Background = picking && row.Picked
                ? PaperUi.Highlight(Context!, PaperTheme.Accent)   // §8 Selected: the highlighter band
                : null;

            if (picking || row.ArtworkPath is null)
            {
                artwork.Visibility = ViewStates.Gone;
                return;
            }

            // Set every bind, including to null: this view is recycled, and a row
            // with no cover must not inherit the last one's.
            artwork.Visibility = ViewStates.Visible;
            artwork.SetArtwork(CoverCache.Get(
                row.ArtworkPath, PaperTheme.Dp(Context!, ArtworkWindow.RowSizeDp)));
        }
    }
}
