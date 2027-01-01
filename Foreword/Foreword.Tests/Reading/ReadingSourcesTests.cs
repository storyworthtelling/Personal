using System.Net;
using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging.Abstractions;
using Storyworthtelling.Voice.Health;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>Where the readings come from: the plan's sheet in Drive and the words from API.Bible, against fakes.</summary>
public sealed class ReadingSourcesTests : IDisposable
{
    private static readonly DateOnly Day = new(2027, 1, 1);

    private const string Csv = "Date,Psalm,Primary reading\n\"Fri, Jan 1\",Psalm 1,John 1:1–2\n\"Sat, Jan 2\",Psalm 2,Psalm 2\n";

    // The shape API.Bible documents, with invented words.
    private const string Reply = """
        {"data":{"id":"GEN.1.31-GEN.2.2","copyright":"Sample\n Translation","content":[
          {"name":"para","type":"tag","attrs":{"style":"s1"},"items":[{"text":"A heading","type":"text"}]},
          {"name":"para","type":"tag","attrs":{"style":"p"},"items":[
            {"name":"verse","type":"tag","attrs":{"number":"31","style":"v","sid":"GEN 1:31"},"items":[{"text":"31","type":"text"}]},
            {"text":"The ","type":"text"},
            {"name":"char","type":"tag","attrs":{"style":"nd"},"items":[{"text":"Lord","type":"text"}]},
            {"text":"’s words. ","type":"text"},
            {"name":"note","type":"tag","attrs":{"style":"f"},"items":[{"text":"A footnote","type":"text"}]}]},
          {"name":"para","type":"tag","attrs":{"style":"b"},"items":[]},
          {"name":"para","type":"tag","attrs":{"style":"q1"},"items":[
            {"name":"verse","type":"tag","attrs":{"number":"1","style":"v","sid":"GEN 2:1"},"items":[{"text":"1","type":"text"}]},
            {"text":"A line","type":"text"}]},
          {"name":"para","type":"tag","attrs":{"style":"q2"},"items":[{"text":"and its answer.","type":"text"}]}
        ]}}
        """;

