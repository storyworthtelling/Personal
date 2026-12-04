using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Nyt;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Foreword.Tests.Nyt;

public class FallbackTopStoriesClientTests
{
    private static TopStory Story(string title) =>
        new() { Title = title, Byline = "", Section = "U.S.", Url = $"https://www.nytimes.com/2026/12/04/us/{title}.html" };

    [Fact]
    public async Task TheFirstSourceIsEnoughWhenItAnswers()
    {
        var second = new Source(() => [Story("second")]);
        var client = new FallbackTopStoriesClient(new Source(() => [Story("first")]), second, NullLogger<FallbackTopStoriesClient>.Instance);

        var stories = await client.GetTopNewsStories(5);

        Assert.Equal(["first"], stories.Select(s => s.Title));
        Assert.Equal(0, second.Calls);
    }

    [Fact]
    public async Task TheSecondIsAskedWhenTheFirstFails()
    {
        var first = new Source(() => throw new HttpRequestException("403"));
        var client = new FallbackTopStoriesClient(first, new Source(() => [Story("second")]), NullLogger<FallbackTopStoriesClient>.Instance);

        Assert.Equal(["second"], (await client.GetTopNewsStories(5)).Select(s => s.Title));
    }

    [Fact]
    public async Task TheSecondIsAskedWhenTheFirstIsEmpty()
    {
        var client = new FallbackTopStoriesClient(new Source(() => []), new Source(() => [Story("second")]), NullLogger<FallbackTopStoriesClient>.Instance);

        Assert.Equal(["second"], (await client.GetTopOpinionArticles(5)).Select(s => s.Title));
    }

    [Fact]
    public async Task WhenBothFailTheError_NamesBoth()
    {
        var client = new FallbackTopStoriesClient(
            new Source(() => throw new HttpRequestException("first broke")),
            new Source(() => throw new HttpRequestException("second broke")),
            NullLogger<FallbackTopStoriesClient>.Instance);

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetTopNewsStories(5));

        Assert.Contains("first broke", thrown.Message);
        Assert.Contains("second broke", thrown.Message);
    }

    private sealed class Source(Func<IReadOnlyList<TopStory>> answer) : INytTopStoriesClient
    {
        public int Calls { get; private set; }
        public Task<IReadOnlyList<TopStory>> GetTopNewsStories(int count) { Calls++; return Task.FromResult(answer()); }
        public Task<IReadOnlyList<TopStory>> GetTopOpinionArticles(int count) { Calls++; return Task.FromResult(answer()); }
    }
}
