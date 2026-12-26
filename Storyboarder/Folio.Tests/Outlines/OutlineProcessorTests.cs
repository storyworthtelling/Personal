using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Folio.Domain.External;
using Folio.Domain.Imaging;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Pipeline;
using Folio.Domain.Series;
using Folio.Infrastructure.Configuration;
using Folio.Infrastructure.External;
using Folio.Infrastructure.Pipeline;
using Folio.Tests.Support;
using Storyworthtelling.Paper;
using Storyworthtelling.Pipeline;

namespace Folio.Tests.Outlines;

/// <summary>An outline's way through the worker: five parts, the print, the tablet and Drive.</summary>
public class OutlineProcessorTests : IDisposable
{
    private readonly TestDatabase database = new();
    private readonly FakeClock clock = new(new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero));
    private readonly Mock<IClaudeAnalysisClient> claude = new();
    private readonly Mock<IImageStore> store = new();
    private readonly Mock<IPaperDelivery> delivery = new();
    private readonly List<(OutlinePart Part, OutlineToRead Outline)> asked = [];
    private readonly RateLimitOptions limits = new();

    public OutlineProcessorTests()
    {
        claude.Setup(c => c.ReadOutline(It.IsAny<OutlineToRead>(), It.IsAny<OutlinePart>(), It.IsAny<CancellationToken>()))
            .Callback((OutlineToRead outline, OutlinePart part, CancellationToken _) => asked.Add((part, outline)))
            .ReturnsAsync((OutlineToRead _, OutlinePart part, CancellationToken _) =>
                new OutlineRead(part, OutlineStanding.Good, "It holds.", "It holds all the way."));
        store.Setup(s => s.Save(It.IsAny<string>(), It.IsAny<byte[]>())).Returns((string path, byte[] _) => "/out/" + path);
        store.Setup(s => s.Read(It.IsAny<string>())).Returns([1, 2, 3]);
        delivery.SetupGet(d => d.CanDeliverToRemarkable).Returns(true);
        delivery.SetupGet(d => d.CanArchiveToDrive).Returns(true);
        delivery.Setup(d => d.FindDriveParentFolder("doc", It.IsAny<CancellationToken>())).ReturnsAsync("folder");
        delivery.Setup(d => d.UploadDriveFile("folder", It.IsAny<string>(), "application/pdf", It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("file");
    }

    public void Dispose() => database.Dispose();

    private OutlineProcessor Processor() => new(database, claude.Object, store.Object, clock, Options.Create(limits),
        Options.Create(new ArchiveOptions { Enabled = true, DeliverToRemarkable = true }),
        NullLogger<OutlineProcessor>.Instance, delivery.Object);

    private Outline Seed(Action<Outline>? change = null)
    {
        var outline = new Outline
        {
            Title = "The Ember Charter", GoogleDocId = "doc", Text = "1. Wren takes the charter.", WordCount = 5,
            CreatedAtUtc = clock.UtcNow, HomeLabel = "A book of its own",
        };
        change?.Invoke(outline);
        using var db = database.CreateDbContext();
        db.Outlines.Add(outline);
        db.SaveChanges();
        return outline;
    }

    private Outline Stored(Guid id)
    {
        using var db = database.CreateDbContext();
        return db.Outlines.AsNoTracking().Single(o => o.Id == id);
    }

    private static async Task<ProcessResult> Drain(OutlineProcessor processor)
    {
        for (var i = 0; i < 40; i++)
        {
            var result = await processor.ProcessNextAsync(CancellationToken.None);
            if (result.Outcome != ProcessOutcome.DidWork)
                return result;
        }
        throw new InvalidOperationException("It never settled.");
    }

    private void Fails(Exception exception) =>
        claude.Setup(c => c.ReadOutline(It.IsAny<OutlineToRead>(), It.IsAny<OutlinePart>(), It.IsAny<CancellationToken>())).ThrowsAsync(exception);

    [Fact]
    public async Task ItReadsTheFivePartsInOrderPrintsAndSendsBothWays()
    {
        var id = Seed().Id;
        Assert.Equal(ProcessOutcome.Idle, (await Drain(Processor())).Outcome);

        Assert.Equal(OutlineParts.All, asked.Select(ask => ask.Part));
        var outline = Stored(id);
        Assert.Equal(OutlineStage.Read, outline.Stage);
        Assert.Equal(clock.UtcNow, outline.ReadAtUtc);
        Assert.True(outline.OnRemarkable);
        Assert.Equal("file", outline.DriveFileId);
        Assert.Null(outline.DeliveryNote);
        delivery.Verify(d => d.DeliverToRemarkableRoot("The Ember Charter — Outline 1 — Reading", It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AFailedPartIsTriedAgainFromItselfAndThenParks()
    {
        var id = Seed().Id;
        var processor = Processor();
        await processor.ProcessNextAsync(CancellationToken.None);
        Fails(new InvalidOperationException("incomplete"));

        for (var i = 0; i < limits.MaxAttempts; i++)
        {
            await processor.ProcessNextAsync(CancellationToken.None);
            clock.Advance(TimeSpan.FromHours(1));
        }

        var outline = Stored(id);
        Assert.True(OutlineProcessor.Parked(outline, limits.MaxAttempts));
        Assert.Equal(OutlinePart.Structure, Assert.Single(OutlineReadingCodec.Read(outline.ReadingJson)).Part);
        Assert.Equal(ProcessOutcome.Idle, (await processor.ProcessNextAsync(CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task ARateLimitOrNoNetworkSpendsNoTryAndWaits()
    {
        var id = Seed().Id;
        Fails(new RateLimitException("slow down"));
        Assert.Equal(ProcessOutcome.Waiting, (await Processor().ProcessNextAsync(CancellationToken.None)).Outcome);
        Assert.Equal(0, Stored(id).Attempts);
        Assert.NotNull(Stored(id).RetryNotBeforeUtc);
    }

    [Fact]
    public async Task AReplyCutOffAtTheLimitIsTriedTwiceAtMost()
    {
        var id = Seed().Id;
        Fails(new ResponseTruncatedException("cut off"));
        var processor = Processor();
        await processor.ProcessNextAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1));
        await processor.ProcessNextAsync(CancellationToken.None);
        Assert.True(OutlineProcessor.Parked(Stored(id), limits.MaxAttempts));
    }

    [Fact]
    public async Task ATabletThatWontTakeItIsLetGoAndDriveStillGetsIt()
    {
        var id = Seed().Id;
        delivery.Setup(d => d.DeliverToRemarkableRoot(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no"));
        var processor = Processor();
        for (var i = 0; i < limits.MaxAttempts + 2; i++)
        {
            await Drain(processor);
            clock.Advance(TimeSpan.FromHours(1));
        }

        var outline = Stored(id);
        Assert.Equal(OutlineStage.Read, outline.Stage);
        Assert.False(outline.OnRemarkable);
        Assert.StartsWith("It didn’t reach the reMarkable:", outline.DeliveryNote, StringComparison.Ordinal);
        Assert.Equal("file", outline.DriveFileId);
    }

    [Fact]
    public async Task OneInASeriesIsCheckedAgainstTheBibleAndOnlyForContinuity()
    {
        var series = Guid.NewGuid();
        using (var db = database.CreateDbContext())
        {
            var bible = SeriesBible.Empty.WithBook(new SeriesBook(series, "The Salt Road", 1),
                [new BibleFact(BibleKind.Character, "Wren Abernay", [], "", "A ferry pilot.", "")]);
            db.SeriesBibles.Add(new SeriesBibleRecord { SeriesId = series, Json = SeriesBibleCodec.Write(bible), UpdatedAtUtc = clock.UtcNow });
            db.SaveChanges();
        }
        Seed(outline => { outline.SeriesId = series; outline.BookNumber = 2; });
        await Drain(Processor());

        Assert.All(asked, ask => Assert.Equal(ask.Part == OutlinePart.Continuity,
            ask.Outline.Bible.Contains("Wren Abernay", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ALaterOutlineIsReadAgainstTheOneBefore()
    {
        var first = Seed();
        await Drain(Processor());
        asked.Clear();
        clock.Advance(TimeSpan.FromDays(1));
        Seed(outline => { outline.PreviousOutlineId = first.Id; outline.Number = 2; });
        await Drain(Processor());
        Assert.All(asked, ask => Assert.Equal(5, ask.Outline.Previous.Count));
    }

    [Fact]
    public async Task AStoppedOrDeletedOneIsLeftAlone()
    {
        Seed(outline => outline.Stage = OutlineStage.Stopped);
        Seed(outline => outline.DeletedAtUtc = clock.UtcNow);
        Assert.Equal(ProcessOutcome.Idle, (await Processor().ProcessNextAsync(CancellationToken.None)).Outcome);
        Assert.Empty(asked);
    }

    [Fact]
    public async Task TheQueueTakesTheFirstStepWithWorkElseTheSoonestWait()
    {
        static IPipelineStep Step(ProcessResult result)
        {
            var step = new Mock<IPipelineStep>();
            step.Setup(s => s.ProcessNextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(result);
            return step.Object;
        }
        var minute = ProcessResult.Waiting(TimeSpan.FromMinutes(1));
        var hour = ProcessResult.Waiting(TimeSpan.FromHours(1));
        var worked = ProcessResult.DidWork(Guid.NewGuid());

        Assert.Equal(worked, await FolioPipeline.FirstWithWork([Step(hour), Step(worked)], CancellationToken.None));
        Assert.Equal(minute, await FolioPipeline.FirstWithWork([Step(hour), Step(minute)], CancellationToken.None));
        Assert.Equal(minute, await FolioPipeline.FirstWithWork([Step(ProcessResult.Idle), Step(minute)], CancellationToken.None));
        Assert.Equal(ProcessResult.Idle, await FolioPipeline.FirstWithWork([Step(ProcessResult.Idle)], CancellationToken.None));
    }
}
