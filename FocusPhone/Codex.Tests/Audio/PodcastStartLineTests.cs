using Codex.Domain.Audio;
using Xunit;

namespace Codex.Tests.Audio;

public class PodcastStartLineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AnEpisodeWithNoSavedPlaceStartsAtTheBeginning() =>
        Assert.Equal("PODCAST START from the beginning: no saved place", PodcastStartLine.For(null, TimeSpan.Zero, Now));

    [Fact]
    public void AFinishedOneStartsOver() =>
        Assert.Equal("PODCAST START from the beginning: finished before",
            PodcastStartLine.For(new("e", TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(60), Now), TimeSpan.Zero, Now));

    [Fact]
    public void AResumedOneSaysWhereAndHowOldThePlaceIs() =>
        Assert.Equal("PODCAST START at 725 s of 3600 s, saved 180 min ago",
            PodcastStartLine.For(new("e", TimeSpan.FromSeconds(740), TimeSpan.FromHours(1), Now.AddHours(-3)), TimeSpan.FromSeconds(725), Now));

    [Fact]
    public void AnUnknownLengthIsSaid() =>
        Assert.Equal("PODCAST START at 725 s of an unknown length, saved 0 min ago",
            PodcastStartLine.For(new("e", TimeSpan.FromSeconds(725), null, Now), TimeSpan.FromSeconds(725), Now));
}
