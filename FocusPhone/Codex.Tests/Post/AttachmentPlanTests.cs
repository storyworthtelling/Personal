using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// What Post does with an attachment, decided away from the device. Post is not a file
/// manager — the owner's rule — so an attachment is VIEWED here or handed to the app whose
/// job it is, and never accumulated.
/// </summary>
public class AttachmentPlanTests
{
    private static AttachmentRef File(string name, string mime, long bytes = 1024) =>
        new(Id: name, FileName: name, MimeType: mime, SizeBytes: bytes);

    // A picture or a clip is seen full size inside Post (Phase 2, release 1), with Plate, Drive, forward and share
    // offered from there, rather than leaving Post just to look at it.
    [Theory]
    [InlineData("dog.jpg", "image/jpeg")]
    [InlineData("clip.mp4", "video/mp4")]
    [InlineData("clip.3gp", "video/3gpp")]
    public void APictureOrAClipIsViewedInPost(string name, string mime)
    {
        Assert.Equal(AttachmentAction.ViewInPost, AttachmentPlan.For(File(name, mime)));
    }

    // A clip is allowed more room than a picture (the thread already draws clips up to the same size), but past it a
    // clip is not pulled into memory to be shown; it is handed to whatever can stream it.
    [Fact]
    public void AClipUpToItsOwnLimitIsViewedInPost()
    {
        Assert.Equal(AttachmentAction.ViewInPost,
            AttachmentPlan.For(File("mid.mp4", "video/mp4", AttachmentPlan.InlineLimitBytes + 1)));
        Assert.Equal(AttachmentAction.HandOff,
            AttachmentPlan.For(File("long.mp4", "video/mp4", AttachmentPlan.ClipLimitBytes + 1)));
    }

    // A PDF is a document: the reMarkable is where documents are read, but nothing on the
    // phone can render one, so it hands off to whatever can.
    [Theory]
    [InlineData("application/pdf")]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    public void ADocumentIsHandedOff(string mime)
    {
        Assert.Equal(AttachmentAction.HandOff, AttachmentPlan.For(File("report", mime)));
    }

    // Text can simply be read where it is, which is the one case Post can answer itself.
    [Theory]
    [InlineData("text/plain")]
    [InlineData("text/calendar")]
    public void TextIsReadInPlace(string mime)
    {
        Assert.Equal(AttachmentAction.ShowInline, AttachmentPlan.For(File("note.txt", mime)));
    }

    // An executable is not something a phone with no sideloading should be offering to
    // open, and a stranger chose both the name and the type.
    [Theory]
    [InlineData("application/vnd.android.package-archive")]
    [InlineData("application/x-msdownload")]
    [InlineData("application/octet-stream")]
    public void AnExecutableIsRefused(string mime)
    {
        Assert.Equal(AttachmentAction.Refuse, AttachmentPlan.For(File("thing", mime)));
    }

    // The extension is a stranger's choice too, so a mismatch is treated as the more
    // dangerous of the two rather than the more convenient.
    [Fact]
    public void AMismatchedExtensionIsRefused()
    {
        Assert.Equal(AttachmentAction.Refuse, AttachmentPlan.For(File("invoice.pdf.apk", "image/jpeg")));
    }

    // Something enormous is not opened on a phone without saying so first.
    [Fact]
    public void SomethingHugeIsHandedOffRatherThanOpened()
    {
        Assert.Equal(AttachmentAction.HandOff,
            AttachmentPlan.For(File("holiday.jpg", "image/jpeg", AttachmentPlan.InlineLimitBytes + 1)));
    }

    // A label the owner can read, not a MIME type.
    [Theory]
    [InlineData(1, "1 attachment")]
    [InlineData(3, "3 attachments")]
    public void TheLabelCountsInWords(int count, string expected)
    {
        var files = Enumerable.Range(0, count).Select(i => File($"f{i}", "image/jpeg")).ToList();

        Assert.Equal(expected, AttachmentPlan.Label(files));
    }

    // A picture in a thread is the reason the message matters, so a tap on it opens it rather than doing nothing
    // and leaving it behind a long-press menu.
    [Fact]
    public void ATapOnOneAttachmentOpensIt()
    {
        var only = File("dog.jpg", "image/jpeg");

        var tap = AttachmentPlan.OnTap([only]);

        Assert.Equal(TapOutcome.Open, tap.Outcome);
        Assert.Same(only, tap.Attachment);
    }

    [Fact]
    public void ATapOnSeveralAttachmentsListsThem()
    {
        var tap = AttachmentPlan.OnTap([File("a.jpg", "image/jpeg"), File("b.mp4", "video/mp4")]);

        Assert.Equal(TapOutcome.List, tap.Outcome);
        Assert.Null(tap.Attachment);
    }

    [Fact]
    public void ATapOnAMessageWithNothingAttachedDoesNothing()
    {
        Assert.Equal(TapOutcome.None, AttachmentPlan.OnTap([]).Outcome);
    }

    // Opening a correspondence shows its pictures and clips where they arrived, so which attachments draw inline is
    // decided here: images and video only, never a refused file, in the order they came.
    [Fact]
    public void OnlyPicturesAndClipsDrawInline()
    {
        var photo = File("dog.jpg", "image/jpeg");
        var clip = File("walk.mp4", "video/mp4");

        var inline = AttachmentPlan.InlineMedia([photo, File("notes.pdf", "application/pdf"), clip, File("card.vcf", "text/x-vcard")]);

        Assert.Equal([photo, clip], inline.Select(media => media.Attachment));
        Assert.Equal([false, true], inline.Select(media => media.IsVideo));
    }

    [Fact]
    public void ARefusedFileNeverDrawsEvenIfItClaimsToBeAPicture()
    {
        Assert.Empty(AttachmentPlan.InlineMedia([File("dog.jpg.exe", "image/jpeg")]));
    }

    // A message of twenty pictures must not decode twenty bitmaps for one row.
    [Fact]
    public void AtMostFourDrawInline()
    {
        var many = Enumerable.Range(0, 9).Select(n => File($"{n}.jpg", "image/jpeg")).ToList();

        Assert.Equal(AttachmentPlan.MaxInlineMedia, AttachmentPlan.InlineMedia(many).Count);
        Assert.Equal(4, AttachmentPlan.MaxInlineMedia);
    }
}
