using Storyworthtelling.Google.Android;
using Codex.Domain.Diagnostics;
using Android.Content;
using Android.Views;
using Codex.Infrastructure.Music;
using Codex.Domain.Audio;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Ui;
using Codex.Ui.Voice;
using Score.Google;
using Storyworthtelling.Materials;

namespace Score;

/// <summary>
/// The music area: sign-in, the folder picker, and browsing the scanned catalog.
///
/// Three states before there is anything to browse — no Google account, no chosen
/// folder, no scanned files — and each is a different screen rather than an error on
/// the same one, because each has a different next step.
/// </summary>
public sealed class MusicArea : ScoreArea
{
    private readonly MusicLibrary library;
    private MusicView view = MusicView.Menu;

    // What is open below the list. An album has a screen of its own (the approved
    // Screen 2, fourth frame); an artist or a genre narrows the song list rather than
    // getting a screen nobody has drawn.
    private Album? openAlbum;
    private Playlist? openPlaylist;
    private (MusicView Axis, string Name)? narrowed;
    private string query = string.Empty;
    private PlaylistEditor? editor;
    private string? generating;
    private readonly Selection selection = new();
    private readonly DownloadStore downloads;
    private bool naming;
    private readonly ArtistPhotoFiles photos;
    private string? photoFor;
    private string? photoProblem;
    private readonly HashSet<string> lookingFor = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> lookedFor = new(StringComparer.OrdinalIgnoreCase); // once a visit to Score

    private const int PickPhotoCode = 7302;

    // Held here so the sync's weak reference to it lives exactly as long as this page.
    private readonly Action photosRestored;

    public MusicArea(Activity host, MusicLibrary library) : base(host)
    {
        this.library = library;
        downloads = new DownloadStore(host);
        photos = new ArtistPhotoFiles(host);
        library.Changed += Invalidate;
        photosRestored = () => Host.RunOnUiThread(Invalidate);
        ArtistPhotoSync.Watch(photosRestored);
        ArtistPhotoSync.OnOpen();
    }

    /// <summary>Opens a song's chart, or starts making it.</summary>
    public Action<Track>? OpenChart { get; init; }

    public override BinderArea Tab => new("Music", TabGlyphs.Note, PaperTheme.ProgressMark, PaperTheme.ProgressFill);

    private bool Browsing => library.IsSignedIn && library.HasFolder && editor is null;

    private string? OpenArtist => view == MusicView.Artists ? narrowed?.Name : null;

    // The page is named for what is open on it (the approved boards): the album, the artist, the list.
    public override string Title => !Browsing ? base.Title
        : openAlbum is { } album ? album.Name
        : openPlaylist is { } list ? list.Name
        : narrowed is { } open ? open.Name
        : view == MusicView.Menu ? base.Title
        : view.ToString();

    // Back is named for where it goes: the artist an album was opened from, the list, then Music.
    public override string? HeaderBack => !Browsing || view == MusicView.Menu ? null
        : openAlbum is not null && OpenArtist is { } artist ? artist
        : openAlbum is not null || narrowed is not null || openPlaylist is not null ? view.ToString()
        : base.Title;

    public override string? HeaderLine => !Browsing ? null
        : openAlbum is { } album ? AlbumWords.Line(album with
        {
            Tracks = library.Catalog.TracksInAlbum(album.AlbumArtist, album.Name),
        })
        : OpenArtist is { } artist ? ArtistWords.Line(
            library.Catalog.AlbumsByArtist(artist), library.Catalog.TracksByArtist(artist))
        : openPlaylist is { } list ? PlaylistPage.Line(list, list.Tracks(library.Catalog.Songs()))
        : view == MusicView.Search ? SearchWords.Line
        : view == MusicView.Menu && !selection.IsActive ? "Pick a way in"
        : null;

    public override bool GoBack()
    {
        // Picking is a mode, not a level: back leaves the mode and keeps the list.
        if (selection.IsActive)
        {
            EndSelection();
            return true;
        }

        // The editor is a level below the list it was opened from, so back closes it
        // and leaves you where you were rather than at the top menu.
        if (editor is not null)
        {
            editor = null;
            Invalidate();
            return true;
        }

        // An open album is a level below whatever list opened it — Albums directly, or an
        // artist's own album shelf when narrowed by artist — so it closes on its own first,
        // leaving that list (not skipping past it) rather than always clearing both at once.
        if (openAlbum is not null)
        {
            openAlbum = null;
            Invalidate();
            return true;
        }

        if (openPlaylist is not null)
        {
            openPlaylist = null;
            Invalidate();
            return true;
        }

        // A narrowed axis is a level below its list — back returns to the list rather than
        // all the way to the menu.
        if (narrowed is not null)
        {
            narrowed = null;
            query = string.Empty;
            Invalidate();
            return true;
        }

        if (view == MusicView.Menu)
        {
            return false;
        }

        view = MusicView.Menu;
        query = string.Empty; // the filter belongs to the list you were in
        Invalidate();
        return true;
    }

    public override View BuildView()
    {
        if (!library.IsSignedIn)
        {
            return BuildDriveSetup();
        }

        return library.HasFolder ? BuildBrowse() : BuildFolderPicker();
    }

    private View BuildDriveSetup()
    {
        var layout = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        layout.AddView(PaperUi.Body(Host, "Stream your own music from Google Drive."));
        layout.AddView(PaperUi.Secondary(Host,
            "Setup note: if Google sign-in fails, this build isn’t registered with Google yet. Register it in the Google Cloud project with:\n\n" +
            $"Package: {AppSigningInfo.PackageName}\nSigning fingerprint: {AppSigningInfo.Sha1Fingerprint()}"));

        // The same setting Settings holds — both read and write VaultPassphraseStore,
        // so they cannot disagree. It is offered here too because this is the
        // after-a-reset path: entering it before signing in is what makes the library
        // come back on the first try instead of the next launch.
        // Shown in the clear (not a password field) so it can be read back and copied — it's the one secret
        // that isn't kept in the vault, so being able to see it is what lets the owner set the same one everywhere.
        var passphrase = PaperUi.MonoField(Host, "Vault passphrase (optional)");
        passphrase.Text = VaultPassphraseStore.Passphrase;
        layout.AddView(passphrase);

        layout.AddView(PaperUi.PrimaryButton(Host, "Sign in with Google", () =>
        {
            VaultPassphraseStore.Passphrase = passphrase.Text ?? string.Empty;
            _ = library.SignInAsync();
        }));
        if (library.Problem is { } problem)
        {
            layout.AddView(PaperUi.ProblemLine(Host, problem));
        }

        return WrapScroll(layout);
    }

