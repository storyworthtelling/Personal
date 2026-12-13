using System.Globalization;
using System.Text.Json;
using Folio.Domain.Model;

namespace Folio.Domain.Cost;

/// <summary>What one Claude call used, as its reply reported it.</summary>
public sealed record CallCost(string Model, bool Batched, long Input, long CacheWrite, long CacheRead, long Output)
{
    /// <summary>The call's price, or null when its model has no known rate.</summary>
    public decimal? Dollars()
    {
        if (ModelPrices.For(Model) is not { } rate)
            return null;
        var full = (Input * rate.Input + CacheWrite * rate.CacheWrite + CacheRead * rate.CacheRead + Output * rate.Output)
                   / 1_000_000m;
        return Batched ? full * ModelPrices.BatchShare : full;
    }
}

/// <summary>
/// What a draft cost: every Claude call made for it and every picture painted for it, summed. Kept on the
/// draft (<c>Novel.SpendJson</c>) across worker cycles and logged once as a line when the draft settles, so
/// the weekly log loop can say whether Folio is under the owner's two-dollar aim. Counts and dollars only.
/// </summary>
public sealed record DraftSpend(
    int Calls, int BatchedCalls, int UnpricedCalls,
    long Input, long CacheWrite, long CacheRead, long Output, decimal ClaudeDollars,
    int Pictures, int BatchedPictures, decimal PictureDollars)
{
    public static readonly DraftSpend None = new(0, 0, 0, 0, 0, 0, 0, 0m, 0, 0, 0m);

    public decimal Dollars => ClaudeDollars + PictureDollars;

    public bool IsNone => this == None;

    public DraftSpend Add(CallCost call)
    {
        var dollars = call.Dollars();
        return this with
        {
            Calls = Calls + 1,
            BatchedCalls = BatchedCalls + (call.Batched ? 1 : 0),
            UnpricedCalls = UnpricedCalls + (dollars is null ? 1 : 0),
            Input = Input + call.Input,
            CacheWrite = CacheWrite + call.CacheWrite,
            CacheRead = CacheRead + call.CacheRead,
            Output = Output + call.Output,
            ClaudeDollars = ClaudeDollars + (dollars ?? 0m),
        };
    }

    public DraftSpend AddPicture(bool batched) => AddPicture(batched, ModelPrices.Picture);

    /// <summary>One picture at a given model's price (a jacket costs more than a scene picture).</summary>
    public DraftSpend AddPicture(bool batched, decimal price) => this with
    {
        Pictures = Pictures + 1,
        BatchedPictures = BatchedPictures + (batched ? 1 : 0),
        PictureDollars = PictureDollars + (batched ? price * ModelPrices.BatchShare : price),
    };

    public DraftSpend Plus(DraftSpend other) => new(
        Calls + other.Calls, BatchedCalls + other.BatchedCalls, UnpricedCalls + other.UnpricedCalls,
        Input + other.Input, CacheWrite + other.CacheWrite, CacheRead + other.CacheRead, Output + other.Output,
        ClaudeDollars + other.ClaudeDollars,
        Pictures + other.Pictures, BatchedPictures + other.BatchedPictures, PictureDollars + other.PictureDollars);

    /// <summary>The one line the log carries for a settled draft: its number, how it ended, and what it cost.</summary>
    public string Line(int draftNumber, ProjectStage stage)
    {
        var aim = Dollars <= ModelPrices.DraftAim ? "under" : "over";
        var pictures = Pictures == 1 ? "1 picture" : $"{Pictures} pictures";
        var unpriced = UnpricedCalls == 0 ? string.Empty : $"; {UnpricedCalls} calls on a model with no known price";
        return string.Create(CultureInfo.InvariantCulture,
            $"SPEND draft {draftNumber} {stage}: ${Dollars:F2} ({aim} the ${ModelPrices.DraftAim:F0} aim) — " +
            $"Claude ${ClaudeDollars:F2} over {Calls} calls, {BatchedCalls} batched " +
            $"(input {Input}, cache write {CacheWrite}, cache read {CacheRead}, output {Output}); " +
            $"{pictures}, {BatchedPictures} batched, ${PictureDollars:F2}{unpriced}");
    }
}

/// <summary>Reads and writes a draft's spend on the database. An unreadable copy reads as nothing spent.</summary>
public static class DraftSpendCodec
{
    public static string Write(DraftSpend spend) => JsonSerializer.Serialize(spend);

    public static DraftSpend Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return DraftSpend.None;
        try
        {
            return JsonSerializer.Deserialize<DraftSpend>(json) ?? DraftSpend.None;
        }
        catch (JsonException)
        {
            return DraftSpend.None;
        }
    }
}
