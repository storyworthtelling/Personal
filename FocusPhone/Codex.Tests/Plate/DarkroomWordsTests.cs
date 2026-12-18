using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// A Darkroom cell said aloud (audit W9.3, report 10 §7). Plate holds the only copy of each picture and a cull ends in
/// a send or a delete, so which ones are chosen has to be heard, not only seen as a wash.
/// </summary>
public class DarkroomWordsTests
{
    private static readonly DateTime Now = new(2026, 3, 4, 15, 0, 0);

    [Fact]
    public void APictureSaysWhatItIsAndWhenItWasTaken() =>
        Assert.Equal("Photo, 2h ago", DarkroomWords.Cell(DarkroomItem.Photo("a", Now.AddHours(-2)), chosen: false, Now));

    [Fact]
    public void AChosenPictureSaysSo() =>
        Assert.EndsWith(", chosen", DarkroomWords.Cell(DarkroomItem.Photo("a", Now.AddHours(-2)), chosen: true, Now));

    [Fact]
    public void AVideoSaysItsLength() =>
        Assert.Equal("Video, 42 seconds, 2h ago",
            DarkroomWords.Cell(DarkroomItem.Video("v", Now.AddHours(-2), TimeSpan.FromSeconds(42)), chosen: false, Now));

    // A video the sweep put back has no length on record: it is still a video.
    [Fact]
    public void AVideoWithNoLengthSaysNone() =>
        Assert.Equal("Video, 2h ago",
            DarkroomWords.Cell(DarkroomItem.Video("v", Now.AddHours(-2), TimeSpan.Zero), chosen: false, Now));

    [Fact]
    public void FromPostSaysWhoSentIt() =>
        Assert.Equal("From Post · Marta Quill · 4:12 pm",
            DarkroomWords.Origin(DarkroomItem.Video("v.mp4", new DateTime(2026, 3, 4, 16, 12, 0), TimeSpan.Zero) with { From = "Marta Quill" }));

    [Fact]
    public void PlatesOwnCaptureSaysOnlyWhen() =>
        Assert.Equal("4:12 pm",
            DarkroomWords.Origin(DarkroomItem.Video("v.mp4", new DateTime(2026, 3, 4, 16, 12, 0), TimeSpan.Zero)));
}
