using Folio.Domain.Outlines;

namespace Folio.Tests.Outlines;

/// <summary>What one part of an outline's reading holds, and the words the phone and the page give it.</summary>
public class OutlineReadingTests
{
    private const string Pace = """
        {"standing": "work", "line": "Chapters 12 to 16 are all travel with nothing at stake.",
         "assessment": "The first half climbs.\n\nThen it rests too long.",
         "points": [{"heading": "Where it sags", "text": "The road to the coast has no pursuit."}],
         "lookAt": [{"action": "Give the journey something at stake by chapter 13", "where": "Ch. 12 to 16"}],
         "beats": [{"label": "Chapter 1", "tension": 0.2, "driver": "the cold furnace"}, {"label": "Chapter 2", "tension": 1.4}],
         "sags": [{"from": 1, "to": 2, "why": "all travel"}, {"from": 2, "to": 9, "why": "past the end"}], "fixed": [2, 9]}
        """;

    [Theory]
    [InlineData(OutlinePart.Structure, OutlineStanding.Good, "Holds")]
    [InlineData(OutlinePart.Arcs, OutlineStanding.Work, "Thin")]
    [InlineData(OutlinePart.Pace, OutlineStanding.Work, "Sags")]
    [InlineData(OutlinePart.Market, OutlineStanding.Good, "Sells")]
    [InlineData(OutlinePart.Continuity, OutlineStanding.Broken, "Breaks")]
    public void EachPartHasItsOwnWordForHowItStands(OutlinePart part, OutlineStanding standing, string word) =>
        Assert.Equal(word, OutlineWords.Verdict(part, standing));

    [Fact]
    public void EveryPartAndStandingHasAWord()
    {
        foreach (var part in OutlineParts.All)
            foreach (var standing in Enum.GetValues<OutlineStanding>())
                Assert.NotEmpty(OutlineWords.Verdict(part, standing));
    }

    [Fact]
    public void AReplyIsReadWithItsBeatsInRangeAndOnlyTheFixesItWasShown()
    {
        var read = OutlineReply.Parse(OutlinePart.Pace, "Here it is:\n" + Pace, shown: ["Cut the feast", "Move the letter"]);

        Assert.Equal(OutlineStanding.Work, read.Standing);
        Assert.Equal("Chapters 12 to 16 are all travel with nothing at stake.", read.Line);
        Assert.Equal("Where it sags", Assert.Single(read.Points).Heading);
        Assert.Equal("Ch. 12 to 16", Assert.Single(read.LookAt).Where);
        Assert.Equal([0.2, 1.0], read.Beats.Select(beat => beat.Tension));
        Assert.Equal(["Move the letter"], read.Fixed);
        Assert.Equal(new OutlineSag(1, 2, "all travel"), Assert.Single(read.Sags));
    }

    [Theory]
    [InlineData("I could not read it.")]
    [InlineData("""{"standing": "good", "line": "", "assessment": "Fine."}""")]
    [InlineData("""{"standing": "splendid", "line": "It holds.", "assessment": "Fine."}""")]
    [InlineData("""{"standing": "good", "line": "It holds.", "assessment": " "}""")]
    public void AShortOrUnreadableReplyIsAFailedPassNotAShorterOne(string reply) =>
        Assert.Throws<InvalidOperationException>(() => OutlineReply.Parse(OutlinePart.Structure, reply, []));

    [Fact]
    public void AReadingIsStoredAndReadBackWhole()
    {
        var read = OutlineReply.Parse(OutlinePart.Pace, Pace, ["a", "b"]);
        var back = OutlineReadingCodec.Read(OutlineReadingCodec.Write([read]));

        Assert.Equal(read.Line, Assert.Single(back).Line);
        Assert.Equal(OutlinePart.Pace, back[0].Part);
        Assert.Equal("the cold furnace", back[0].Beats[0].Driver);
        Assert.Empty(OutlineReadingCodec.Read("not json"));
        Assert.Empty(OutlineReadingCodec.Read(null));
    }

    [Theory]
    [InlineData(OutlineStanding.Work, OutlineStanding.Good, "Up from Sags")]
    [InlineData(OutlineStanding.Good, OutlineStanding.Broken, "Down from Holds")]
    [InlineData(OutlineStanding.Work, OutlineStanding.Work, "No change since the last outline")]
    public void ALaterOutlineSaysWhatMoved(OutlineStanding before, OutlineStanding now, string words) =>
        Assert.Equal(words, OutlineWords.Moved(OutlinePart.Pace, before, now));

    [Theory]
    [InlineData("The Ember Charter, outline.docx", "The Ember Charter")]
    [InlineData("The Ember Charter - Outline", "The Ember Charter")]
    [InlineData("Outline: The Ember Charter", "The Ember Charter")]
    [InlineData("The Ember Charter (outline v2)", "The Ember Charter")]
    [InlineData("Outline", "Outline")]
    [InlineData("The Outliner", "The Outliner")]
    public void ATitleLosesTheWordOutline(string file, string title) => Assert.Equal(title, OutlineTitle.From(file));
}
