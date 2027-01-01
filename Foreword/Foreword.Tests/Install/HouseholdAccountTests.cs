using Foreword.Infrastructure.Install;
using Storyworthtelling.Voice;
using Xunit;

namespace Foreword.Tests.Install;

/// <summary>
/// Whose phone this is comes from who owns the vault file in Drive. Nothing stamps an owner inside the vault any more, so
/// a phone that read only the stamp never learned it was the owner's and never looked for the reading plan.
/// </summary>
public class HouseholdAccountTests
{
    private const string Me = "alex@example.com";
    private const string Other = "sam@example.com";

    [Theory]
    [InlineData("", "")]
    [InlineData("", Other)]
    [InlineData(Other, Other)]
    public void TheAccountThatOwnsTheVaultFileIsTheHouseholds(string stamped, string known) =>
        Assert.Equal(Me, HouseholdAccount.After(DriveFileOwnership.Owned, Me, stamped, known));

    [Theory]
    [InlineData("", "", "")]
    [InlineData("", Me, "")]
    [InlineData(Me, "", "")]
    [InlineData("", Other, Other)]
    [InlineData(Other, "", Other)]
    public void AnAccountTheVaultWasSharedWithIsNeverTheHouseholds(string stamped, string known, string expected) =>
        Assert.Equal(expected, HouseholdAccount.After(DriveFileOwnership.Shared, Me, stamped, known));

    [Theory]
    [InlineData("", Other, Other)]
    [InlineData(Me, "", Me)]
    public void WithNoAnswerFromDriveWhatWasKnownStands(string stamped, string known, string expected) =>
        Assert.Equal(expected, HouseholdAccount.After(DriveFileOwnership.None, Me, stamped, known));

    [Fact]
    public void NobodySignedInChangesNothing() =>
        Assert.Equal(Other, HouseholdAccount.After(DriveFileOwnership.Owned, " ", "", Other));
}
