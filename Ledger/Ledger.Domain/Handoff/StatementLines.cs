using System.Globalization;
using System.Text.Json;
using Index.Domain.Model;

namespace Index.Domain.Handoff;

/// <summary>
/// Index's list for Foreword's morning page: the balances a statement set lately, as plain lines. Foreword's receiver is the one
/// Post's list uses; this is its second sender. The names are copied from Foreword's own identity file and RepoGuards reads both.
/// </summary>
public static class ForewordListContract
{
    public const string Package = "com.storyworthtelling.dailyloader";
    public const string Receiver = Package + ".PostAddedReceiver";
    public const string Action = Package + ".action.POST_ADDED";
    public const string Permission = Package + ".RECEIVE_POST_ADDED";

    // not copy: wire names of the three extras Foreword's receiver reads
    public const string IdsExtra = "ids";
    public const string TextsExtra = "texts";
    public const string SourceExtra = "source";
    public const string SourceValue = "index";
}

public static class StatementLines
{
    public static string Line(BalanceReceipt receipt)
    {
        var now = Money(receipt.Now);
        return receipt.Was is { } was
            ? $"Balance updated: {receipt.AccountName}, was {Money(was)}, now {now}"
            : $"Balance set: {receipt.AccountName}, now {now}";
    }

    private static string Money(decimal amount) => "$" + amount.ToString("N2", CultureInfo.InvariantCulture);
}

public sealed record StatementReceipt(string Id, string Text, DateTimeOffset At);

/// <summary>The receipts of the last two days, sent whole each time so Foreword's copy of Index's list replaces the last.</summary>
public sealed record StatementReceipts(IReadOnlyList<StatementReceipt> Entries)
{
    public const int Most = 20;
    public static readonly TimeSpan Window = TimeSpan.FromHours(48);

    public static StatementReceipts Empty { get; } = new([]);

    public StatementReceipts Add(string id, string text, DateTimeOffset at) => new([.. Entries, new StatementReceipt(id, text, at)]);

    public IReadOnlyList<StatementReceipt> Recent(DateTimeOffset now) =>
        [.. Entries.Where(entry => now - entry.At <= Window).TakeLast(Most)];
}

public static class StatementReceiptsCodec
{
    public static string Encode(StatementReceipts receipts) => JsonSerializer.Serialize(receipts.Entries);

    public static StatementReceipts Decode(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return StatementReceipts.Empty;
        }

        try
        {
            return new(JsonSerializer.Deserialize<List<StatementReceipt>>(stored) ?? []);
        }
        catch (JsonException)
        {
            return StatementReceipts.Empty;
        }
    }
}
