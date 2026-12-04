using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Nyt;

/// <summary>Asks the first source for the day's stories and, when it fails or has none, the second.</summary>
public class FallbackTopStoriesClient : INytTopStoriesClient
{
    private readonly INytTopStoriesClient first;
    private readonly INytTopStoriesClient second;
    private readonly ILogger<FallbackTopStoriesClient> logger;

    public FallbackTopStoriesClient(
        INytTopStoriesClient first, INytTopStoriesClient second, ILogger<FallbackTopStoriesClient> logger)
    {
        this.first = first;
        this.second = second;
        this.logger = logger;
    }

    public Task<IReadOnlyList<TopStory>> GetTopNewsStories(int count) =>
        Ask(source => source.GetTopNewsStories(count));

    public Task<IReadOnlyList<TopStory>> GetTopOpinionArticles(int count) =>
        Ask(source => source.GetTopOpinionArticles(count));

    private async Task<IReadOnlyList<TopStory>> Ask(Func<INytTopStoriesClient, Task<IReadOnlyList<TopStory>>> read)
    {
        string firstProblem;
        try
        {
            var stories = await read(first);
            if (stories.Count > 0) return stories;
            firstProblem = "it had no stories";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            firstProblem = ex.Message;
            logger.LogWarning(ex, "The first story source failed; trying the second");
        }

        try
        {
            return await read(second);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new HttpRequestException(
                $"No story source answered. First: {firstProblem}. Second: {ex.Message}", ex);
        }
    }
}
