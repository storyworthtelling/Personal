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

    private static readonly MediaActs.Installed Everything = new(Drive: true, Plate: true, Photos: true);

    private static readonly MediaActs.Installed Nothing = new(Drive: false, Plate: false, Photos: false);

    [Fact]
    public void TheBarSharesSavesAndForwardsWithForwardLast()
    {
        Assert.Equal([MediaAct.Share, MediaAct.Save, MediaAct.Forward], MediaActs.For(Media("dog.jpg", "image/jpeg"), Everything));
        Assert.Equal([MediaAct.Share, MediaAct.Save, MediaAct.Forward], MediaActs.For(Media("clip.mp4", "video/mp4"), Nothing));
    }

    [Fact]
    public void APictureCanBeSavedToPhotosPlateDriveOrThisPhone()
    {
        Assert.Equal(
            [MediaAct.SaveToPhotos, MediaAct.SendToPlate, MediaAct.SaveToDrive, MediaAct.SaveToPhone],
            MediaActs.Places(Media("dog.jpg", "image/jpeg"), Everything));
    }

    // Plate's darkroom keeps videos too now (owner's approval, Dec 2026), so a clip goes everywhere a picture does.
    [Fact]
    public void AClipCanBeSavedToPhotosPlateDriveOrThisPhone()
    {
        Assert.Equal(
            [MediaAct.SaveToPhotos, MediaAct.SendToPlate, MediaAct.SaveToDrive, MediaAct.SaveToPhone],
            MediaActs.Places(Media("clip.mp4", "video/mp4"), Everything));
    }

    // The approved card says what Plate does with it, since Plate is the one place that doesn't keep it at once.
    [Fact]
    public void OnlyPlateExplainsItselfOnTheCard()
    {
        Assert.Equal("Waits in the Darkroom until you send it", MediaActs.Detail(MediaAct.SendToPlate));
        Assert.Null(MediaActs.Detail(MediaAct.SaveToPhotos));
        Assert.Null(MediaActs.Detail(MediaAct.SaveToPhone));
    }

    [Fact]
    public void AnAppThatIsNotOnThePhoneIsNotOfferedButThePhoneAlwaysIs()
    {
        Assert.Equal([MediaAct.SaveToPhone], MediaActs.Places(Media("dog.jpg", "image/jpeg"), Nothing));
    }

    [Fact]
    public void ARefusedFileOffersNothing()
    {
        Assert.Empty(MediaActs.For(Media("cat.jpg.apk", "image/jpeg"), Everything));
        Assert.Empty(MediaActs.Places(Media("cat.jpg.apk", "image/jpeg"), Everything));
    }

    [Theory]
    [InlineData(MediaAct.Share, "Share")]
    [InlineData(MediaAct.Save, "Save")]
    [InlineData(MediaAct.SaveToPhotos, "Google Photos")]
    [InlineData(MediaAct.SendToPlate, "Plate")]
    [InlineData(MediaAct.SaveToDrive, "Drive")]
    [InlineData(MediaAct.SaveToPhone, "This phone")]
    [InlineData(MediaAct.Forward, "Forward")]
    public void EachActSaysWhatItDoes(MediaAct act, string words)
    {
        Assert.Equal(words, MediaActs.Label(act));
    }

    [Theory]
    [InlineData("image/jpeg", "Save the picture")]
    [InlineData("video/mp4", "Save the video")]
    public void TheSaveCardSaysWhatItSaves(string mime, string title)
    {
        Assert.Equal(title, MediaActs.SaveTitle(Media("x", mime)));
    }

    // A saved picture lands with the phone's pictures, a clip with its movies, each in Post's own folder.
    [Theory]
    [InlineData("image/jpeg", "Pictures/Post")]
    [InlineData("video/mp4", "Movies/Post")]
    public void SavedToThePhoneItLandsInPostsFolder(string mime, string folder)
    {
        Assert.Equal(folder, MediaActs.PhoneFolder(Media("x", mime)));
    }

    // Named for when it was saved and what it is, never the name its sender chose.
    [Theory]
    [InlineData("image/jpeg", "post_20261218_160502.jpg")]
    [InlineData("image/png", "post_20261218_160502.png")]
    [InlineData("image/heic", "post_20261218_160502.heic")]
    [InlineData("video/mp4", "post_20261218_160502.mp4")]
    [InlineData("video/3gpp", "post_20261218_160502.3gp")]
    [InlineData("image/x-unknown", "post_20261218_160502.jpg")]
    [InlineData("video/x-unknown", "post_20261218_160502.mp4")]
    public void SavedToThePhoneItIsNamedForWhenAndWhat(string mime, string name)
    {
        Assert.Equal(name, MediaActs.PhoneName(Media("../../evil.exe", mime), new DateTime(2026, 12, 18, 16, 5, 2)));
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