    private View BuildFolderPicker()
    {
        if (library.Folders is null)
        {
            // A listing that failed waits for a tap rather than being asked again on every paint.
            if (library.Problem is { } problem)
            {
                var failed = new LinearLayout(Host) { Orientation = Orientation.Vertical };
                failed.AddView(PaperUi.ProblemLine(Host, problem));
                failed.AddView(PaperUi.SecondaryButton(Host, "Try again", () => _ = library.LoadFoldersAsync()));
                return WrapScroll(failed);
            }

            _ = library.LoadFoldersAsync();
            return PaperUi.EmptyState(Host, "Finding your Drive folders…");
        }

        var folders = library.Folders;
        var container = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        container.AddView(PaperUi.Body(Host, "Pick the folder your music lives in."));
        container.AddView(PaperUi.SecondaryButton(Host, "Use all of My Drive", () => library.ChooseFolder("root")));

        var rows = folders.Select(folder => new PaperListRow(folder.Name)).ToList();
        container.AddView(
            PaperUi.List(Host, rows, position => library.ChooseFolder(folders[position].Id)),
            new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return container;
    }

    private View BuildBrowse()
    {
        // Score paper under every level (the approved boards); the clippings and the lists lie on it.
        var container = new LinearLayout(Host) { Orientation = Orientation.Vertical, Background = new ScorePaperGround(Host) };

        if (!string.IsNullOrEmpty(library.Status))
        {
            container.AddView(PaperUi.Secondary(Host, library.Status));
        }

        // An empty catalog (and no scan running) is the cold-start dead-end: show the
        // "how to add music" guide instead of a bare "no music" line under every browse view.
        var catalogEmpty = library.Catalog.Songs().Count == 0;
        var body = catalogEmpty && string.IsNullOrEmpty(library.Status) ? BuildEmptyGuide() : BuildBody();
        container.AddView(body, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return container;
    }

    // The cold-start guide: how to get music into the Drive folder. Tone stays quiet-neutral
    // (DESIGN.md §11) and the supported extensions come straight from AudioFileTypes so the
    // guide can't drift from what the scanner actually accepts.
    private View BuildEmptyGuide()
    {
        var layout = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        layout.AddView(PaperUi.Body(Host, "No music in this folder yet. Here’s how to add some."));
        layout.AddView(PaperUi.Secondary(Host,
            "Put audio files in your Drive music folder — rip your CDs to tagged FLAC or MP3, copy the " +
            "files iTunes already made, or buy real downloads (Bandcamp, Qobuz, Amazon Music). A " +
            "YouTube Music library comes over from Settings, under YouTube Music."));
        layout.AddView(PaperUi.Secondary(Host,
            "What organizes the library is each file’s embedded tags — title, artist, album artist, album, " +
            "track number, genre. Folder names and structure don’t matter; the tags do."));
        layout.AddView(PaperUi.Secondary(Host,
            "Playable file types: " + string.Join(", ", AudioFileTypes.SupportedExtensions) + "."));
        layout.AddView(PaperUi.Secondary(Host, "Rescan from Settings once files are in place."));
        return WrapScroll(layout);
    }

    private View BuildBody()
    {
        var catalog = library.Catalog;
        switch (view)
        {
            case MusicView.Artists when narrowed is { } artist:
                // A drilled-into album takes over the same way it does under the Albums tab
                // (see the MusicView.Albums case just below) — the two share one screen rather
                // than needing a second one drawn for it.
                return openAlbum is { } artistAlbum
                    ? BuildAlbum(artistAlbum)
                    : BuildArtist(artist.Name);

            case MusicView.Artists:
                var artists = catalog.Artists();
                return Browse(artists.Count,
                    [.. artists.Select(artist => (new PaperListRow(artist.Name, Storyworthtelling.Time.Quantities.Count(artist.Tracks.Count, "track")), artist.Name))],
                    name => Narrow(MusicView.Artists, name),
                    name => library.PlayShuffled(catalog.TracksByArtist(name)));

            case MusicView.Albums when openAlbum is { } album:
                return BuildAlbum(album);

            case MusicView.Albums:
                var albums = catalog.Albums();
                return Browse(albums.Count,
                    [.. albums.Select(album => (new PaperListRow(album.Name, album.AlbumArtist, album.ArtRef), album))],
                    Open,
                    album => ShowAlbumActions(album.Name, catalog.TracksInAlbum(album.AlbumArtist, album.Name)),
                    asCovers: true);

            case MusicView.Songs:
                var songs = catalog.Songs();
                return Browse(songs.Count,
                    [.. songs.Select(track => (new PaperListRow(track.DisplayTitle, track.DisplayArtist, track.ArtRef), track))],
                    track => library.PlayTracks(songs, IndexIn(songs, track)),
                    ShowTrackActions,
                    idOf: track => track.Id);

            case MusicView.Genres when narrowed is { } genre:
                return BuildNarrowed(genre.Name, catalog.TracksInGenre(genre.Name));

            case MusicView.Genres:
                var genres = catalog.Genres();
                return Browse(genres.Count,
                    [.. genres.Select(genre => (new PaperListRow(genre), genre))],
                    genre => Narrow(MusicView.Genres, genre),
                    genre => library.PlayShuffled(catalog.TracksInGenre(genre)));

            case MusicView.Playlists when openPlaylist is { } list && editor is null:
                return BuildPlaylist(list);

            case MusicView.Playlists:
                return BuildPlaylists();

            case MusicView.Search:
                return BuildSearch();

            default:
                return BuildMenu();
        }
    }

    /// <summary>
    /// The ways in (the approved "Music" board): Artists, Genres, Albums, Songs and Playlists, each a clipping pasted
    /// on the score paper with its name and how many on a slip, laid where the board laid them.
    /// </summary>
    private View BuildMenu()
    {
        var playlistTracks = library.Playlists().Select(list => list.Tracks(library.Catalog.Songs())).ToList();
        var ways = MusicMenu.Ways(library.Catalog, playlistTracks, photos.Find);
        var page = new ClippingPage(Host, MusicMenu.HeightDp);
        var overhang = TapedClipping.Overhang(Host);
        foreach (var way in ways)
        {
            var clipping = new TapedClipping(Host, way.Label, taped: true, acrossTheTop: true,
                tilt: MusicMenu.Place(way.Way, 1).Tilt);
            var target = PaperTheme.Dp(Host, CoverGrid.CoverSizeDp * 2);
            clipping.Window.SetArtwork(Picture(way.ArtRef, target));
            clipping.Clickable = true;
            clipping.Click += (_, _) => OpenWay(way.Way);
            clipping.ContentDescription = $"{way.Label}, {Storyworthtelling.Time.Quantities.Number(way.Count)}";
            page.Add(clipping, width => MusicMenu.Place(way.Way, width), overhang);

            var slip = PaperSlip.For(Host, way.Label, Storyworthtelling.Time.Quantities.Number(way.Count));
            slip.ImportantForAccessibility = ImportantForAccessibility.No; // the clipping already says it
            page.Add(slip, width => SlipUnder(MusicMenu.Place(way.Way, width)));
        }

        return WrapScroll(page);
    }

    // A slip pasted over a clipping's lower left corner, a little past its edge, as the board laid them.
    private static ClippingPlace SlipUnder(ClippingPlace clipping) =>
        new(clipping.LeftDp - DesignTokens.Space.X1, clipping.TopDp + clipping.HeightDp - DesignTokens.Space.X6,
            float.NaN, float.NaN, 0);

    private void OpenWay(MusicWay way)
    {
        view = way switch
        {
            MusicWay.Artists => MusicView.Artists,
            MusicWay.Genres => MusicView.Genres,
            MusicWay.Albums => MusicView.Albums,
            MusicWay.Songs => MusicView.Songs,
            _ => MusicView.Playlists,
        };
        query = string.Empty;
        Invalidate();
    }

    // A picture is a file path for a cover or an artist's photo; both decode the same way.
    private static Android.Graphics.Bitmap? Picture(string? path, int targetPx) => CoverCache.Get(path, targetPx);

    /// <summary>
    /// The playlists level, and the editor that sits below it.
    ///
    /// The list carries its own primary action rather than hiding "new" behind a
    /// long-press, because on an empty list there is nothing to long-press — the
    /// empty state has to be the way in or the feature is invisible.
    /// </summary>
    private View BuildPlaylists()
    {
        if (editor is not null)
        {
            return editor.Build();
        }

        var songs = library.Catalog.Songs();
        var playlists = library.Playlists();

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.SecondaryButton(Host, "New playlist from rules", () => Edit(null)));

        // The other way to make one. It lives here rather than in Discover because a
        // generated playlist is a thing you keep, and Discover is about music you do
        // not own yet — and because generating from Discover would have had to touch
        // the queue to show you anything, which Discover is not allowed to do.
        var prompt = PaperUi.Field(Host, "Or describe one: a mood, a genre, an idea.");
        column.AddView(prompt);
        column.AddView(PaperUi.SecondaryButton(Host, "Generate", () => _ = GenerateAsync(prompt.Text)));
        if (!string.IsNullOrEmpty(generating))
        {
            column.AddView(PaperUi.Secondary(Host, generating));
        }

        var body = playlists.Count == 0
            ? PaperUi.EmptyState(Host, "No playlists yet.")
            : Browse(playlists.Count,
                [.. playlists.Select(list => (new PaperListRow(list.Name, list.Describe(songs)), list))],
                OpenPlaylist,
                ShowPlaylistActions);

        column.AddView(body, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return column;
    }

    // Loading is a status sentence, never a spinner (DESIGN.md §6), and the result is
    // saved rather than played: the list is where you go to hear it, the same as every
    // other playlist.
    private async Task GenerateAsync(string? seed)
    {
        if (string.IsNullOrWhiteSpace(seed))
        {
            return;
        }

        var making = TapWatch.Action(ScoreKeyActions.DiscoveryPlaylist, TimeSpan.FromMinutes(2));
        if (library.Listening.Taste is null)
        {
            making.Failed("no shared Claude key");
            generating = "Generating needs the Claude key. Add it in Folio’s settings.";
            Invalidate();
            return;
        }

        generating = "Making a playlist\u2026";
        Invalidate();

        var made = await library.Listening.Taste.MakePlaylistAsync(
            library.Catalog.Songs(), new PlaylistRequest(seed.Trim()), CancellationToken.None);
        if (made.IsEmpty)
        {
            making.Failed("the playlist came back empty");
            generating = "Couldn’t make a playlist from that. Try another idea.";
            Invalidate();
            return;
        }

        var saved = Playlist.Generated(
            Guid.NewGuid().ToString("n"), made.Title, [.. made.Tracks.Select(track => track.Id)]);
        library.SavePlaylists([.. library.Playlists(), saved]);
        making.Succeeded();
        generating = null;
        Invalidate();
    }

    // Long-press an album. Shuffle was the whole of it before, which meant the one
    // §9 affordance the app has was spent on a shortcut.
    private void ShowAlbumActions(string name, IReadOnlyList<Track> tracks)
    {
        ActionCard.Show(Host, Overlay, name, Storyworthtelling.Time.Quantities.Count(tracks.Count, "track"),
            new CardAction("Play", () => library.PlayTracks(tracks, 0), Lead: true),
            new CardAction("Shuffle", () => library.PlayShuffled(tracks)),
            new CardAction("Download", () => Download(name, tracks)));
    }

    private void Open(Album album)
    {
        openAlbum = album;
        query = string.Empty; // the filter belonged to the list of albums, not this one
        Invalidate();
    }

    private void Narrow(MusicView axis, string name)
    {
        narrowed = (axis, name);
        query = string.Empty;
        Invalidate();
    }

    /// <summary>
    /// The album, opened (the approved "Album" board, Dec 2026): its cover taped on big at the right, the artist's
    /// photo smaller at the left (a tap opens them), then its songs, numbered, each with its length, the one playing in
    /// Playing's hue. The whole page scrolls as one, the pictures with it.
    /// </summary>
    private View BuildAlbum(Album album)
    {
        var tracks = library.Catalog.TracksInAlbum(album.AlbumArtist, album.Name);
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        var head = new ClippingPage(Host, AlbumHead.HeightDp);
        var overhang = TapedClipping.Overhang(Host);
        var cover = new TapedClipping(Host, album.Name, taped: true, acrossTheTop: true, tilt: AlbumHead.Cover(1).Tilt);
        cover.Window.SetArtwork(Picture(album.ArtRef, PaperTheme.Dp(Host, CoverGrid.CoverSizeDp * 2)));
        cover.ContentDescription = $"{album.Name}, the album cover";
        cover.LongClickable = true;
        cover.LongClick += (_, _) => ShowAlbumActions(album.Name, tracks);
        PaperUi.NameLongPress(cover, "More for this album");
        head.Add(cover, AlbumHead.Cover, overhang);

        var artistName = tracks.Count > 0 ? tracks[0].DisplayArtist : album.AlbumArtist;
        var artist = new TapedClipping(Host, artistName, taped: true, acrossTheTop: true, tilt: AlbumHead.Artist(1).Tilt);
        artist.Window.SetArtwork(Picture(photos.Find(artistName), PaperTheme.Dp(Host, CoverGrid.CoverSizeDp)));
        LookForPhoto(artistName);
        artist.Clickable = true;
        artist.Click += (_, _) => OpenArtistPage(artistName);
        artist.ContentDescription = $"{artistName}. Opens their page.";
        head.Add(artist, AlbumHead.Artist, overhang);
        var slip = PaperSlip.For(Host, artistName, null);
        slip.ImportantForAccessibility = ImportantForAccessibility.No;
        head.Add(slip, width => SlipUnder(AlbumHead.Artist(width)));
        column.AddView(head);

        var playing = library.CurrentId;
        for (var i = 0; i < tracks.Count; i++)
        {
            column.AddView(SongLine(tracks, i, tracks[i].Id == playing));
        }

        return WrapScroll(column);
    }

    // One song on the album page: its number, its title in the Serif, its length at the right.
    private View SongLine(IReadOnlyList<Track> tracks, int index, bool playing)
    {
        var track = tracks[index];
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));
        row.SetPadding(PaperTheme.Dp(Host, DesignTokens.Space.X1), 0, PaperTheme.Dp(Host, DesignTokens.Space.X2), 0);

        var number = PaperUi.Label(Host, AlbumWords.Number(track, index));
        row.AddView(number, new LinearLayout.LayoutParams(PaperTheme.Dp(Host, DesignTokens.Space.X8), ViewGroup.LayoutParams.WrapContent));

        var title = PaperUi.Body(Host, track.DisplayTitle);
        title.Typeface = playing ? PaperTheme.SerifSemibold(Host) : PaperTheme.SerifRegular(Host);
        if (playing)
        {
            title.SetTextColor(PaperTheme.ScoreText);
        }

        row.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(PaperUi.Label(Host, AlbumWords.Length(track)));

        row.Clickable = true;
        row.Click += (_, _) => library.PlayTracks(tracks, index);
        row.LongClickable = true;
        row.LongClick += (_, _) => ShowTrackActions(track);
        PaperUi.NameLongPress(row, "More for this song");
        row.ContentDescription = playing ? $"{track.DisplayTitle}, playing now" : track.DisplayTitle;
        return row;
    }

