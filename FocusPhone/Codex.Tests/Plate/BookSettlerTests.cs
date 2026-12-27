using System.Net;
using System.Text;
using Codex.Domain.Books;
using Codex.Infrastructure.Plate;
using Microsoft.Extensions.Options;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Claude;
using Xunit;

namespace Codex.Tests.Plate;

public class BookSettlerTests
{
    private const string Sure = "{\"answers\":[{\"n\":1,\"word\":\"ideas\"}]}";
    private const string Unsure = "{\"answers\":[{\"n\":1,\"word\":null}]}";

    // One line of print with one word the phone wasn't sure of.
    private static readonly IReadOnlyList<ReadPage> Pages = [new ReadPage(1000, 1500, [Line(200, "the", "chandler", "had"), Line(240, "his", "own", "idcas"), Line(280, "about", "the", "thaw")])];

    private static ReadLine Line(double top, params string[] words) =>
        new(words.Select((word, i) => new ReadWord(word, new Box(100 + i * 200, top, 280 + i * 200, top + 20), Sure: word == "idcas" ? 0.2 : 1)).ToList(), 20, top + 20);

    [Fact]
    public async Task OnlyTheDoubtfulWordIsSentAndOnlyToTheCheapModelWhenThatSettlesIt()
    {
        var web = new FakeWeb(_ => (HttpStatusCode.OK, Sure));
        var (run, kept, seen) = await Run(web);

        Assert.Equal((SettleOutcome.Done, 1, 0, 1), (run.Outcome, run.Doubts, run.Left, run.Requests));
        Assert.Contains(ClaudeModels.Fast, Assert.Single(web.Sent));
        Assert.True(Assert.Single(seen).Strip!.Value.Height < 60);
        Assert.Empty(BookDraft.Of(["p"], Pages, kept).Doubts);
    }

    [Fact]
    public async Task WhatTheCheapModelLeavesGoesToTheEverydayOneAndThenToTheOwner()
    {
        var web = new FakeWeb(_ => (HttpStatusCode.OK, Unsure));
        var (run, kept, _) = await Run(web);

        Assert.Equal((SettleOutcome.Done, 1, 2), (run.Outcome, run.Left, run.Requests));
        Assert.Contains(ClaudeModels.Standard, web.Sent[1]);

        // And it is never paid for again.
        Assert.Equal(0, (await Run(web, kept)).Run.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, SettleOutcome.Refused)]
    [InlineData(HttpStatusCode.TooManyRequests, SettleOutcome.Unreachable)]
    public async Task AFailureKeepsTheDoubtForNextTimeAndSaysNothingOfTheBook(HttpStatusCode status, SettleOutcome outcome)
    {
        var lines = new List<string>();
        var (run, kept, _) = await Run(new FakeWeb(_ => (status, "")), log: lines.Add);

        Assert.Equal((outcome, 1), (run.Outcome, run.Left));
        Assert.Empty(kept.Asked);
        Assert.DoesNotContain("idcas", Assert.Single(lines));
    }

    [Fact]
    public async Task WithNoKeyNothingIsSent()
    {
        var web = new FakeWeb(_ => (HttpStatusCode.OK, Sure));

        Assert.Equal(SettleOutcome.NoKey, (await Run(web, key: "")).Run.Outcome);
        Assert.Empty(web.Sent);
    }

    private static async Task<(SettleRun Run, BookMaking Kept, List<AskPicture> Seen)> Run(FakeWeb web, BookMaking? making = null, string key = "test", Action<string>? log = null)
    {
        var (kept, seen) = (making ?? BookMaking.Fresh, new List<AskPicture>());
        var settler = new BookSettler(new HttpClient(web), Options.Create(new VoiceOptions { ApiKey = key }), log: log);
        var run = await settler.RunAsync(["p"], Pages, kept, place => { seen.Add(place); return [1]; }, now => kept = now, CancellationToken.None);
        return (run, kept, seen);
    }

    private sealed class FakeWeb(Func<string, (HttpStatusCode Status, string Text)> answer) : HttpMessageHandler
    {
        public List<string> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            var (status, text) = answer(Sent[^1]);
            var body = System.Text.Json.JsonSerializer.Serialize(new { content = new[] { new { type = "text", text } }, stop_reason = "end_turn", usage = new { input_tokens = 300, output_tokens = 40 } });
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
