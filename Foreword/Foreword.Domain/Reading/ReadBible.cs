using Foreword.Domain.Tasks;

namespace Foreword.Domain.Reading;

/// <summary>
/// The checklist's one Bible reading line. It prints every day and is never carried over: leaving it unchecked owes nothing.
/// </summary>
public static class ReadBible
{
    // not copy: the line's id in the printed checklist
    public const string Id = "read-bible";

    /// <summary>The line, or null on a day with nothing to read. The owner's own place says more than the plan, which the pages name.</summary>
    public static PrintedTask? Line(PlanDay? day, OwnReading? own) => (own?.Place.Line ?? day?.PrimaryLine) is { } under
        ? new(new ForewordTask { Id = Id, Title = "Read Bible", Kind = TaskKind.Rule, When = TaskBand.Morning }, under)
        : null;
}
