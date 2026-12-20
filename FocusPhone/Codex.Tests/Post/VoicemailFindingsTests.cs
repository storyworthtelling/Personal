using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Where a voicemail's recording is (Release 2, owner's answer "Not sure, find out"): each voicemail Post sees is
/// counted once by the road it came and what it carried, so the weekly log loop says where the audio lives. Counts and
/// kinds only, never a number or a word of the message.
/// </summary>
public class VoicemailFindingsTests
{
    [Fact]
    public void EachVoicemailIsCountedOnce()
    {
        VoicemailSeen[] seen =
        [
            new("vm1", VoicemailRoute.CallLog, Words: false, Recording: true),
            new("fivm:2", VoicemailRoute.FiText, Words: true, Recording: false),
        ];

        var first = VoicemailFindings.Sort(seen, []);
        var second = VoicemailFindings.Sort(seen, first.Remembered);

        Assert.Equal(2, first.Fresh.Count);
        Assert.Empty(second.Fresh);
    }

    [Fact]
    public void TheMemoryKeepsTheNewest()
    {
        var many = Enumerable.Range(0, VoicemailFindings.Keep + 10)
            .Select(i => new VoicemailSeen($"vm{i}", VoicemailRoute.CallLog, false, false)).ToList();

        var sorted = VoicemailFindings.Sort(many, []);

        Assert.Equal(VoicemailFindings.Keep, sorted.Remembered.Count);
        Assert.Contains($"vm{VoicemailFindings.Keep + 9}", sorted.Remembered);
        Assert.DoesNotContain("vm0", sorted.Remembered);
    }

    [Fact]
    public void TheLineSaysEachRoadAndWhatItCarried()
    {
        VoicemailSeen[] fresh =
        [
            new("a", VoicemailRoute.CallLog, Words: false, Recording: true),
            new("b", VoicemailRoute.CallLog, Words: true, Recording: true),
            new("c", VoicemailRoute.FiText, Words: true, Recording: false),
            new("d", VoicemailRoute.Notification, Words: false, Recording: false),
        ];

        Assert.Equal(
            "VOICEMAILS 4 new: call log 2 (1 with words, 2 with a recording); Fi text 1 (1 with words, 0 with a recording); notification 1 (0 with words, 0 with a recording)",
            VoicemailFindings.Line(fresh));
    }

    [Fact]
    public void NothingNewSaysNothing() => Assert.Null(VoicemailFindings.Line([]));

    [Fact]
    public void TheLineCarriesNoDigitButItsCounts()
    {
        var line = VoicemailFindings.Line([new("fivm:2125550101:1765000000:ABCD", VoicemailRoute.FiText, true, false)])!;

        Assert.DoesNotContain("212", line);
        Assert.DoesNotContain("ABCD", line);
    }

    [Theory]
    [InlineData("phone_voicemail", null, true)]
    [InlineData("VoiceMail_Channel", null, true)]
    [InlineData("missed_calls", "voicemail", true)]
    [InlineData("missed_calls", "call", false)]
    [InlineData(null, null, false)]
    public void ANoticeIsAVoicemailByItsChannelOrCategory(string? channel, string? category, bool expected) =>
        Assert.Equal(expected, VoicemailFindings.IsVoicemailNotice(channel, category));
}
