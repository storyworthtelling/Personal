using System.Text.Json;

namespace Codex.Domain.Post;

/// <summary>
/// Which Index account a contact's statements update, by the contact's email addresses. Index matches a balance to an account by
/// the name it is sent, so this is the name Post sends in place of the contact's own when the owner has said what the account is
/// called. Names only: no figure is kept here.
/// </summary>
public sealed record StatementLinks(IReadOnlyDictionary<string, string> ByAddress)
{
    public const int MaxName = 80;

    public static StatementLinks Empty { get; } = new(new Dictionary<string, string>());

    public StatementLinks Link(IEnumerable<string> addresses, string accountName)
    {
        var map = new Dictionary<string, string>(ByAddress);
        var name = accountName.Trim();
        if (name.Length > MaxName)
        {
            name = name[..MaxName];
        }

        foreach (var address in addresses.Select(Key).Where(key => key.Length > 0))
        {
            if (name.Length == 0)
            {
                map.Remove(address);
            }
            else
            {
                map[address] = name;
            }
        }

        return new(map);
    }

    public string? AccountFor(string address) => ByAddress.TryGetValue(Key(address), out var name) ? name : null;

    public string? AnyFor(IEnumerable<string> addresses) => addresses.Select(AccountFor).FirstOrDefault(name => name is not null);

    private static string Key(string address) => address.Trim().ToLowerInvariant();
}

public static class StatementLinksCodec
{
    public static string Encode(StatementLinks links) => JsonSerializer.Serialize(links.ByAddress);

    public static StatementLinks Decode(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return StatementLinks.Empty;
        }

        try
        {
            return new(JsonSerializer.Deserialize<Dictionary<string, string>>(stored) ?? []);
        }
        catch (JsonException)
        {
            return StatementLinks.Empty;
        }
    }
}
