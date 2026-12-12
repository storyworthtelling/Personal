namespace Index.Domain.Model;

/// <summary>Where a bill or statement from Post was placed, and what its balance changed, when it carried one.</summary>
public sealed record StatementPlacement(string AccountName, BalanceReceipt? Balance);
