using Android.Content;
using Android.Graphics;
using Codex.Ui;
using Codex.Domain.Apps;
using Codex.Infrastructure.Apps;
using Codex.Ui.Voice;
using Codex.Ui.Http;
using Storyworthtelling.Voice.Claude;
using Storyworthtelling.Voice.Secrets;

namespace Flyleaf;

/// <summary>
/// Produces a bookend glyph id for a shelf (feature #11): the offline pencil monogram immediately,
/// then — best-effort, using the shared vault-backed keys — an AI-generated vector, and then a painted
/// bronze bookend (Phase 2, release 1). Returns a <see cref="Category.Glyph"/> value the store persists:
/// <c>"path:&lt;d&gt;"</c> for the vector, <c>"mono:&lt;letters&gt;"</c> for the fallback, or
/// <see cref="PaintedGlyph"/>'s <c>"paint:…"</c> carrying the glyph it replaced. Never throws: any
/// failure keeps what the shelf has, so shelf creation never blocks on a model.
/// </summary>
public sealed class ShelfGlyphMaker(Func<Task<string>> accessToken)
{
    /// <summary>The longest side a painting is cut out at; Gemini's pictures are larger than a shelf needs.</summary>
    private const int WorkingSide = 1024;

    /// <summary>The height a painting is kept at on the phone: the shipped bookends' own height.</summary>
    private const int KeptHeight = 420;

    /// <summary>The immediate offline glyph id for a shelf name (drawn until the AI vector arrives).</summary>
    public static string Monogram(string shelfName) => "mono:" + ShelfMonogram.For(shelfName);

