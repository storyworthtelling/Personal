namespace Codex.Domain.Post;

/// <summary>One line of what Post added or changed, with the id of the change it comes from.</summary>
public sealed record AddedLine(string Id, string Text);

/// <summary>
/// Post's list for Foreword's next morning page. An explicit receiver, a signature permission and an integer version, as every
/// contract between the apps is. The package and names are copied from Foreword's own identity file; a guard reads that file.
/// </summary>
public static class PostAddedContract
{
    public const string Package = "com.storyworthtelling.dailyloader";
    public const string Receiver = Package + ".PostAddedReceiver";
    public const string Action = Package + ".action.POST_ADDED";
    public const string Permission = Package + ".RECEIVE_POST_ADDED";

    // not copy: wire names of the two parallel string-array extras
    public const string IdsExtra = "ids";
    public const string TextsExtra = "texts";

    public const int MaxLines = 20;
    public const int MaxText = 120;
}

/// <summary>What Post sends: its recent, standing changes as plain lines. No clock but the one passed in.</summary>
public static class PostAddedDigest
{
    /// <summary>How far back a change still counts as news for the next morning.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(48);

    public static IReadOnlyList<AddedLine> From(PostChangeBook book, DateTimeOffset now) =>
        book.Entries
            .Where(entry => !entry.Undone && now - entry.At <= Window && now >= entry.At)
            .OrderBy(entry => entry.At)
            .TakeLast(PostAddedContract.MaxLines)
            .Select(entry => new AddedLine(entry.Id, Cut(Describe(entry))))
            .ToList();

    /// <summary>Changes only when the list does, so the same list is not sent twice.</summary>
    public static string Fingerprint(IReadOnlyList<AddedLine> lines) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Join('\n', lines.Select(line => line.Id + "\t" + line.Text)))))[..16];

    private static string Describe(ChangeEntry entry) => entry.Kind == ChangeKind.Updated && entry.Before is { } before
        ? $"Changed: {entry.After.Title}, was {When(before)}, now {When(entry.After)}"
        : $"Added: {entry.After.Title}, {When(entry.After)}";

    private static string When(EventSnapshot snapshot)
    {
        var local = snapshot.Start.DateTime;
        var day = local.ToString("ddd MMM d", System.Globalization.CultureInfo.InvariantCulture);
        return snapshot.AllDay ? day : $"{day}, {Storyworthtelling.Time.TimeFormats.Clock12(local)}";
    }

    private static string Cut(string text) =>
        text.Length <= PostAddedContract.MaxText ? text : text[..(PostAddedContract.MaxText - 1)] + "…";
}
