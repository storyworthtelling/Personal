using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

public class ArtistPhotoBackupRunTests
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task APhotoOnThePhoneIsUploadedUnderTheArtistsName()
    {
        var shelf = new FakeShelf();
        shelf.Put("artist-1.jpg", ArtistPhotoSource.Own, [1, 2, 3], "Northern Lanterns");
        var drive = new FakeDrive();

        var outcome = await new ArtistPhotoBackupRun(shelf, drive).RunAsync(CancellationToken.None);

        var stored = Assert.Single(drive.Files.Values);
        Assert.Equal("Northern Lanterns.jpg", stored.Name);
        Assert.Equal([1, 2, 3], stored.Bytes);
        Assert.Equal(ArtistPhotoSource.Own, stored.Copy.Source);
        Assert.Equal(1, outcome.Uploaded);
    }

    [Fact]
    public async Task AResetPhoneGetsItsPhotosBack()
    {
        var drive = new FakeDrive();
        drive.Add("d1", "Northern Lanterns.jpg", new PhotoCopy("artist-1.jpg", ArtistPhotoSource.Own, Then, ""), [7, 8]);
        var shelf = new FakeShelf();

        var outcome = await new ArtistPhotoBackupRun(shelf, drive).RunAsync(CancellationToken.None);

        var back = shelf.Photos["artist-1.jpg"];
        Assert.Equal([7, 8], back.Bytes);
        Assert.Equal(ArtistPhotoSource.Own, back.Source);
        Assert.Equal("Northern Lanterns", back.Artist);
        Assert.Equal(1, outcome.Restored);
    }

    [Fact]
    public async Task NothingChangedMovesNothing()
    {
        var shelf = new FakeShelf();
        shelf.Put("artist-1.jpg", ArtistPhotoSource.Own, [1, 2, 3], "Northern Lanterns");
        var drive = new FakeDrive();
        var run = new ArtistPhotoBackupRun(shelf, drive);
        await run.RunAsync(CancellationToken.None);
        drive.Writes = 0;

        var outcome = await run.RunAsync(CancellationToken.None);

        Assert.Equal(0, drive.Writes);
        Assert.Equal(new ArtistPhotoBackupOutcome(0, 0, 0), outcome);
    }

    [Fact]
    public async Task AChangedPhotoReplacesItsBackupInPlace()
    {
        var shelf = new FakeShelf();
        shelf.Put("artist-1.jpg", ArtistPhotoSource.Own, [1], "Northern Lanterns");
        var drive = new FakeDrive();
        var run = new ArtistPhotoBackupRun(shelf, drive);
        await run.RunAsync(CancellationToken.None);

        shelf.Put("artist-1.jpg", ArtistPhotoSource.Own, [9, 9], "Northern Lanterns", Then.AddDays(1));
        await run.RunAsync(CancellationToken.None);

        var stored = Assert.Single(drive.Files.Values);
        Assert.Equal([9, 9], stored.Bytes);
    }

    // One photo that fails is counted, and the rest still go.
    [Fact]
    public async Task OneFailureDoesNotStopTheRest()
    {
        var shelf = new FakeShelf();
        shelf.Put("artist-1.jpg", ArtistPhotoSource.Own, [1], "A");
        shelf.Put("artist-2.jpg", ArtistPhotoSource.Own, [2], "B");
        var drive = new FakeDrive { FailNames = { "A.jpg" } };

        var outcome = await new ArtistPhotoBackupRun(shelf, drive).RunAsync(CancellationToken.None);

        Assert.Equal(new ArtistPhotoBackupOutcome(1, 0, 1), outcome);
        Assert.Equal("B.jpg", Assert.Single(drive.Files.Values).Name);
    }

    [Fact]
    public async Task ARestoreTheShelfRefusesIsCountedAsFailed()
    {
        var drive = new FakeDrive();
        drive.Add("d1", "A.jpg", new PhotoCopy("artist-1.jpg", ArtistPhotoSource.Own, Then, ""), [7]);
        var shelf = new FakeShelf { Refuse = true };

        var outcome = await new ArtistPhotoBackupRun(shelf, drive).RunAsync(CancellationToken.None);

        Assert.Equal(new ArtistPhotoBackupOutcome(0, 0, 1), outcome);
    }

    [Fact]
    public void TheLogLineCarriesCountsOnly() =>
        Assert.Equal(
            "ARTIST PHOTOS backup: 2 up, 1 back, 0 failed",
            new ArtistPhotoBackupOutcome(2, 1, 0).Line());

    private sealed class FakeShelf : IArtistPhotoShelf
    {
        public Dictionary<string, (ArtistPhotoSource Source, DateTimeOffset At, byte[] Bytes, string? Artist)> Photos { get; } = [];

        public bool Refuse { get; init; }

        public void Put(string file, ArtistPhotoSource source, byte[] bytes, string? artist, DateTimeOffset? at = null) =>
            Photos[file] = (source, at ?? Then, bytes, artist);

        public IReadOnlyList<PhotoCopy> Kept() =>
            [.. Photos.Select(pair => new PhotoCopy(pair.Key, pair.Value.Source, pair.Value.At, ArtistPhotoBackup.Md5(pair.Value.Bytes)))];

        public string? ArtistOf(string file) => Photos.TryGetValue(file, out var photo) ? photo.Artist : null;

        public Stream Open(string file) => new MemoryStream(Photos[file].Bytes);

        public bool Restore(PhotoCopy copy, byte[] bytes, string? artist)
        {
            if (Refuse)
            {
                return false;
            }

            Photos[copy.File] = (copy.Source, copy.At, bytes, artist);
            return true;
        }
    }

    private sealed class FakeDrive : IArtistPhotoDrive
    {
        private int next;

        public Dictionary<string, (string Name, PhotoCopy Copy, byte[] Bytes)> Files { get; } = [];

        public HashSet<string> FailNames { get; } = [];

        public int Writes { get; set; }

        public void Add(string id, string name, PhotoCopy copy, byte[] bytes) =>
            Files[id] = (name, copy with { Md5 = ArtistPhotoBackup.Md5(bytes) }, bytes);

        public Task<IReadOnlyList<DriveArtistPhoto>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DriveArtistPhoto>>(
                [.. Files.Select(pair => new DriveArtistPhoto(new DrivePhotoCopy(pair.Key, pair.Value.Copy), pair.Value.Name))]);

        public Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(Files[id].Bytes);

        public Task CreateAsync(string name, PhotoCopy copy, Stream content, CancellationToken cancellationToken)
        {
            if (FailNames.Contains(name))
            {
                throw new HttpRequestException("refused");
            }

            Writes++;
            var bytes = Read(content);
            Files["f" + next++] = (name, copy with { Md5 = ArtistPhotoBackup.Md5(bytes) }, bytes);
            return Task.CompletedTask;
        }

        public Task ReplaceAsync(string id, PhotoCopy copy, Stream content, CancellationToken cancellationToken)
        {
            Writes++;
            var bytes = Read(content);
            Files[id] = (Files[id].Name, copy with { Md5 = ArtistPhotoBackup.Md5(bytes) }, bytes);
            return Task.CompletedTask;
        }

        private static byte[] Read(Stream content)
        {
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