    /// <summary>The AI vector glyph id ("path:…"), or null when none could be produced/parsed.</summary>
    public async Task<string?> AiGlyphAsync(string shelfName, CancellationToken cancellationToken)
    {
        try
        {
            var options = Codex.Ui.Voice.VoiceOptionsAccess.ForHead(accessToken, "Flyleaf");
            await options.RefreshAsync(cancellationToken);
            var http = HeadHttp.WithTimeout(TimeSpan.FromSeconds(30));
            var path = await new ShelfGlyphClient(http, options, HeadCredentialHealth.Store(), line => HeadLog.Warn("Shelves", line)).GenerateAsync(shelfName, cancellationToken);
            return path is not null && SvgGlyph.Parse(path) is not null ? "path:" + path : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// A painted bookend for the shelf: Gemini paints it from the approved prompt, the magenta is cut away,
    /// and Claude looks at the bookend as a whole (brace upright on the right, plinth level, seen from the
    /// front, no words or faces). Tried <see cref="BookendPaintPrompt.MostTries"/> times; the first that
    /// passes is kept in the app's storage and its glyph returned, carrying <paramref name="fallback"/>.
    /// Null when none passed or a key is missing.
    /// </summary>
    public async Task<string?> PaintAsync(Context context, string categoryId, string shelfName, string fallback, CancellationToken cancellationToken)
    {
        try
        {
            var vault = await new SecretsVaultAccess(accessToken, "Flyleaf").Service.LoadAsync(cancellationToken);
            var geminiKey = vault.Status == SecretsVaultStatus.Loaded ? vault.Vault.Gemini.ApiKey : string.Empty;
            var options = Codex.Ui.Voice.VoiceOptionsAccess.ForHead(accessToken, "Flyleaf");
            await options.RefreshAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(geminiKey) || string.IsNullOrWhiteSpace(options.Value.ApiKey))
            {
                HeadLog.Info("Shelves", "BOOKEND not painted: no key");
                return null;
            }

            var http = HeadHttp.WithTimeout(TimeSpan.FromMinutes(2));
            var health = HeadCredentialHealth.Store();
            var painter = new BookendPaintClient(http, () => geminiKey, health, line => HeadLog.Warn("Shelves", line));
            var judge = new BookendFrameJudge(http, () => options.Value.ApiKey, ClaudeModels.Fast, health, line => HeadLog.Warn("Shelves", line));

            for (var attempt = 1; attempt <= BookendPaintPrompt.MostTries; attempt++)
            {
                var painting = await painter.PaintAsync(shelfName, cancellationToken);
                if (painting is null)
                {
                    continue;
                }
                using var cut = await Task.Run(() => CutOut(painting), cancellationToken);
                if (cut is null)
                {
                    HeadLog.Info("Shelves", $"BOOKEND try {attempt} refused: not on magenta");
                    continue;
                }
                var verdict = await judge.JudgeAsync(cut.Value.Original, cancellationToken);
                if (!verdict.Passes)
                {
                    HeadLog.Info("Shelves", $"BOOKEND try {attempt} refused: {string.Join(", ", verdict.Failed)}");
                    continue;
                }

                var file = PaintedGlyph.FileFor(categoryId, (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 1_000_000_000));
                BookendFiles.Write(context, file, cut.Value.Kept);
                HeadLog.Info("Shelves", $"BOOKEND painted on try {attempt}");
                return PaintedGlyph.Encode(file, cut.Value.Width, cut.Value.Height, fallback);
            }
            HeadLog.Info("Shelves", $"BOOKEND not painted after {BookendPaintPrompt.MostTries} tries");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            HeadLog.Quiet("Shelves", "BOOKEND painting failed", ex);
            return null;
        }
    }

    // The painting decoded at a working size, cut out of its magenta and kept at the shipped bookends'
    // height. The original (still on magenta, as Gemini painted it) is what Claude looks at.
    private static CutPainting? CutOut(byte[] painting)
    {
        using var decoded = BitmapFactory.DecodeByteArray(painting, 0, painting.Length);
        if (decoded is null)
        {
            return null;
        }
        var scale = Math.Min(1f, WorkingSide / (float)Math.Max(decoded.Width, decoded.Height));
        using var working = Bitmap.CreateScaledBitmap(decoded, Math.Max(1, (int)(decoded.Width * scale)), Math.Max(1, (int)(decoded.Height * scale)), true)!;
        var pixels = new int[working.Width * working.Height];
        working.GetPixels(pixels, 0, working.Width, 0, 0, working.Width, working.Height);
        if (MagentaKey.Cut(pixels, working.Width, working.Height) is not { } keyed)
        {
            return null;
        }

        using var cut = Bitmap.CreateBitmap(keyed.Pixels, keyed.Width, keyed.Height, Bitmap.Config.Argb8888!)!;
        var height = Math.Min(KeptHeight, keyed.Height);
        var width = Math.Max(1, (int)MathF.Round(keyed.Width * height / (float)keyed.Height));
        var kept = Bitmap.CreateScaledBitmap(cut, width, height, true)!;
        return new CutPainting(Png(working), kept);
    }

    private static byte[] Png(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream);
        return stream.ToArray();
    }

    private readonly record struct CutPainting(byte[] Original, Bitmap Kept) : IDisposable
    {
        public int Width => Kept.Width;

        public int Height => Kept.Height;

        public void Dispose() => Kept.Dispose();
    }
}

/// <summary>Where painted bookends live on the phone: the app's own files, one PNG each, never backed up off it.</summary>
public static class BookendFiles
{
    private const string Folder = "bookends";

    public static Java.IO.File PathFor(Context context, string file) =>
        new(new Java.IO.File(context.FilesDir, Folder), file + ".png");

    public static void Write(Context context, string file, Bitmap painting)
    {
        var path = PathFor(context, file);
        path.ParentFile!.Mkdirs();
        using var stream = System.IO.File.Create(path.AbsolutePath);
        painting.Compress(Bitmap.CompressFormat.Png!, 100, stream);
    }

    /// <summary>
    /// Takes away this shelf's paintings other than <paramref name="keep"/> (a redraw's old one; all of them
    /// for a removed shelf). Only the shelf's own files, so a painting another shelf is landing is never touched.
    /// </summary>
    public static void ForgetOthers(Context context, string categoryId, string? keep)
    {
        var kept = PaintedGlyph.Parse(keep)?.File;
        var folder = new Java.IO.File(context.FilesDir, Folder);
        foreach (var file in folder.ListFiles() ?? [])
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(file.Name);
            if (name != kept && PaintedGlyph.IsFileOf(name, categoryId))
            {
                file.Delete();
            }
        }
    }
}
