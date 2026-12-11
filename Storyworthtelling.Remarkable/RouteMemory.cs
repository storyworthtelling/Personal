namespace Storyworthtelling.Remarkable;

/// <summary>
/// What this process has learned about the cloud's document route: when it refused list, read and delete (404, 405 or 501),
/// the sync route is used straight away rather than asking again on every call. Forgotten after <see cref="Lifetime"/>, so a
/// cloud that starts to offer the route is noticed.
/// </summary>
public sealed class RouteMemory(Func<DateTimeOffset>? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(6);

    public static RouteMemory Shared { get; } = new();

    private readonly Func<DateTimeOffset> clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly object gate = new();
    private HttpRequestException? refusal;
    private DateTimeOffset refusedAt;
    private bool announced;

    /// <summary>The refusal the document route gave, while it is remembered; null when it is not known to refuse.</summary>
    public HttpRequestException? Refusal
    {
        get
        {
            lock (gate)
            {
                if (refusal is not null && clock() - refusedAt > Lifetime)
                {
                    refusal = null;
                    announced = false;
                }

                return refusal;
            }
        }
    }

    /// <summary>Remembers a refusal; true the first time one is remembered after none was, so it is said once and not on every call.</summary>
    public bool Refuse(HttpRequestException failure)
    {
        lock (gate)
        {
            refusal = failure;
            refusedAt = clock();
            var first = !announced;
            announced = true;
            return first;
        }
    }
}
