using Constitution.Domain.Today;

namespace Constitution.Tests.Today;

/// <summary>
/// Today's Deliver now button and the line it leaves on the page. The words are fixed copy: a sentence in sentence case, with a full stop,
/// no digits (a count would travel through Quantities) and no "please".
/// </summary>
public class DeliverNowWordsTests
{
    [Fact]
    public void TheButtonIsLabelledDeliverNow()
    {
        Assert.Equal("Deliver now", DeliverNowWords.Label);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLineIsASentenceInSentenceCase(bool planned)
    {
        var line = DeliverNowWords.Line(planned);

        Assert.True(char.IsUpper(line[0]), line);
        Assert.EndsWith(".", line);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoLineCarriesADigitOrPlease(bool planned)
    {
        var line = DeliverNowWords.Line(planned);

        Assert.DoesNotContain(line, character => char.IsDigit(character));
        Assert.DoesNotContain("please", line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThePlannedLineSaysTheWeekWasSent()
    {
        Assert.Equal("The week is planned and sent to the tablet.", DeliverNowWords.Line(planned: true));
    }

    [Fact]
    public void TheNotPlannedLinePointsAtTheWaitingPage()
    {
        Assert.Equal("The week was not planned. The Waiting page says why.", DeliverNowWords.Line(planned: false));
    }

    [Fact]
    public void WorkingIsAStatusSentenceNotASpinner()
    {
        Assert.Equal("Delivering the week…", DeliverNowWords.Working);
    }
}
