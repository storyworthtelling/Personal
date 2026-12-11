namespace Index.Domain.Model;

/// <summary>A balance a statement set: the account it went on and what it was and is.</summary>
public sealed record BalanceReceipt(string AccountName, decimal? Was, decimal Now);
