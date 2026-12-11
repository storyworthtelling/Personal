using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// Where an edit goes. Foreword owns every task: nothing is written back to Google Tasks, which is
/// read once and absorbed (see <see cref="GoogleAbsorbTests"/>). So a task of any kind is kept on
/// this phone and the editor has nothing else to talk to.
/// </summary>
public class TaskEditorTests
{
    private readonly FakeStore store = new();

    private TaskEditor Editor() => new(store);

    private static ForewordTask Once(string title = "Call the dentist") => new()
    {
        Id = "once-1", Title = title, Kind = TaskKind.Once, Due = new DateOnly(2026, 9, 18),
    };

    [Fact]
    public void AOnceTaskIsKeptHere()
    {
        var result = Editor().Save(Once("Call the orthodontist"));

        Assert.True(result.Saved);
        Assert.Equal("Call the orthodontist", Assert.Single(store.All()).Title);
    }

    [Fact]
    public void AnAbsorbedTaskKeepsItsGoogleIdAsProvenanceOnly()
    {
        var absorbed = Once() with { GoogleTaskId = "g-1" };

        Editor().Save(absorbed);

        Assert.Equal("g-1", Assert.Single(store.All()).GoogleTaskId);
    }

    [Fact]
    public void ARuleIsKeptHere()
    {
        var result = Editor().Save(new ForewordTask { Id = "vitamins", Title = "Vitamins", Kind = TaskKind.Rule });

        Assert.True(result.Saved);
        Assert.Single(store.All());
    }

    [Fact]
    public void DeletingATaskRemovesItWhateverItsKind()
    {
        store.Save(Once());

        var result = Editor().Delete(Once());

        Assert.True(result.Saved);
        Assert.Empty(store.All());
    }

    internal sealed class FakeStore : ITaskStore
    {
        private readonly Dictionary<string, ForewordTask> tasks = [];

        public IReadOnlyList<ForewordTask> All() => [.. tasks.Values];

        public void Save(ForewordTask task) => tasks[task.Id] = task;

        public void Delete(string id) => tasks.Remove(id);

        public AwayPause Away { get; set; } = AwayPause.None;

        public bool GoogleAbsorbed { get; set; }
    }
}
