using Foreword.Domain.ComingUp;

namespace Foreword.Domain.Interfaces;

/// <summary>The Day's Coming up list, and the way to say a page carried it.</summary>
public interface IComingUpLines
{
    IReadOnlyList<ComingUpLine> For(DateOnly today, int most);

    void Said(IReadOnlyList<ComingUpLine> lines, DateOnly today);
}

/// <summary>Says which titles are school events, by place in the list. A title it can't answer for is left out; no answers when it can't be asked.</summary>
public interface ISchoolReader
{
    Task<IReadOnlyDictionary<int, bool>> ReadAsync(IReadOnlyList<string> titles, CancellationToken cancellationToken);
}
