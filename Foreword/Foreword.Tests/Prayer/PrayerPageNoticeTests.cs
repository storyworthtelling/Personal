using Foreword.Domain.Prayer;
using Xunit;

namespace Foreword.Tests.Prayer;

/// <summary>The list page is never a blank sheet: when nothing prints, it says why and where to add something.</summary>
public class PrayerPageNoticeTests
{
    private static readonly DateOnly Day = new(2026, 9, 6);

    private static PrayerDocument Nothing() => new() { Date = Day };

    [Fact]
    public void APageWithSomethingOnItNeedsNoNotice()
    {
        var document = Nothing() with { Rotations = [new RotationPicked("Missionaries", PrayerText.Of("the Boyd family"), "2 of 9")] };

        Assert.Equal(string.Empty, PrayerPageNotice.For(PrayerArchiveStatus.Loaded, passphraseSet: true, document));
    }

    [Fact]
    public void AnEmptyListSaysWhereToAddToIt()
    {
        var notice = PrayerPageNotice.For(PrayerArchiveStatus.Loaded, passphraseSet: true, Nothing());

        Assert.Contains("Add to the list", notice);
        Assert.Contains("Settings", notice);
    }

    [Fact]
    public void AListThatWouldNotOpenSaysSoAndThatNothingChanged()
    {
        Assert.Contains("passphrase", PrayerPageNotice.For(PrayerArchiveStatus.WrongPassphrase, passphraseSet: true, Nothing()));
        Assert.Contains("couldn’t be read", PrayerPageNotice.For(PrayerArchiveStatus.Corrupt, passphraseSet: true, Nothing()));
        Assert.Contains("Nothing on it was changed", PrayerPageNotice.For(PrayerArchiveStatus.Corrupt, passphraseSet: true, Nothing()));
    }

    [Fact]
    public void NoPassphraseSaysToEnterOne() =>
        Assert.Contains("vault passphrase", PrayerPageNotice.For(PrayerArchiveStatus.Empty, passphraseSet: false, Nothing()));

    [Fact]
    public void ALockedListIsSaidEvenOverAPastoralLine()
    {
        var document = Nothing() with { Lead = PrayerText.Of("A short list this morning.") };

        Assert.NotEqual(string.Empty, PrayerPageNotice.For(PrayerArchiveStatus.WrongPassphrase, passphraseSet: true, document));
    }

    [Fact]
    public void ThePastoralLineAloneIsNotAList() =>
        Assert.NotEqual(string.Empty, PrayerPageNotice.For(
            PrayerArchiveStatus.Loaded, passphraseSet: true, Nothing() with { Lead = PrayerText.Of("A quiet morning.") }));
}
