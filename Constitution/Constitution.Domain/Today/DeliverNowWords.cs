namespace Constitution.Domain.Today;

/// <summary>
/// Today's Deliver now button and the one line it leaves on the page. The press runs what the delivery schedule runs (the workout week and
/// the meal pass); this is only the wording.
/// </summary>
public static class DeliverNowWords
{
    /// <summary>The button's label.</summary>
    public const string Label = "Deliver now";

    /// <summary>The status line while the runs are in flight (loading is words, not a spinner).</summary>
    public const string Working = "Delivering the week…";

    /// <summary>The line once the workout run has finished: planned and sent, or not planned, with the Waiting page saying why.</summary>
    public static string Line(bool planned) => planned
        ? "The week is planned and sent to the tablet."
        : "The week was not planned. The Waiting page says why.";
}
