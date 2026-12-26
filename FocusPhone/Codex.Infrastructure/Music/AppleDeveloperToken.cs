using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Codex.Infrastructure.Music;

/// <summary>A signed token and when it stops working.</summary>
public sealed record AppleToken(string Value, DateTimeOffset Expires)
{
    /// <summary>
    /// Whether to sign another. Two months early, so a phone that can't reach the vault for a few weeks still plays.
    /// </summary>
    public bool NeedsAnother(DateTimeOffset now) => Expires - now < TimeSpan.FromDays(60);

    public bool Works(DateTimeOffset now) => Expires > now;
}

/// <summary>
/// Apple's developer token: a JWT Score signs for itself with the owner's MusicKit key, naming their developer team. Every
/// call to Apple's catalogue and the player itself carry it. Apple allows one to last six months at most. The key is read
/// from the vault to sign and never kept on the phone; the token is what the phone keeps.
/// </summary>
public static class AppleDeveloperToken
{
    /// <summary>Under Apple's limit of 15,777,000 seconds.</summary>
    public static readonly TimeSpan Life = TimeSpan.FromDays(150);

    /// <exception cref="CryptographicException">The key isn't one that can sign (<see cref="AppleMusicKey.Problem"/> says so first).</exception>
    public static AppleToken Sign(AppleMusicKey key, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(key);
        var expires = DateTimeOffset.FromUnixTimeSeconds((now + Life).ToUnixTimeSeconds());
        var header = Part(new Dictionary<string, object> { ["alg"] = "ES256", ["kid"] = key.KeyId });
        // Dated a minute back, so a phone whose clock runs a little fast isn't handing Apple a token from the future.
        var claims = Part(new Dictionary<string, object>
        {
            ["iss"] = key.TeamId,
            ["iat"] = now.AddMinutes(-1).ToUnixTimeSeconds(),
            ["exp"] = expires.ToUnixTimeSeconds(),
        });

        using var signer = ECDsa.Create();
        signer.ImportFromPem(key.PrivateKey);
        var signature = signer.SignData(
            Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return new($"{header}.{claims}.{Url(signature)}", expires);
    }

    private static string Part(Dictionary<string, object> fields) => Url(JsonSerializer.SerializeToUtf8Bytes(fields));

    private static string Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>What the owner brings from Apple's developer site: their team, the key's id, and the key file's own text.</summary>
public sealed record AppleMusicKey(string TeamId, string KeyId, string PrivateKey)
{
    private const int IdLength = 10;

    /// <summary>What is wrong with it in words for the screen, or null when it can sign. Nothing it says quotes the key.</summary>
    public string? Problem()
    {
        if (!IsId(TeamId))
        {
            return "A Team ID is ten letters and digits.";
        }

        if (!IsId(KeyId))
        {
            return "A Key ID is ten letters and digits.";
        }

        try
        {
            using var signer = ECDsa.Create();
            signer.ImportFromPem(PrivateKey);
            return signer.KeySize == 256 ? null : NotTheKey;
        }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        {
            return NotTheKey;
        }
    }

    /// <summary>The key as typed and picked: ids in capitals with no spaces round them.</summary>
    public static AppleMusicKey From(string teamId, string keyId, string privateKey) =>
        new(teamId.Trim().ToUpperInvariant(), keyId.Trim().ToUpperInvariant(), privateKey.Trim());

    // A record prints every member, and this one holds a private key.
    public override string ToString() => nameof(AppleMusicKey);

    private const string NotTheKey = "That file isn’t a MusicKit key. It’s the one Apple named AuthKey, ending in .p8.";

    private static bool IsId(string id) => id.Length == IdLength && id.All(char.IsAsciiLetterOrDigit);
}
