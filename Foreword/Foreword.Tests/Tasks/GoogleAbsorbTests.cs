using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Moq;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// Google Tasks is read once and then Foreword owns every task. What was there is brought across as
/// ordinary once tasks, remembered by Google's id so a second look can never double one, and after
/// that Google is not asked again.
/// </summary>
public class GoogleAbsorbTests
{
    private readonly Mock<IGoogleTasksClient> google = new();
    private readonly TaskEditorTests.FakeStore store = new();

    private GoogleTaskAbsorber Absorber() => new(google.Object, store);

    private static TodoItem Item(string id, string title, bool done = false, DateOnly? due = null) =>
        new() { Id = id, ListId = "list-1", Title = title, Completed = done, Due = due };

    [Fact]
    public async Task AnOpenGoogleTaskBecomesAOnceTaskOfOurOwn()
    {
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Renew passport", due: new DateOnly(2026, 9, 18))]);

        await Absorber().AbsorbOnce();

        var task = Assert.Single(store.All());
        Assert.Equal("Renew passport", task.Title);
        Assert.Equal(TaskKind.Once, task.Kind);
        Assert.Equal(new DateOnly(2026, 9, 18), task.Due);
        Assert.Equal("g-1", task.GoogleTaskId);
        Assert.False(task.CompletedInGoogle);
    }

    [Fact]
    public async Task ATaskAlreadyClosedInGoogleIsLeftBehind()
    {
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Done long ago", done: true)]);

        await Absorber().AbsorbOnce();

        Assert.Empty(store.All());
    }

    [Fact]
    public async Task ATaskTheOwnerAlreadyTurnedIntoARuleIsNotCarriedTwice()
    {
        store.Save(new ForewordTask { Id = "rule", Title = "Vitamins", Kind = TaskKind.Rule, GoogleTaskId = "g-1" });
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Vitamins"), Item("g-2", "Book the vet")]);

        await Absorber().AbsorbOnce();

        Assert.Equal(["Book the vet", "Vitamins"], store.All().Select(t => t.Title).Order());
    }

    [Fact]
    public async Task ItRunsOnceAndGoogleIsNotAskedAgain()
    {
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Renew passport")]);

        await Absorber().AbsorbOnce();
        await Absorber().AbsorbOnce();

        google.Verify(g => g.GetMyTasks(), Times.Once);
        Assert.True(store.GoogleAbsorbed);
    }

    [Fact]
    public async Task ATaskDeletedHereDoesNotComeBackBecauseItIsStillInGoogle()
    {
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Renew passport")]);
        await Absorber().AbsorbOnce();
        store.Delete(store.All()[0].Id);

        await Absorber().AbsorbOnce();

        Assert.Empty(store.All());
    }

    /// <summary>
    /// No network, or a token refused: nothing is marked done, so the next run looks again. Marking
    /// it absorbed on a failure would leave the owner's whole Google list behind for good.
    /// </summary>
    [Fact]
    public async Task AFailedReadIsNotRemembered()
    {
        google.Setup(g => g.GetMyTasks()).ThrowsAsync(new HttpRequestException("offline"));

        await Assert.ThrowsAsync<HttpRequestException>(() => Absorber().AbsorbOnce());

        Assert.False(store.GoogleAbsorbed);
        Assert.Empty(store.All());
    }

    [Fact]
    public async Task AbsorbingTwiceWhileHalfDoneNeverDoublesATask()
    {
        google.Setup(g => g.GetMyTasks()).ReturnsAsync([Item("g-1", "Renew passport")]);
        await Absorber().AbsorbOnce();
        store.GoogleAbsorbed = false;

        await Absorber().AbsorbOnce();

        Assert.Single(store.All());
    }
}
