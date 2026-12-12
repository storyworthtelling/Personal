using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// What a picture or clip seen full size in Post offers (Phase 2, release 1): share it, save it to Drive, send it to
/// Plate, forward it to someone in the Rolodex. Each is offered only where it can work.
/// </summary>
public class MediaActsTests
{
    private static AttachmentRef Media(string name, string mime) => new(name, name, mime, 2048);

    private static readonly MediaActs.Installed Everything = new(Drive: true, Plate: true);

    [Fact]
    public void APictureOffersEverythingWithForwardLast()
    {
        Assert.Equal(
            [MediaAct.Share, MediaAct.SaveToDrive, MediaAct.SendToPlate, MediaAct.Forward],
            MediaActs.For(Media("dog.jpg", "image/jpeg"), Everything));
    }

    // Plate's darkroom keeps pictures; a clip has nowhere to go there.
    [Fact]
    public void AClipIsNotSentToPlate()
    {
        Assert.DoesNotContain(MediaAct.SendToPlate, MediaActs.For(Media("clip.mp4", "video/mp4"), Everything));
    }

    [Fact]
    public void AnAppThatIsNotOnThePhoneIsNotOffered()
    {
        var acts = MediaActs.For(Media("dog.jpg", "image/jpeg"), new MediaActs.Installed(Drive: false, Plate: false));

        Assert.Equal([MediaAct.Share, MediaAct.Forward], acts);
    }

    [Fact]
    public void ARefusedFileOffersNothing()
    {
        Assert.Empty(MediaActs.For(Media("cat.jpg.apk", "image/jpeg"), Everything));
    }

    [Theory]
    [InlineData(MediaAct.Share, "Share")]
    [InlineData(MediaAct.SaveToDrive, "Save to Drive")]
    [InlineData(MediaAct.SendToPlate, "Send to Plate")]
    [InlineData(MediaAct.Forward, "Forward")]
    public void EachActSaysWhatItDoes(MediaAct act, string words)
    {
        Assert.Equal(words, MediaActs.Label(act));
    }

    // A picture keeps a name that says what it is when it leaves, never the sender's chosen one.
    [Theory]
    [InlineData("image/jpeg", "photo")]
    [InlineData("video/mp4", "video")]
    public void WhatLeavesIsNamedForWhatItIs(string mime, string name)
    {
        Assert.Equal(name, MediaActs.OutboundName(Media("../../evil", mime)));
    }

    [Theory]
    [InlineData("image/png", "A picture")]
    [InlineData("video/mp4", "A video")]
    public void TheViewerIsTitledForWhatItShows(string mime, string title)
    {
        Assert.Equal(title, MediaActs.Title(Media("x", mime)));
    }
}
