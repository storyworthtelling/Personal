using System.Buffers.Binary;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Storyworthtelling.Remarkable.Tests.Support;

// Ink files as the tablet writes them (version 6), built byte by byte, and the PDFs they lie on.
public static class InkFixtures
{
    public const string Header = "reMarkable .lines file, version=6          ";

    public static byte[] File(params byte[][] blocks) =>
        [.. Encoding.ASCII.GetBytes(Header), .. Block(0x0D, 1, [0x1F, 0, 1]), .. blocks.SelectMany(block => block)];

    // A block the reader has no use for is passed over; the header above carries one.
    public static byte[] Block(byte type, byte version, byte[] body) => [.. U32(body.Length), 0, 0, version, type, .. body];

    public static byte[] Line(params (float X, float Y)[] points) => Line(17, 0, points);

    public static byte[] Line(int tool, int color, (float X, float Y)[] points, byte version = 2, uint? rgba = null)
    {
        byte[] drawn = [.. points.SelectMany(point => version >= 2
            ? (byte[])[.. F32(point.X), .. F32(point.Y), 0, 0, 16, 0, 0, 200] // speed, width 16 (four units), direction, pressure
            : [.. F32(point.X), .. F32(point.Y), .. F32(0), .. F32(0), .. F32(4), .. F32(0.8f)])];
        byte[] value =
        [
            3, 0x14, .. U32(tool), 0x24, .. U32(color), 0x38, .. BitConverter.GetBytes(2.0), 0x44, .. F32(0),
            0x5C, .. U32(drawn.Length), .. drawn, 0x6F, 0, 1,
            .. rgba is { } packed ? (byte[])[0x84, 0x01, .. BitConverter.GetBytes(packed)] : [],
        ];
        return Block(5, version, [.. Ids(0), 0x6C, .. U32(value.Length), .. value]);
    }

    // A stroke that was erased: its place is kept, its value is gone.
    public static byte[] Erased() => Block(5, 2, Ids(1));

    public static byte[] Highlight(double x, double y, double width, double height)
    {
        byte[] text = [2, 1, (byte)'h', (byte)'i'];
        byte[] rects = [1, .. new[] { x, y, width, height }.SelectMany(BitConverter.GetBytes)];
        byte[] value = [1, 0x44, .. U32(3), 0x5C, .. U32(text.Length), .. text, 0x6C, .. U32(rects.Length), .. rects];
        return Block(3, 1, [.. Ids(0), 0x6C, .. U32(value.Length), .. value]);
    }

    private static byte[] Ids(int deleted) => [0x1F, 0, 11, 0x2F, 1, 0x90, 0x01, 0x3F, 0, 0, 0x4F, 0, 0, 0x54, .. U32(deleted)];

    private static byte[] U32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] F32(float value) => BitConverter.GetBytes(value);

    public static string Content(params (string Id, int? Page)[] pages) =>
        "{\"fileType\":\"pdf\",\"cPages\":{\"pages\":[" + string.Join(",", pages.Select(page =>
            $"{{\"id\":\"{page.Id}\"" + (page.Page is { } number ? $",\"redir\":{{\"timestamp\":\"0:0\",\"value\":{number}}}" : "") + "}")) + "]}}";

    public static byte[] Pdf(int pages, double width = 445, double height = 594)
    {
        using var document = new PdfDocument();
        for (var page = 0; page < pages; page++)
        {
            var added = document.AddPage();
            added.Width = PdfSharp.Drawing.XUnit.FromPoint(width);
            added.Height = PdfSharp.Drawing.XUnit.FromPoint(height);
        }

        using var saved = new MemoryStream();
        document.Save(saved, false);
        return saved.ToArray();
    }

    // Read back with a different reader than the one that drew them.
    public static int[] PathsPerPage(byte[] pdf)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(pdf);
        return document.GetPages().Select(page => page.Paths.Count).ToArray();
    }
}
