using Foreword.Domain.Tasks;

namespace Foreword.Domain.Reading;

/// <summary>
/// The checklist's one Bible reading line. It prints every day and is never carried over: leaving it unchecked owes nothing.
/// </summary>
public static class ReadBible
{
    // not copy: the line's id in the printed checklist
    public const string Id = "read-bible";

    public static PrintedTask Line(PlanDay day) => new(
        new ForewordTask { Id = Id, Title = "Read Bible", Kind = TaskKind.Rule, When = TaskBand.Morning }, day.PrimaryLine);
}
