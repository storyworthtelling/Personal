using Storyworthtelling.Diagnostics;

namespace Hardcover.Domain.Apps;

/// <summary>
/// The log line for a locked session that failed to start. A wrapped Java exception's message is a
/// placeholder, so the line carries the failure's shape (type chain and frames, never a message) and
/// the package being opened, which is an app id and not personal data. It never carries the link.
/// </summary>
public static class LockedStartFailureLine
{
    public static string Build(string package, Exception exception) =>
        $"Starting the locked session failed, so it is being undone (opening {package}): {ExceptionShape.Describe(exception)}";
}
