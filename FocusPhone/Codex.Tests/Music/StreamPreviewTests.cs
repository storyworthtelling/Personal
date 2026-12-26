using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>A streaming service may play a short clip from inside a song instead of the song; Score has to notice and say so.</summary>
public class StreamPreviewTests
{
    [Fact]
    public void TheLogSaysAPreviewPlayedAndWhy()
    {
        Assert.Equal("TIDAL START played after 2 s, at 1 s of 214 s",
            StreamStartLine.Played("TIDAL", TimeSpan.FromSeconds(2), 1.4, 214, null));
        Assert.Equal("TIDAL START played after 2 s, at 1 s of an unknown length, a preview only (access-tier)",
            StreamStartLine.Played("TIDAL", TimeSpan.FromSeconds(2), 1.4, null, StreamPreview.AccessTier));
    }

    [Fact]
    public void EachReasonHasItsOwnSentence()
    {
        var bodies = Enum.GetValues<StreamPreview>().Select(preview => StreamPreviews.Notice(preview, "TIDAL").Body).ToList();
        Assert.Equal(bodies.Count, bodies.Distinct().Count());
    }
}