    private void OpenSearch()
    {
        view = MusicView.Search;
        query = string.Empty;
        Invalidate();
    }

    /// <summary>
    /// Search (the approved board 5): one field, then what it finds in the library on paper cards, Songs, then Albums,
    /// then Artists. A tap plays a song or opens an album or artist; Play next beside a song or album turns to In the
    /// queue at once, and the dog-ear's Undo takes it out again. The long press is the song's card.
    /// </summary>
    private View BuildSearch()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var field = new FilterField(Host, "Search", Tab.Hue);
        field.SetQuery(query);
        column.AddView(field);

        var results = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        void Fill()
        {
            results.RemoveAllViews();
            var found = LibrarySearch.Find(library.Catalog, query);
            if (found.IsEmpty)
            {
                results.AddView(PaperUi.Secondary(Host, query.Trim().Length == 0
                    ? SearchWords.Empty
                    : $"Nothing matches \u201c{query.Trim()}\u201d."));
                return;
            }

            var queued = library.QueuedIds;
            if (found.Songs.Count > 0)
            {
                results.AddView(PaperUi.Label(Host, "Songs"));
                foreach (var track in found.Songs)
                {
                    results.AddView(ResultLine(track.DisplayTitle, SearchWords.Song(track), track.ArtRef, [track], queued,
                        () => library.PlayTracks(found.Songs, IndexIn(found.Songs, track)),
                        () => ShowTrackActions(track), Fill));
                }
            }

            if (found.Albums.Count > 0)
            {
                results.AddView(PaperUi.Label(Host, "Albums"));
                foreach (var album in found.Albums)
                {
                    var tracks = library.Catalog.TracksInAlbum(album.AlbumArtist, album.Name);
                    results.AddView(ResultLine(album.Name, SearchWords.Album(album), album.ArtRef, tracks, queued,
                        () => { view = MusicView.Albums; Open(album); },
                        () => ShowAlbumActions(album.Name, tracks), Fill));
                }
            }

            if (found.Artists.Count > 0)
            {
                results.AddView(PaperUi.Label(Host, "Artists"));
                foreach (var artist in found.Artists)
                {
                    results.AddView(ResultLine(artist.Name, Storyworthtelling.Time.Quantities.Count(artist.Tracks.Count, "song"),
                        photos.Find(artist.Name), [], queued, () => OpenArtistPage(artist.Name), null, Fill));
                }
            }
        }

