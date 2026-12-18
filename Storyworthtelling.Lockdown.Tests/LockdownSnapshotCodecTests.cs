using System.Text.Json;
using Storyworthtelling.Lockdown;

namespace Storyworthtelling.Lockdown.Tests;

public class LockdownSnapshotCodecTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    internal static LockdownSnapshot Sample() => new()
    {
        WrittenAtUtc = Noon,
        UnlockDelay = TimeSpan.FromHours(6),
        DebuggingLockedDown = true,
        ApprovedAppsSeeded = true,
        ApprovedApps = ["com.example.notes", "com.example.maps"],
        SuspendedApps = ["com.example.game"],
        SignInSites = ["signin.example.com"],
        ResetProtectionAccounts = ["100000000000000000001"],
        PlayRatings = JsonDocument.Parse("""{"entries":[{"package":"com.example.notes","rating":"Everyone"}]}""").RootElement,
    };

    [Fact]
    public void ASnapshotRoundTrips()
    {
        var read = LockdownSnapshotCodec.Read(LockdownSnapshotCodec.Write(Sample()));

        Assert.Equal(LockdownReadStatus.Read, read.Status);
        var snapshot = read.Snapshot!;
        Assert.Equal(Noon, snapshot.WrittenAtUtc);
        Assert.Equal(TimeSpan.FromHours(6), snapshot.UnlockDelay);
        Assert.True(snapshot.DebuggingLockedDown);
        Assert.True(snapshot.ApprovedAppsSeeded);
        Assert.Equal(["com.example.maps", "com.example.notes"], snapshot.ApprovedApps);
        Assert.Equal(["com.example.game"], snapshot.SuspendedApps);
        Assert.Equal(["signin.example.com"], snapshot.SignInSites);
        Assert.Equal(["100000000000000000001"], snapshot.ResetProtectionAccounts);
        Assert.Equal("Everyone", snapshot.PlayRatings!.Value.GetProperty("entries")[0].GetProperty("rating").GetString());
    }

    [Fact]
    public void ListsAreWrittenSortedAndOnce()
    {
        var snapshot = Sample() with { ApprovedApps = ["b.example", "a.example", "b.example"] };

        var read = LockdownSnapshotCodec.Read(LockdownSnapshotCodec.Write(snapshot)).Snapshot!;

        Assert.Equal(["a.example", "b.example"], read.ApprovedApps);
    }

    [Fact]
    public void ADefaultUnlockDelayStaysUnset()
    {
        var read = LockdownSnapshotCodec.Read(LockdownSnapshotCodec.Write(Sample() with { UnlockDelay = null })).Snapshot!;

        Assert.Null(read.UnlockDelay);
    }

    [Fact]
    public void AnEmptyListIsReadAsEmpty()
    {
        var read = LockdownSnapshotCodec.Read(LockdownSnapshotCodec.Write(Sample() with { SuspendedApps = [] })).Snapshot!;

        Assert.Empty(read.SuspendedApps);
    }

    [Fact]
    public void AFieldANewerBuildWroteIsKeptOnTheWayBack()
    {
        var text = LockdownSnapshotCodec.Write(Sample());
        var withExtra = text.TrimEnd().TrimEnd('}') + """, "childProfile": {"name": "example"} }""";

        var read = LockdownSnapshotCodec.Read(withExtra).Snapshot!;
        var rewritten = LockdownSnapshotCodec.Write(read);

        Assert.Contains("childProfile", rewritten);
    }

    [Fact]
    public void ANewerSchemaIsRefused()
    {
        var text = LockdownSnapshotCodec.Write(Sample() with { Schema = LockdownSnapshot.CurrentSchema + 1 });

        var read = LockdownSnapshotCodec.Read(text);

        Assert.Equal(LockdownReadStatus.NewerSchema, read.Status);
        Assert.Null(read.Snapshot);
        Assert.True(LockdownSnapshotCodec.IsNewerSchema(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"Schema": "one"}""")]
    public void TextThatIsNotASnapshotIsUnreadable(string text)
    {
        Assert.Equal(LockdownReadStatus.Unreadable, LockdownSnapshotCodec.Read(text).Status);
        Assert.False(LockdownSnapshotCodec.IsNewerSchema(text));
    }

    [Fact]
    public void TheFingerprintIgnoresWhenItWasWritten()
    {
        var earlier = Sample();
        var later = Sample() with { WrittenAtUtc = Noon.AddHours(3) };

        Assert.Equal(LockdownSnapshotCodec.Fingerprint(earlier), LockdownSnapshotCodec.Fingerprint(later));
    }

    [Fact]
    public void TheFingerprintIgnoresOrderButNotContent()
    {
        var reordered = Sample() with { ApprovedApps = ["com.example.notes", "com.example.maps"] };
        var changed = Sample() with { SuspendedApps = ["com.example.game", "com.example.video"] };

        Assert.Equal(LockdownSnapshotCodec.Fingerprint(Sample()), LockdownSnapshotCodec.Fingerprint(reordered));
        Assert.NotEqual(LockdownSnapshotCodec.Fingerprint(Sample()), LockdownSnapshotCodec.Fingerprint(changed));
    }
}