    private readonly string folder = Directory.CreateTempSubdirectory("reading").FullName;
    private DateTimeOffset now = new(2027, 1, 1, 6, 0, 0, TimeSpan.Zero);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class FakeSheets : IPlanSheets
    {
        public Dictionary<PlanSheet, string> Held { get; } = [];
        public bool Down { get; set; }
        public int Reads { get; private set; }

        public Task<IReadOnlyList<PlanSheet>> ListAsync(CancellationToken cancellationToken) =>
            Down ? throw new HttpRequestException("down") : Task.FromResult<IReadOnlyList<PlanSheet>>([.. Held.Keys]);

        public PlanCopy? Offered { get; private set; }

        public Task<PlanCopy> ReadAsync(string id, PlanCopy? kept, CancellationToken cancellationToken)
        {
            Reads++;
            Offered = kept;
            var csv = Held.Single(pair => pair.Key.Id == id).Value;
            return Down || csv == "broken" ? throw new HttpRequestException("down") : Task.FromResult(new PlanCopy(id, csv, "1:a"));
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private sealed class Health : ICredentialHealthSink
    {
        public List<string> Marks { get; } = [];
        public void MarkOk(string credentialId) => Marks.Add("ok " + credentialId);
        public void MarkFailing(string credentialId, string message) => Marks.Add("failing " + credentialId);
    }

    private PlanChoice choice = new();

    private ReadingPlans Plans(FakeSheets sheets, bool mayLook = true) =>
        new(sheets, () => choice, picked => choice = picked, () => mayLook, Path.Combine(folder, ReadingPlans.FileName), NullLogger<ReadingPlans>.Instance);

    private (ApiBibleClient Client, Handler Handler, Health Health) Bible(HttpStatusCode status = HttpStatusCode.OK, string key = "k")
    {
        var handler = new Handler(_ => new HttpResponseMessage(status) { Content = new StringContent(Reply) });
        var health = new Health();
        return (new ApiBibleClient(new HttpClient(handler), () => key, Path.Combine(folder, ApiBibleClient.CacheFileName), () => now, NullLogger<ApiBibleClient>.Instance, health), handler, health);
    }

    private static BiblePassage Passage(string written) => Assert.Single(BiblePassage.Read(written)!);

    [Fact]
    public async Task ThePlanIsFoundOnItsOwnBeforeItStartsAndRememberedByItsSheet()
    {
        var sheets = new FakeSheets { Held = { [new("old", "Reading plan 2025")] = "Date,Psalm\n\"Wed, Jan 1\",Psalm 1\n", [new("new", "Wellspring reading plan")] = Csv } };

        Assert.Null(await Plans(sheets).ForAsync(Day.AddDays(-5), CancellationToken.None));
        Assert.Equal("new", choice.Sheet!.Id);
        Assert.Equal("Wellspring: John 1:1–2", (await Plans(sheets).ForAsync(Day, CancellationToken.None))!.PrimaryLine);
    }

    [Fact]
    public async Task AnotherPersonsPhoneNeverLooksAndOffStaysOff()
    {
        var sheets = new FakeSheets { Held = { [new("new", "Reading plan")] = Csv } };

        Assert.Null(await Plans(sheets, mayLook: false).ForAsync(Day, CancellationToken.None));
        choice = PlanChoice.Read(new PlanChoice(Off: true).Write());
        Assert.Null(await Plans(sheets).ForAsync(Day, CancellationToken.None));
        Assert.Equal(0, sheets.Reads);
    }

    [Fact]
    public async Task AMorningWithoutDriveUsesTheLastCopy()
    {
        var sheets = new FakeSheets { Held = { [new("new", "Reading plan")] = Csv } };
        await Plans(sheets).ForAsync(Day, CancellationToken.None);
        sheets.Down = true;

        Assert.Equal("Psalm 2", (await Plans(sheets).ForAsync(Day.AddDays(1), CancellationToken.None))!.Line);
    }

    [Fact]
    public async Task TheSameMorningAsksTheSheetOnce()
    {
        var sheets = new FakeSheets { Held = { [new("new", "Reading plan")] = Csv } };
        choice = new PlanChoice(new PlanSheet("new", "Reading plan"));
        var plans = Plans(sheets);
        await plans.ForAsync(Day, CancellationToken.None);
        await plans.ForAsync(Day, CancellationToken.None);

        Assert.Equal(1, sheets.Reads);
    }

    [Fact]
    public async Task APlanThatWontOpenDoesntHideTheNextAndTheLastCopyIsOfferedBack()
    {
        var sheets = new FakeSheets { Held = { [new("torn", "Torn.pdf")] = "broken", [new("new", "WELLSPRING-2027.pdf")] = Csv } };
        await Plans(sheets).ForAsync(Day, CancellationToken.None);
        Assert.Equal("new", choice.Sheet!.Id);

        Assert.Equal("Wellspring", (await Plans(sheets).ForAsync(Day.AddDays(1), CancellationToken.None))!.Label);
        Assert.Equal(new PlanCopy("new", Csv, "1:a"), sheets.Offered);
    }

    [Fact]
    public async Task APlanWithNoDaysIsNotTakenUp()
    {
        var sheets = new FakeSheets { Held = { [new("new", "Reading plan")] = Csv, [new("none", "Meal plan.pdf")] = "" } };
        var plans = Plans(sheets);

        Assert.True(await plans.ChooseAsync(new("new", "Reading plan"), CancellationToken.None));
        Assert.False(await plans.ChooseAsync(new("none", "Meal plan.pdf"), CancellationToken.None));
        Assert.Equal("new", choice.Sheet!.Id);
    }

    [Theory]
    [InlineData("John 2", "chapters/JHN.2")]
    [InlineData("Proverbs 13:10", "verses/PRO.13.10")]
    [InlineData("Genesis 1:26–2:3", "passages/GEN.1.26-GEN.2.3")]
    [InlineData("Song of Songs 2", "chapters/SNG.2")]
    [InlineData("Jude", "chapters/JUD.1")]
    [InlineData("Revelation 1-2", "passages/REV.1.1-REV.2.29")]
    public void APassageIsAskedForByItsVerses(string written, string path) => Assert.Equal(path, ApiBibleClient.PathOf(Passage(written).Spans[0]));

    [Fact]
    public async Task TheWordsKeepTheirVersesAndLinesAndLeaveOutHeadingsAndNotes()
    {
        var (client, handler, health) = Bible();
        var read = await client.ReadAsync(Passage("Genesis 1:31–2:2"), CancellationToken.None);

        Assert.Equal(ScriptureProblem.None, read.Problem);
        Assert.Equal("Sample Translation", read.Copyright);
        Assert.Equal([ScriptureStyle.Prose, ScriptureStyle.Poetry, ScriptureStyle.PoetryInner], read.Paragraphs.Select(p => p.Style));
        Assert.Equal(new VersePiece("31", "The Lord’s words. "), Assert.Single(read.Paragraphs[0].Pieces));
        Assert.Equal(new VersePiece("2:1", "A line"), Assert.Single(read.Paragraphs[1].Pieces));
        Assert.True(read.Paragraphs[1].Spaced);
        Assert.Equal(["ok " + CredentialIds.ApiBible], health.Marks);
        Assert.Equal("k", Assert.Single(handler.Asked).Headers.GetValues("api-key").Single());
        Assert.DoesNotContain("k=", handler.Asked[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WordsAreKeptUnderAMonthAndThenAskedForAgain()
    {
        var (client, handler, _) = Bible();
        await client.ReadAsync(Passage("Psalm 1"), CancellationToken.None);
        await client.ReadAsync(Passage("Psalm 1"), CancellationToken.None);
        Assert.Single(handler.Asked);

        now = now.AddDays(29);
        await client.ReadAsync(Passage("Psalm 1"), CancellationToken.None);
        Assert.Equal(2, handler.Asked.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ScriptureProblem.KeyRefused, true)]
    [InlineData(HttpStatusCode.Forbidden, ScriptureProblem.NotOnThePlan, false)]
    [InlineData(HttpStatusCode.TooManyRequests, ScriptureProblem.NotReached, false)]
    public async Task ARefusalSaysWhichKindItIsAndOnlyABadKeyIsMarked(HttpStatusCode status, ScriptureProblem problem, bool marked)
    {
        var (client, _, health) = Bible(status);

        Assert.Equal(problem, (await client.ReadAsync(Passage("Psalm 1"), CancellationToken.None)).Problem);
        Assert.Equal(marked, health.Marks.Count > 0);
    }

    [Fact]
    public async Task WithoutAKeyNothingIsAskedAndThePassagesAreStillNamed()
    {
        var (client, handler, _) = Bible(key: "");
        choice = new PlanChoice(new PlanSheet("new", "Reading plan"));
        var plans = Plans(new FakeSheets { Held = { [new("new", "Reading plan")] = Csv } });

        var reading = await new MorningReadings(plans, client, NullLogger<MorningReadings>.Instance).ForAsync(Day, CancellationToken.None);

        Assert.Empty(handler.Asked);
        Assert.Equal(["John 1:1–2", "Psalm 1"], reading!.Passages.Select(p => p.Name));
        Assert.Contains("API.Bible key", reading.Notice);
    }
}
