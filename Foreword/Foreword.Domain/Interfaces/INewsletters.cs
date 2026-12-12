using Foreword.Domain.Brief;

namespace Foreword.Domain.Interfaces;

/// <summary>The newsletters Post handed over, waiting for a morning brief (Phase 2, release 1).</summary>
public interface INewsletters
{
    IReadOnlyList<Newsletter> Waiting();

    /// <summary>Called only once the brief that carried them reached the tablet.</summary>
    void Printed(IEnumerable<string> ids);
}
