using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class ArtistPhotoBackupTests
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static PhotoCopy Copy(string file, ArtistPhotoSource source, int day, string md5) =>
        new(file, source, Then.AddDays(day), md5);

    [Fact]
    public void APhotoOnlyOnThePhoneGoesUp()
    {
        var plan = ArtistPhotoBackup.Plan([Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "a")], []);

        Assert.Equal("artist-1.jpg", Assert.Single(plan.Create).File);
        Assert.Empty(plan.Replace);
        Assert.Empty(plan.Restore);
    }

    [Fact]
    public void APhotoOnlyInDriveComesBack()
    {
        var plan = ArtistPhotoBackup.Plan([], [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.Tidal, 0, "a"))]);

        Assert.Equal("d1", Assert.Single(plan.Restore).Id);
        Assert.Empty(plan.Create);
    }

    [Fact]
    public void TheSamePhotoInBothPlacesMovesNothing()
    {
        var plan = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "a")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "a"))]);

        Assert.True(plan.IsEmpty);
    }

    [Fact]
    public void AChangedPhotoOnThePhoneReplacesTheBackup()
    {
        var plan = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.Own, 5, "new")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "old"))]);

        var replace = Assert.Single(plan.Replace);
        Assert.Equal("d1", replace.Id);
        Assert.Equal("new", replace.Copy.Md5);
    }

    // After a reset Score may find a photo for an artist before the restore has run; the owner's own still wins.
    [Fact]
    public void TheOwnersBackedUpPhotoBeatsOneFoundSinceOnThePhone()
    {
        var plan = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.Deezer, 9, "found")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "mine"))]);

        Assert.Equal("d1", Assert.Single(plan.Restore).Id);
        Assert.Empty(plan.Replace);
    }

    [Fact]
    public void TheOwnersPhotoOnThePhoneReplacesAFoundBackupWhateverItsDate()
    {
        var plan = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "mine")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.ArtistSite, 9, "found"))]);

        Assert.Equal("d1", Assert.Single(plan.Replace).Id);
    }

    [Fact]
    public void BetweenTwoFoundPhotosTheNewerWins()
    {
        var newerInDrive = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.Deezer, 1, "phone")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.ArtistSite, 3, "drive"))]);
        var newerOnPhone = ArtistPhotoBackup.Plan(
            [Copy("artist-1.jpg", ArtistPhotoSource.ArtistSite, 3, "phone")],
            [new DrivePhotoCopy("d1", Copy("artist-1.jpg", ArtistPhotoSource.Deezer, 1, "drive"))]);

        Assert.Single(newerInDrive.Restore);
        Assert.Single(newerOnPhone.Replace);
    }

    // Two copies of one artist in Drive (a run that never heard its answer, then tried again): the newest is the one.
    [Fact]
    public void OfTwoBackupsOfOneArtistTheNewestIsRead()
    {
        var plan = ArtistPhotoBackup.Plan(
            [],
            [
                new DrivePhotoCopy("old", Copy("artist-1.jpg", ArtistPhotoSource.Own, 0, "a")),
                new DrivePhotoCopy("new", Copy("artist-1.jpg", ArtistPhotoSource.Own, 4, "b")),
            ]);

        Assert.Equal("new", Assert.Single(plan.Restore).Id);
    }

    [Fact]
    public void TheDriveNameIsTheArtistWhereItIsKnown()
    {
        Assert.Equal("Northern Lanterns.jpg", ArtistPhotoBackup.DriveName("Northern Lanterns", "artist-1.jpg"));
        Assert.Equal("artist-1.jpg", ArtistPhotoBackup.DriveName(null, "artist-1.jpg"));
        Assert.Equal("AC-DC.jpg", ArtistPhotoBackup.DriveName("AC/DC", "artist-1.jpg"));
    }

    [Fact]
    public void TheArtistIsReadBackFromTheDriveName()
    {
        Assert.Equal("Northern Lanterns", ArtistPhotoBackup.ArtistFrom("Northern Lanterns.jpg", "artist-1.jpg"));
        Assert.Null(ArtistPhotoBackup.ArtistFrom("artist-1.jpg", "artist-1.jpg"));
    }

    [Fact]
    public void TheMarksOnADriveFileRoundTrip()
    {
        var copy = Copy("artist-1.jpg", ArtistPhotoSource.ArtistSite, 2, "a");

        var back = ArtistPhotoBackup.FromMarks("d1", ArtistPhotoBackup.Marks(copy), "a");

        Assert.Equal(new DrivePhotoCopy("d1", copy), back);
    }

    [Fact]
    public void AFileWithoutOurMarksIsNotAPhotoOfOurs()
    {
        Assert.Null(ArtistPhotoBackup.FromMarks("d1", new Dictionary<string, string>(), "a"));
        Assert.Null(ArtistPhotoBackup.FromMarks("d1", null, "a"));
        Assert.Null(ArtistPhotoBackup.FromMarks(
            "d1", new Dictionary<string, string> { [ArtistPhotoBackup.FileKey] = "../escape.jpg" }, "a"));
    }

    // A source or date that won't read keeps the photo, counted as found long ago, so anything newer wins.
    [Fact]
    public void AMarkThatWontReadKeepsThePhoto()
    {
        var back = ArtistPhotoBackup.FromMarks(
            "d1",
            new Dictionary<string, string>
            {
                [ArtistPhotoBackup.FileKey] = "artist-1.jpg",
                [ArtistPhotoBackup.SourceKey] = "Napster",
                [ArtistPhotoBackup.AtKey] = "yesterday",
            },
            "a");

        Assert.NotNull(back);
        Assert.Equal(ArtistPhotoSource.ArtistSite, back.Copy.Source);
        Assert.Equal(DateTimeOffset.MinValue, back.Copy.At);
    }

    [Fact]
    public void TheBookKeepsTheArtistsNameForTheBackup()
    {
        var book = ArtistPhotoBook.Empty.Kept("artist-1.jpg", ArtistPhotoSource.Own, Then, "Northern Lanterns");

        var back = ArtistPhotoBook.Read(book.Write());

        Assert.Equal("Northern Lanterns", back.ArtistOf("artist-1.jpg"));
        Assert.Equal(Then, back.KeptAt("artist-1.jpg"));
        Assert.Null(back.ArtistOf("artist-2.jpg"));
    }
}
