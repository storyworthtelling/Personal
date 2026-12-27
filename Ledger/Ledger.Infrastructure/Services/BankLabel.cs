namespace Index.Infrastructure.Services;

/// <summary>
/// What a bank is called in the log, which is uploaded: the first eight digits of its own row's id, enough to follow
/// one bank through a week of lines. Never its name, which says who the household banks with.
/// </summary>
public static class BankLabel
{
    public static string For(Guid id) => id.ToString("N")[..8];
}
