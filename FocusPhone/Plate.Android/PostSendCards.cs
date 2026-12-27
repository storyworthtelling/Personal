using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>
/// The paper cards of a send (the Plate card's approved boards 9 and 10): where to send, and which group. Each is a card
/// over the page's haze, so the prints stay on the line behind it; a tap on the haze puts the card away and sends nothing.
/// </summary>
internal static class PostSendCards
{
    // The faces' tints, in the order the board drew them.
    private static readonly Color[] FaceTints =
        [PaperTheme.PlateFill, PaperTheme.ReferenceFill, PaperTheme.ResolvedFill, PaperTheme.CautionFill];

    /// <summary>Board 9: the camera roll as now, a group in Post, or someone in Post.</summary>
    public static void AskWhere(
        Context context, FrameLayout host, IReadOnlyList<DarkroomItem> items, Action<SendPlace> chose) =>
        ActionCard.Show(context, host, SendWords.Heading(items), null,
            new CardAction(SendWords.CameraRoll, () => chose(SendPlace.CameraRoll), Detail: SendWords.CameraRollDetail),
            new CardAction(SendWords.Group, () => chose(SendPlace.Group), Detail: SendWords.GroupDetail),
            new CardAction(SendWords.Person, () => chose(SendPlace.Person), Detail: SendWords.PersonDetail));

    /// <summary>
    /// Board 10: the groups Post knows, newest first, each with its members' faces; a find by name or member; and the
    /// camera-roll copy, ticked until it is unticked. A tap on a group is the send. The faces' photos were read off the UI
    /// thread, keyed by number (<see cref="FacePhotos"/>).
    /// </summary>
    public static void ChooseGroup(
        Context context, FrameLayout host, IReadOnlyList<PostGroup> groups, IReadOnlyDictionary<string, Bitmap> photos, bool keepCopy,
        Action<PostGroup, bool> chose)
    {
        var body = new LinearLayout(context) { Orientation = Orientation.Vertical };
        var copy = keepCopy;

        var field = PaperUi.Field(context, SendWords.FindHint);
        body.AddView(field);

        var rows = new LinearLayout(context) { Orientation = Orientation.Vertical };
        body.AddView(rows);

        void Fill(string typed)
        {
            rows.RemoveAllViews();
            if (groups.Count == 0)
            {
                rows.AddView(PaperUi.Secondary(context, SendWords.NoGroups));
                return;
            }
            foreach (var group in PostGroups.Matching(groups, typed))
            {
                rows.AddView(GroupRow(context, group, photos, () =>
                {
                    ActionCard.Dismiss(host);
                    chose(group, copy);
                }));
            }
        }

        field.TextChanged += (_, _) => Fill(field.Text ?? string.Empty);
        Fill(string.Empty);
        body.AddView(KeepCopyRow(context, keepCopy, value => copy = value));

        ActionCard.ShowBody(context, host, SendWords.GroupHeading, null, body);
    }

    /// <summary>The small photos of the faces the card shows, read from the address book; call it off the UI thread.</summary>
    public static IReadOnlyDictionary<string, Bitmap> FacePhotos(IReadOnlyList<PostGroup> groups, Rolodex rolodex)
    {
        var photos = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
        foreach (var number in groups.SelectMany(group => group.Numbers.Take(PostGroups.FacesShown)).Distinct())
        {
            if (rolodex.ThumbnailForNumber(number) is { } photo)
            {
                photos[number] = photo;
            }
        }
        return photos;
    }

    private static View GroupRow(Context context, PostGroup group, IReadOnlyDictionary<string, Bitmap> photos, Action tapped)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        var vertical = PaperTheme.Dp(context, DesignTokens.Space.X2);
        row.SetPadding(0, vertical, 0, vertical);
        row.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));

        row.AddView(Faces(context, group, photos), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            MarginEnd = PaperTheme.Dp(context, DesignTokens.Space.X3),
        });

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Body(context, group.Title));
        words.AddView(PaperUi.Secondary(context, PostGroups.Line(group, DateTime.Now)));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        row.Clickable = true;
        row.ContentDescription = $"{group.Title}, {PostGroups.Line(group, DateTime.Now)}";
        row.Click += (_, _) => tapped();
        return row;
    }

    // Up to three faces, overlapping: the contact's own small photo where the address book has one, else initials on a tint.
    private static View Faces(Context context, PostGroup group, IReadOnlyDictionary<string, Bitmap> photos)
    {
        var faces = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        faces.ImportantForAccessibility = ImportantForAccessibility.No;
        var size = PaperTheme.Dp(context, DesignTokens.Space.X6);
        var overlap = -PaperTheme.Dp(context, DesignTokens.Space.X2);
        var initials = PostGroups.Faces(group);
        for (var i = 0; i < initials.Count; i++)
        {
            var round = new GradientDrawable();
            round.SetShape(ShapeType.Oval);
            round.SetColor(FaceTints[i % FaceTints.Length]);
            round.SetStroke(PaperTheme.Dp(context, DesignTokens.Shape.HairlineDp), PaperTheme.PaperBright);

            View face;
            if (i < group.Numbers.Count && photos.TryGetValue(group.Numbers[i], out var photo))
            {
                var image = new ImageView(context) { Background = round, ClipToOutline = true };
                image.SetScaleType(ImageView.ScaleType.CenterCrop);
                image.SetImageBitmap(photo);
                face = image;
            }
            else
            {
                var label = PaperUi.Label(context, initials[i]);
                label.Gravity = GravityFlags.Center;
                label.Background = round;
                face = label;
            }

            faces.AddView(face, new LinearLayout.LayoutParams(size, size) { MarginStart = i == 0 ? 0 : overlap });
        }
        return faces;
    }

    private static View KeepCopyRow(Context context, bool keepCopy, Action<bool> changed) =>
        TickRow(context, SendWords.KeepCopy, SendWords.KeepCopyDetail, keepCopy, changed);

    /// <summary>A tick with its words beside it, the whole row a target.</summary>
    internal static View TickRow(Context context, string said, string? detail, bool ticked, Action<bool> changed)
    {
        var row = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        var vertical = PaperTheme.Dp(context, DesignTokens.Space.X3);
        row.SetPadding(0, vertical, 0, vertical);
        row.SetMinimumHeight(PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp));

        var size = PaperTheme.Dp(context, DesignTokens.Shape.CheckboxDp);
        var tick = new Checkbox(context);
        tick.SetPicked(ticked);
        row.AddView(tick, new LinearLayout.LayoutParams(size, size)
        {
            MarginEnd = PaperTheme.Dp(context, DesignTokens.Space.X3),
        });

        var words = new LinearLayout(context) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Body(context, said));
        if (detail is not null)
        {
            words.AddView(PaperUi.Secondary(context, detail));
        }
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var on = ticked;
        row.Clickable = true;
        row.Click += (_, _) =>
        {
            on = !on;
            tick.SetPicked(on);
            changed(on);
        };
        return row;
    }
}
