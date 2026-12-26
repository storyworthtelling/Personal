namespace Foreword.Domain.Interfaces;

/// <summary>Says which of a list of tasks can only be done at home, by their titles.</summary>
public interface IHomeNeedReader
{
    /// <summary>
    /// The answers by place in the list. One it couldn't tell is missing, and a call that failed is empty, so what
    /// isn't answered is asked again another day.
    /// </summary>
    Task<IReadOnlyDictionary<int, bool>> ReadAsync(IReadOnlyList<string> titles, CancellationToken cancellationToken);
}
