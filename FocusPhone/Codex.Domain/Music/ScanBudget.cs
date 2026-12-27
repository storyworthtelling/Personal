using System.Net;
using System.Net.Sockets;

namespace Codex.Domain.Music;

/// <summary>
/// How long one run of the library scan may take, counted from its very start: listing Drive is part of it. It stops itself
/// before Android would, keeping every batch it committed, and the next run goes on from there.
/// </summary>
public sealed class ScanBudget(TimeSpan total, Func<TimeSpan> elapsed)
{
    /// <summary>What the first batch gets however long the listing took, so every run reads something.</summary>
    public static readonly TimeSpan LeastForOne = TimeSpan.FromSeconds(90);

    public bool IsSpent(int batchesDone) => batchesDone > 0 && elapsed() >= total;

    /// <summary>How long the next batch may take before the run is called off for now.</summary>
    public TimeSpan ForNextBatch(int batchesDone)
    {
        var left = total - elapsed();
        return batchesDone == 0 && left < LeastForOne ? LeastForOne : left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Whether a scan that failed this way should run again: the network or Drive's own trouble, not a refusal or a bug.</summary>
    public static bool IsWorthRetrying(Exception failure)
    {
        for (var at = failure; at is not null; at = at.InnerException)
        {
            switch (at)
            {
                case HttpRequestException { StatusCode: { } status }:
                    return status >= HttpStatusCode.InternalServerError || status is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout;
                case HttpRequestException or WebException or SocketException or TimeoutException:
                    return true;
            }
        }

        return false;
    }
}
