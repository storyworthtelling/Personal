using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// A picture sent from Post to Plate (Phase 2, release 1) waits in the darkroom like a capture, to be edited, sent
/// or deleted there. Only a suite app may send one, and the darkroom keeps JPEGs, so anything else is re-encoded.
/// </summary>
public class DarkroomIntakeTests
{
    [Fact]
    public void TheContractIsAGuardedComponentOfPlate()
    {
        Assert.Equal(PolicyContext.PlatePackage + ".DarkroomIntakeActivity", DarkroomIntake.Activity);
        Assert.Equal(PolicyContext.PlatePackage + ".SEND_TO_DARKROOM", DarkroomIntake.Permission);
    }

    [Theory]
    [InlineData("image/jpeg", IntakeKind.Keep)]
    [InlineData("image/jpg", IntakeKind.Keep)]
    [InlineData("image/png", IntakeKind.Reencode)]
    [InlineData("image/heic", IntakeKind.Reencode)]
    [InlineData("image/gif", IntakeKind.Reencode)]
    [InlineData("video/mp4", IntakeKind.Refuse)]
    [InlineData("application/pdf", IntakeKind.Refuse)]
    [InlineData(null, IntakeKind.Refuse)]
    public void TheDarkroomKeepsJpegsAndReencodesOtherPictures(string? mime, IntakeKind kind)
    {
        Assert.Equal(kind, DarkroomIntake.Plan(mime));
    }

    [Fact]
    public void ANewerSenderIsRefusedAndAnOlderOneRead()
    {
        Assert.True(DarkroomIntake.Reads(DarkroomIntake.Version));
        Assert.True(DarkroomIntake.Reads(0));
        Assert.False(DarkroomIntake.Reads(DarkroomIntake.Version + 1));
    }

    // The darkroom's sweep puts back any .jpg it doesn't list, so a picture whose listing a busy Plate wrote over
    // still comes back.
    [Fact]
    public void AnArrivalIsNamedSoTheSweepFindsIt()
    {
        var name = DarkroomIntake.FileName(new DateTime(2026, 12, 12, 9, 30, 5, 250));

        Assert.Equal("20261212_093005_250_post.jpg", name);
        var swept = DarkroomSweep.Recover(Darkroom.Empty, [new SweptFile(name, DateTime.Now)]);
        Assert.Single(swept.Items);
    }
}
