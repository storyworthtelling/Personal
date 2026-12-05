namespace Watch.Domain.Wave;

/// <summary>
/// A failure as Wave's log writes it (P14 C4): its types, outermost first, and its frames, never a message. A fetch's failure
/// can carry the stream's address, a Drive file id or a host in its message and in its Java causes' messages, and a Java stack
/// trace carries its causes' "Caused by:" lines with those messages; so only frame lines ("at …") are kept, and none that
/// holds an address.
/// </summary>
public static class WaveFailure
{
    public static string Shape(Exception failure)
    {
        var types = new List<string>();
        var frames = new List<string>();
        for (var each = failure; each is not null; each = each.InnerException)
        {
            types.Add(each.GetType().FullName ?? each.GetType().Name);
            frames.AddRange(Frames(each.StackTrace));
        }
        return frames.Count == 0 ? string.Join(" < ", types) : $"{string.Join(" < ", types)}\n{string.Join("\n", frames)}";
    }

    private static IEnumerable<string> Frames(string? trace) =>
        (trace ?? string.Empty)
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("at ", StringComparison.Ordinal) && !line.Contains("://", StringComparison.Ordinal))
            .Select(line => $"  {line}");
}
