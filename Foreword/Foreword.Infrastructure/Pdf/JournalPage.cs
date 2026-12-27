using Foreword.Domain.Prayer;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Foreword.Infrastructure.Pdf;

/// <summary>
/// The journal page out of a morning's prayer document, with any sheet the owner added after it. The readings bound ahead
/// of it are many pages, and only this one is ever sent to be read.
/// </summary>
public static class JournalPage
{
    /// <summary>
    /// The page the Journal tab opens, to the document's end. Without that link, the last page alone; a file that isn't a
    /// PDF this library opens is returned as it came.
    /// </summary>
    public static byte[] Of(byte[] document)
    {
        try
        {
            using var stream = new MemoryStream(document);
            using var source = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
            if (source.PageCount <= 1)
            {
                return document;
            }

            using var journal = new PdfDocument();
            for (var page = Find(source) ?? source.PageCount - 1; page < source.PageCount; page++)
            {
                journal.AddPage(source.Pages[page]);
            }

            using var written = new MemoryStream();
            journal.Save(written, false);
            return written.ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return document;
        }
    }

    private static int? Find(PdfDocument source)
    {
        var name = "/" + PrayerTabs.Destination(PrayerSection.Journal);
        if (source.Internals.Catalog.Elements.GetDictionary("/Dests")?.Elements.GetArray(name) is not { } place
            || place.Elements.GetReference(0) is not { } target)
        {
            return null;
        }

        for (var i = 0; i < source.PageCount; i++)
        {
            if (source.Pages[i].Reference?.ObjectID == target.ObjectID)
            {
                return i;
            }
        }

        return null;
    }
}