        // Only the results are drawn again as the words change, so the field keeps its focus and the keyboard.
        field.QueryChanged += text =>
        {
            query = text;
            Fill();
        };
        Fill();

        var card = new LinearLayout(Host) { Orientation = Orientation.Vertical, Background = PaperUi.Fill(Host, PaperTheme.PaperBright, DesignTokens.Shape.RadiusCard) };
        var pad = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        card.SetPadding(pad, pad, pad, pad);
        card.AddView(results);
        column.AddView(card);
        return WrapScroll(column);
    }

    // One result: a small cover, its name and quiet line, and Play next beside a song or an album.
    private View ResultLine(string title, string line, string? art, IReadOnlyList<Track> tracks,
        IReadOnlyCollection<string> queued, Action onTap, Action? onLongPress, Action refill)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));

        var thumbPx = PaperTheme.Dp(Host, DesignTokens.Space.X12);
        var thumb = new ImageView(Host);
        thumb.SetScaleType(ImageView.ScaleType.CenterCrop);
        if (Picture(art, thumbPx) is { } bitmap)
        {
            thumb.SetImageBitmap(bitmap);
        }

        thumb.ImportantForAccessibility = ImportantForAccessibility.No;
        row.AddView(thumb, new LinearLayout.LayoutParams(thumbPx, thumbPx) { RightMargin = PaperTheme.Dp(Host, DesignTokens.Space.X3) });

        var words = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var name = PaperUi.Body(Host, title);
        name.Typeface = PaperTheme.SerifRegular(Host);
        words.AddView(name);
        words.AddView(PaperUi.Secondary(Host, line));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        if (tracks.Count > 0)
        {
            var inQueue = QueueChip.Queued(tracks, queued);
            var chip = PaperUi.QuietButton(Host, QueueChip.Words(tracks, queued),
                () => QueueNext(title, tracks, refill));
            chip.Background = inQueue ? PaperUi.Chip(Host, PaperTheme.Hairline) : PaperUi.Chip(Host, Tab.Hue);
            chip.SetTextColor(inQueue ? PaperTheme.InkSoft : Tab.Hue);
            chip.Enabled = !inQueue;
            chip.ContentDescription = inQueue ? $"{title}, in the queue" : $"Play {title} next";
            row.AddView(chip);
        }

        row.Clickable = true;
        row.Click += (_, _) => onTap();
        if (onLongPress is not null)
        {
            row.LongClickable = true;
            row.LongClick += (_, _) => onLongPress();
            PaperUi.NameLongPress(row, "More for this");
        }

        row.ContentDescription = $"{title}, {line}";
        return row;
    }

    private void OpenPlaylist(Playlist playlist)
    {
        openPlaylist = playlist;
        query = string.Empty;
        Invalidate();
    }

    /// <summary>
    /// A playlist opened before it plays (the approved board 6): three of its covers taped across the top, then its
    /// songs numbered with who and how long. A tap on a song plays the playlist from there; a rules playlist is worked
    /// out as it opens, so it shows what it would play today.
    /// </summary>
    private View BuildPlaylist(Playlist playlist)
    {
        var tracks = playlist.Tracks(library.Catalog.Songs());
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        var covers = PlaylistPage.Covers(tracks);
        if (covers.Count > 0)
        {
            var head = new ClippingPage(Host, PlaylistPage.HeightDp);
            var overhang = TapedClipping.Overhang(Host);
            for (var i = 0; i < covers.Count; i++)
            {
                var at = i;
                var clipping = new TapedClipping(Host, playlist.Name, taped: i == 1, acrossTheTop: true,
                    tilt: PlaylistPage.Cover(at, 1).Tilt);
                clipping.Window.SetArtwork(Picture(covers[at], PaperTheme.Dp(Host, CoverGrid.CoverSizeDp)));
                clipping.ImportantForAccessibility = ImportantForAccessibility.No;
                head.Add(clipping, width => PlaylistPage.Cover(at, width), overhang);
            }

            column.AddView(head);
        }

        if (tracks.Count == 0)
        {
            column.AddView(PaperUi.EmptyState(Host, "Nothing in this playlist yet."));
            return WrapScroll(column);
        }

        var list = new LinearLayout(Host) { Orientation = Orientation.Vertical, Background = PaperUi.Fill(Host, PaperTheme.PaperBright, DesignTokens.Shape.RadiusCard) };
        var pad = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        list.SetPadding(pad, pad, pad, pad);
        var playing = library.CurrentId;
        for (var i = 0; i < tracks.Count; i++)
        {
            list.AddView(PlaylistLine(tracks, i, tracks[i].Id == playing));
        }

        column.AddView(list);
        return WrapScroll(column);
    }

    // One song on a playlist's page: its number, its title in the Serif with who under it, its length at the right.
    private View PlaylistLine(IReadOnlyList<Track> tracks, int index, bool playing)
    {
        var track = tracks[index];
        var row = PlaylistPage.Row(track, index);
        var line = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        line.SetGravity(GravityFlags.CenterVertical);
        line.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));

        line.AddView(PaperUi.Label(Host, row.Number),
            new LinearLayout.LayoutParams(PaperTheme.Dp(Host, DesignTokens.Space.X8), ViewGroup.LayoutParams.WrapContent));

        var words = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var title = PaperUi.Body(Host, row.Title);
        title.Typeface = playing ? PaperTheme.SerifSemibold(Host) : PaperTheme.SerifRegular(Host);
        if (playing)
        {
            title.SetTextColor(PaperTheme.ScoreText);
        }

        words.AddView(title);
        words.AddView(PaperUi.Secondary(Host, row.Who));
        line.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        line.AddView(PaperUi.Label(Host, row.Length));

        line.Clickable = true;
        line.Click += (_, _) => library.PlayTracks(tracks, index);
        line.LongClickable = true;
        line.LongClick += (_, _) => ShowTrackActions(track);
        PaperUi.NameLongPress(line, "More for this song");
        line.ContentDescription = $"{row.Number}. {row.Title}, {row.Who}{(playing ? ", playing now" : string.Empty)}";
        return line;
    }

    private void OpenArtistPage(string artist)
    {
        openPlaylist = null;
        view = MusicView.Artists;
        narrowed = (MusicView.Artists, artist);
        openAlbum = null;
        query = string.Empty;
        Invalidate();
    }

    /// <summary>
    /// An artist (the approved "Artist" board, Dec 2026): their photo held on by two strips of tape, where it came
    /// from and how to change it beside it, then their albums laid loosely two to a row, each opening the album page.
    /// With no photo, one is looked for: their official site first, otherwise the music service (owner's ruling).
    /// </summary>
    private View BuildArtist(string artistName)
    {
        var albums = library.Catalog.AlbumsByArtist(artistName);
        var overhang = TapedClipping.Overhang(Host);
        var page = new ClippingPage(Host, width => ArtistHead.ShelfTopDp(width) + ArtistShelf.HeightDp(albums.Count, width));

        var photoPath = photos.Find(artistName);
        var source = photos.SourceOf(artistName);
        LookForPhoto(artistName);
        var said = ArtistWords.PhotoSource(source, lookingFor.Contains(artistName));
        var photo = new TapedClipping(Host, artistName, taped: true, tilt: ArtistHead.Photo(1).Tilt);
        photo.Window.SetArtwork(Picture(photoPath, PaperTheme.Dp(Host, CoverGrid.CoverSizeDp * 2)));
        photo.ContentDescription = $"{artistName}. {said}";
        page.Add(photo, ArtistHead.Photo, overhang);

        var words = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        words.AddView(PaperUi.Secondary(Host, said));
        var change = PaperUi.QuietButton(Host, ArtistWords.PhotoAction(source), () => PickPhoto(artistName));
        change.SetTextColor(Tab.Hue);
        change.SetPadding(0, change.PaddingTop, 0, change.PaddingBottom);
        words.AddView(change);
        if (photoProblem is { } problem)
        {
            words.AddView(PaperUi.ProblemLine(Host, problem));
        }

        page.Add(words, width =>
        {
            var (left, wide) = ArtistHead.Words(width);
            return new ClippingPlace(left, ArtistHead.Photo(width).TopDp + DesignTokens.Space.X4, wide, float.NaN, 0);
        });

        for (var i = 0; i < albums.Count; i++)
        {
            var album = albums[i];
            var at = i;
            var sleeve = new TapedClipping(Host, album.Name, taped: false, tilt: ArtistShelf.Place(at, 1).Tilt);
            sleeve.Window.SetArtwork(Picture(album.ArtRef, PaperTheme.Dp(Host, CoverGrid.CoverSizeDp)));
            sleeve.Clickable = true;
            sleeve.Click += (_, _) => Open(album);
            sleeve.LongClickable = true;
            sleeve.LongClick += (_, _) => ShowAlbumActions(album.Name, album.Tracks);
            PaperUi.NameLongPress(sleeve, "More for this album");
            sleeve.ContentDescription = album.Name;
            page.Add(sleeve, width => Shelved(at, width), overhang);

            var name = PaperUi.Label(Host, album.Name);
            name.SetTextColor(PaperTheme.Ink);
            name.ImportantForAccessibility = ImportantForAccessibility.No;
            page.Add(name, width =>
            {
                var shelf = Shelved(at, width);
                return new ClippingPlace(shelf.LeftDp, shelf.TopDp + shelf.HeightDp + DesignTokens.Space.X1, shelf.WidthDp, float.NaN, 0);
            });
        }

        return WrapScroll(page);

        static ClippingPlace Shelved(int index, float width)
        {
            var place = ArtistShelf.Place(index, width);
            return place with { TopDp = place.TopDp + ArtistHead.ShelfTopDp(width) };
        }
    }

    /// <summary>Starts a look for this artist's photo when none is kept and the last look isn't recent; the page is
    /// drawn again when it ends, with the photo or with "No photo of them yet".</summary>
    private void LookForPhoto(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist) || !lookedFor.Add(artist) || !photos.Due(artist))
        {
            return;
        }

        lookingFor.Add(artist);
        _ = LookAsync();

        async Task LookAsync()
        {
            await photos.LookUpAsync(artist);
            Host.RunOnUiThread(() =>
            {
                lookingFor.Remove(artist);
                Invalidate();
            });
        }
    }

    private void PickPhoto(string artist)
    {
        photoFor = artist;
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable!);
        intent.SetType("image/*");
        Host.StartActivityForResult(intent, PickPhotoCode);
    }

    public override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != PickPhotoCode || resultCode != Result.Ok || data?.Data is not { } picked
            || photoFor is not { } artist)
        {
            return;
        }

        photoFor = null;
        _ = KeepPhotoAsync(artist, picked);
    }

    private async Task KeepPhotoAsync(string artist, Android.Net.Uri picked)
    {
        var kept = await photos.SaveAsync(artist, picked);
        photoProblem = kept ? null : "Couldn’t keep that picture. Try another.";
        Host.RunOnUiThread(Invalidate);
    }

    /// <summary>
    /// A genre, narrowed to its tracks. Deliberately the song list rather than a screen of its
    /// own: no genre screen was ever drawn, and reusing an approved surface scoped to one name
    /// is honest where inventing one is not. (Artists get their own albums shelf instead — see
    /// <see cref="BuildArtist"/> — because a genre usually spans too many unrelated albums
    /// to read as one shelf the way an artist's discography does.)
    /// </summary>
    private View BuildNarrowed(string name, IReadOnlyList<Track> tracks)
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.Heading(Host, name));
        column.AddView(PaperUi.Secondary(Host, Storyworthtelling.Time.Quantities.Count(tracks.Count, "track")));
        column.AddView(PaperUi.List(Host,
            [.. tracks.Select(track => new PaperListRow(track.DisplayTitle, track.DisplayArtist, track.ArtRef))],
            position => library.PlayTracks(tracks, position),
            position => ShowTrackActions(tracks[position])));
        return column;
    }

    // Every song's long press (board 3): the same four wherever the song is, then its chart and Download.
    private void ShowTrackActions(Track track)
    {
        var lines = SongCard.For(track)
            .Select(line => new CardAction(line.Words, () => Act(line.Act, track), Lead: line.Lead))
            .Concat(library.Charts.Row(track) is { } chart
                ? [new CardAction(chart.Words, () => OpenChart?.Invoke(track), Detail: chart.Detail)]
                : Array.Empty<CardAction>())
            .Append(new CardAction("Download", () => Download(track.DisplayTitle, [track])));
        ActionCard.Show(Host, Overlay, track.DisplayTitle, track.DisplayArtist, [.. lines]);
    }

    private void Act(SongAct act, Track track)
    {
        switch (act)
        {
            case SongAct.PlayNext:
                QueueNext(track.DisplayTitle, [track]);
                break;
            case SongAct.AddToEnd:
                library.Enqueue([track]);
                break;
            case SongAct.Radio:
                library.StartRadio(track);
                break;
            case SongAct.GoToArtist:
                openPlaylist = null;
                OpenArtistPage(track.DisplayArtist);
                break;
        }
    }

    // Play next, said on the dog-ear with its Undo (board 5); the chip, where there is one, turns on the spot.
    private void QueueNext(string what, IReadOnlyList<Track> tracks, Action? changed = null)
    {
        var added = library.PlayNext(tracks);
        changed?.Invoke();
        if (added.Count == 0)
        {
            return;
        }

        DogEar.Show(Host, Overlay, QueueChip.Notice(what), onUndo: () =>
        {
            library.TakeOutOfQueue(added);
            changed?.Invoke();
        });
    }

    // Anything at any level: one track or a whole album, against the same allowance.
    //
    // A hidden-track split segment's MediaId is its shared source file, not its own
    // per-queue Id — DownloadsActivity.MediaUri reconstructs the same drive:// uri from
    // MediaId later to add/remove the download, so the two have to name the same file
    // or that reconstruction targets a file that was never actually downloaded.
    private void Download(string what, IReadOnlyList<Track> tracks) =>
        DownloadRequests.Ask(Host, Overlay, downloads, what,
            [.. tracks.Select(track => (
                new DownloadedItem(
                    track.ResolvedSourceId, track.DisplayTitle, DownloadKind.Music, track.Duration, DateTimeOffset.UtcNow),
                $"drive://{track.ResolvedSourceId}"))]);

    // §7's action card, not a kebab and not a confirm: the entries do the thing, and
    // delete is made safe by the undo bar rather than by asking first.
    private void ShowPlaylistActions(Playlist playlist)
    {
        var songs = library.Catalog.Songs();
        var actions = new List<CardAction>
        {
            new("Shuffle", () => library.PlayShuffled(playlist.Tracks(songs)), Lead: true),
        };

        // Only a rule playlist has rules to edit; a hand-made one is a list of tracks
        // and its editor is the list itself.
        if (playlist.Kind == PlaylistKind.Rules)
        {
            actions.Add(new CardAction("Edit rules", () => Edit(playlist)));
        }

        actions.Add(new CardAction("Delete", () => Delete(playlist)));
        ActionCard.Show(Host, Overlay, playlist.Name, playlist.Describe(songs), [.. actions]);
    }

    private void Edit(Playlist? playlist)
    {
        editor = new PlaylistEditor(Host, library.Catalog.Songs(), playlist, Saved, Closed);
        Invalidate();

        void Saved(Playlist saved)
        {
            var kept = library.Playlists().Where(list => list.Id != saved.Id).ToList();
            kept.Add(saved);
            library.SavePlaylists(kept);
            Closed();
        }

        void Closed()
        {
            editor = null;
            Invalidate();
        }
    }

    private void Delete(Playlist playlist)
    {
        var before = library.Playlists();
        library.SavePlaylists([.. before.Where(list => list.Id != playlist.Id)]);
        Invalidate();
        DogEar.Show(Host, Overlay, $"Deleted {playlist.Name}.", onUndo: () =>
        {
            library.SavePlaylists(before);
            Invalidate();
        });
    }

    /// <summary>
    /// One browse list, filtered. Every level of the library goes through here so the
    /// field appears by the same rule everywhere and the matching is the same
    /// matching — the diacritic-insensitive one, because nobody types the accent in
    /// Bartók to find a record they own.
    ///
    /// The filter is decided on the <b>unfiltered</b> count: a field that vanished
    /// once you had narrowed the list far enough would take the query with it.
    /// </summary>
    private View Browse<T>(
        int totalRows, IReadOnlyList<(PaperListRow Row, T Item)> entries, Action<T> onPlay, Action<T> onLongPress,
        bool asCovers = false, Func<T, string>? idOf = null)
    {
        if (totalRows == 0)
        {
            return Nothing();
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var rows = new FrameLayout(Host);
        var picking = idOf is not null && selection.IsActive;

        void Fill()
        {
            var matches = string.IsNullOrEmpty(query)
                ? entries
                : entries.Where(e => FilterMatch.MatchesAny(query, e.Row.Primary, e.Row.Secondary)).ToList();

            rows.RemoveAllViews();
            if (matches.Count == 0)
            {
                rows.AddView(PaperUi.EmptyState(Host, $"Nothing matches \u201c{query}\u201d."));
                return;
            }

            if (picking)
            {
                // A tap picks; nothing plays. The whole list is one control while the
                // mode is on, which is why the mini-bar gives up its place to the
                // action bar rather than sitting under a list that no longer plays.
                var picked = matches
                    .Select(e => e.Row with { Picked = selection.Contains(idOf!(e.Item)) })
                    .ToList();
                rows.AddView(PaperUi.List(Host, picked, position =>
                {
                    selection.Toggle(idOf!(matches[position].Item));
                    Invalidate();
                }, picking: true));
                return;
            }

            var listed = matches.Select(e => e.Row).ToList();
            void Play(int position) => onPlay(matches[position].Item);
            void LongPress(int position) => onLongPress(matches[position].Item);

            rows.AddView(asCovers
                ? new CoverGrid(Host, listed, Play, LongPress)
                : PaperUi.List(Host, listed, Play, LongPress));
        }

        if (idOf is not null)
        {
            column.AddView(BuildPickerControls(entries.Select(e => idOf(e.Item)).ToList()));
        }

        if (FilterMatch.IsWarranted(totalRows))
        {
            var field = new FilterField(Host, "Filter", Tab.Hue);
            field.SetQuery(query);
            // Only the rows are rebuilt, never the pane: raising Changed on every
            // keystroke would replace the field itself and take the focus, the
            // keyboard and the cursor with it.
            field.QueryChanged += text =>
            {
                query = text;
                Fill();
            };
            column.AddView(field);
        }

        Fill();
        column.AddView(rows, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return column;
    }

    /// <summary>
    /// The way into selection mode, and what the mode offers above the list: the
    /// running count, an All that flips to None once everything showing is picked,
    /// and the way to keep the picks as a playlist.
    ///
    /// It sits above the rows rather than in the action bar because the bar is
    /// already carrying the three things you do with a selection, and a five-button
    /// bar is a menu.
    /// </summary>
    private View BuildPickerControls(IReadOnlyList<string> visible)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);

        if (!selection.IsActive)
        {
            row.AddView(PaperUi.QuietButton(Host, "Select", () =>
            {
                selection.Begin();
                Invalidate();
            }));
            return row;
        }

        if (naming)
        {
            // Naming happens in place — no dialog, and no losing the picks to it.
            var field = PaperUi.Field(Host, "Playlist name");
            row.AddView(field, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
            row.AddView(PaperUi.QuietButton(Host, "Save", () => SaveAsPlaylist(field.Text)));
            return row;
        }

        row.AddView(PaperUi.Secondary(Host, $"{selection.Count} picked"),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(PaperUi.QuietButton(Host, selection.AllSelected(visible) ? "None" : "All", () =>
        {
            selection.ToggleAll(visible);
            Invalidate();
        }));

        if (selection.Count > 0)
        {
            row.AddView(PaperUi.QuietButton(Host, "Save as playlist", () =>
            {
                naming = true;
                Invalidate();
            }));
        }

        return row;
    }

    /// <summary>
    /// The action bar the picks act through. It replaces the now-playing bar rather
    /// than stacking under it: while you are picking, the list is not playing
    /// anything, so a bar about what is playing is the wrong thing in the way.
    /// </summary>
    public override View? BuildBottomBar()
    {
        if (selection.IsActive)
        {
            return PaperUi.BottomBar(Host,
                PaperUi.QuietButton(Host, "Cancel", EndSelection),
                PaperUi.SecondaryButton(Host, "Play next", () => Queue(next: true)),
                PaperUi.PrimaryButton(Host, $"Add {selection.Count}", () => Queue(next: false)));
        }

        if (!Browsing || library.Catalog.Songs().Count == 0)
        {
            return null;
        }

        // The boards' bars: the album's and the artist's own plays, and on the ways in, Search and everything.
        var catalog = library.Catalog;
        if (openAlbum is { } album)
        {
            var tracks = catalog.TracksInAlbum(album.AlbumArtist, album.Name);
            return PaperUi.BottomBar(Host,
                PaperUi.SecondaryButton(Host, "Shuffle", () => library.PlayShuffled(tracks)),
                PaperUi.PrimaryButton(Host, "Play the album", () => library.PlayTracks(tracks, 0)));
        }

        if (OpenArtist is { } artist)
        {
            var tracks = catalog.TracksByArtist(artist);
            return PaperUi.BottomBar(Host,
                PaperUi.SecondaryButton(Host, "Shuffle", () => library.PlayShuffled(tracks)),
                PaperUi.PrimaryButton(Host, "Play everything", () => library.PlayTracks(tracks, 0)));
        }

        if (openPlaylist is { } playlist && editor is null)
        {
            var tracks = playlist.Tracks(catalog.Songs());
            return PaperUi.BottomBar(Host,
                PaperUi.SecondaryButton(Host, "Shuffle", () => library.PlayShuffled(tracks)),
                PaperUi.PrimaryButton(Host, "Play the playlist", () => library.PlayTracks(tracks, 0)));
        }

        if (view == MusicView.Search)
        {
            return PaperUi.BottomBar(Host, PaperUi.PrimaryButton(Host, "Play the first song", () =>
            {
                var songs = LibrarySearch.Find(catalog, query).Songs;
                if (songs.Count > 0)
                {
                    library.PlayTracks(songs, 0);
                }
            }));
        }

        return view == MusicView.Menu
            ? PaperUi.BottomBar(Host,
                PaperUi.SecondaryButton(Host, "Search", OpenSearch),
                PaperUi.PrimaryButton(Host, "Shuffle everything", () => library.PlayShuffled(catalog.Songs())))
            : null;
    }

    public override bool ShowsNowPlayingBar => !selection.IsActive;

    // The root only. A drill-down opens straight into content — otherwise every level
    // of the library gains the same line of calligraphy.
    public override bool ShowsVoice => view == MusicView.Menu && editor is null && !selection.IsActive;

    private void Queue(bool next)
    {
        var tracks = Picked();
        if (tracks.Count == 0)
        {
            return;
        }

        if (next)
        {
            library.PlayNext(tracks);
        }
        else
        {
            library.Enqueue(tracks);
        }

        EndSelection();
    }

    // Manual playlists are the one kind the owner builds by hand, so the pick order
    // is the playlist order — Selection already keeps it.
    private void SaveAsPlaylist(string? name)
    {
        var tracks = Picked();
        if (tracks.Count == 0)
        {
            EndSelection();
            return;
        }

        var title = string.IsNullOrWhiteSpace(name) ? "New playlist" : name.Trim();
        library.SavePlaylists([.. library.Playlists(), Playlist.Manual(
            Guid.NewGuid().ToString("n"), title, [.. tracks.Select(track => track.Id)])]);
        EndSelection();
    }

    private IReadOnlyList<Track> Picked()
    {
        var byId = library.Catalog.Songs().ToDictionary(track => track.Id);
        return [.. selection.Items.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    private void EndSelection()
    {
        selection.Cancel();
        naming = false;
        Invalidate();
    }

    private View Nothing() => PaperUi.EmptyState(Host, "No music yet — scan your library.");

    // Songs play from their position in the whole list, not in the filtered view, so
    // starting a track under a filter still plays on into the rest of the library.
    private static int IndexIn(IReadOnlyList<Track> tracks, Track track)
    {
        for (var i = 0; i < tracks.Count; i++)
        {
            if (ReferenceEquals(tracks[i], track))
            {
                return i;
            }
        }

        return 0;
    }

    private View WrapScroll(View inner)
    {
        var scroll = new ScrollView(Host);
        scroll.AddView(inner);
        return scroll;
    }
}

/// <summary>The music side's browse levels — the iPod top menu and its lists.</summary>
internal enum MusicView
{
    Menu,
    Search,
    Playlists,
    Artists,
    Albums,
    Songs,
    Genres,
}
