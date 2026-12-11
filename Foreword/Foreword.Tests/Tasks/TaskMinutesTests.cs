using System.Net;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// Every task has a time estimate. Claude suggests it and the owner can change it; with no key, or no
/// answer, a plain guess from the words stands in, so a chore always has a size the planner can fit
/// into a gap.
/// </summary>
public class TaskMinutesTests
{
    private static ForewordTask Task(string title, int? minutes = null) =>
        new() { Id = "t", Title = title, Kind = TaskKind.Once, Minutes = minutes };

    [Fact]
    public void TheOwnersEstimateWins()
    {
        Assert.Equal(25, TaskMinutes.For(Task("Wipe the counters", 25)));
    }

    [Theory]
    [InlineData("Empty the dishwasher", 10)]
    [InlineData("Vacuum the stairs", 20)]
    [InlineData("Clean the bathroom", 30)]
    [InlineData("Call the school", 10)]
    [InlineData("Water the plants", 10)]
    [InlineData("Mow the lawn", 45)]
    public void WithNoEstimateTheWordsGiveAGuess(string title, int expected)
    {
        Assert.Equal(expected, TaskMinutes.For(Task(title)));
    }

    [Fact]
    public void ATaskNobodyCanSizeIsTenMinutes()
    {
        Assert.Equal(TaskMinutes.Default, TaskMinutes.For(Task("Zxqv")));
        Assert.Equal(10, TaskMinutes.Default);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ANonsenseEstimateFallsBackToTheGuess(int minutes)
    {
        Assert.Equal(TaskMinutes.Default, TaskMinutes.For(Task("Zxqv", minutes)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(90, 90)]
    [InlineData(600, 240)]
    public void AnEstimateIsKeptWithinAWorkingDay(int given, int expected)
    {
        Assert.Equal(expected, TaskMinutes.Clamp(given));
    }
}

public class TaskMinutesReadingTests
{
    private static ClaudeTaskReader Reader(string reply) =>
        new(new HttpClient(new ReplyHandler(reply)),
            Options.Create(new AnthropicOptions { ApiKey = "key", Model = "m" }),
            NullLogger<ClaudeTaskReader>.Instance);

    [Fact]
    public async Task TheReplyNamesHowLongItTakes()
    {
        var task = await Reader("""{"title":"Wipe the counters","kind":"once","minutes":15}""").Read("wipe the counters");

        Assert.Equal(15, task!.Minutes);
    }

    [Theory]
    [InlineData("""{"title":"x","kind":"once"}""", null)]
    [InlineData("""{"title":"x","kind":"once","minutes":null}""", null)]
    [InlineData("""{"title":"x","kind":"once","minutes":0}""", null)]
    [InlineData("""{"title":"x","kind":"once","minutes":-3}""", null)]
    [InlineData("""{"title":"x","kind":"once","minutes":9000}""", 240)]
    public async Task ANonsenseOrMissingEstimateIsLeftForTheGuessOrKeptInRange(string reply, int? expected)
    {
        var task = await Reader(reply).Read("x");

        Assert.Equal(expected, task!.Minutes);
    }

    private sealed class ReplyHandler(string text) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"content":[{"type":"text","text":{{System.Text.Json.JsonSerializer.Serialize(text)}}}]}"""),
            });
    }
}
