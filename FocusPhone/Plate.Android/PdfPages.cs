using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using Codex.Ui;

namespace Plate;

/// <summary>A scan's pages as pictures, one at a time, so a scan of any size is never held whole.</summary>
internal sealed class PdfPages : IDisposable
{
    // About what a scanner gives a page. Drawn smaller, the small print of a note stops being readable.
    private const int LongSide = 3600;

    private readonly ParcelFileDescriptor file;
    private readonly PdfRenderer pages;

    /// <remarks>Throws for a file that is damaged or locked with a password.</remarks>
    public PdfPages(string path)
    {
        file = ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly)!;
        try
        {
            pages = new PdfRenderer(file);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public int Count => pages.PageCount;

    public Bitmap Picture(int at)
    {
        using var page = pages.OpenPage(at)!;
        var scale = LongSide / (double)Math.Max(page.Width, page.Height);
        var picture = Bitmap.CreateBitmap(Math.Max(1, (int)(page.Width * scale)), Math.Max(1, (int)(page.Height * scale)), Bitmap.Config.Argb8888!)!;
        picture.EraseColor(PaperTheme.PaperBright);
        page.Render(picture, null, null, PdfRenderMode.ForPrint);
        page.Close();
        return picture;
    }

    public void Dispose()
    {
        pages.Close();
        pages.Dispose();
        file.Dispose();
    }
}
