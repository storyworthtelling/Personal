using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Apple takes a token only when it is signed as ES256, names the key and the team, and lasts under six months.</summary>
public class AppleDeveloperTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    // Made for each run: no key belongs in the repository, not even an invented one.
    private static (string Pem, ECDsa Public) NewKey()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), key);
    }

    private static byte[] Decode(string part)
    {
        var text = part.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '='));
    }

    [Fact]
    public void TheTokenIsSignedWithTheKeyAndNamesIt()
    {
        var (pem, key) = NewKey();

        var token = AppleDeveloperToken.Sign(new AppleMusicKey("TEAM000001", "KEYID00001", pem), Now);

        var parts = token.Value.Split('.');
        Assert.Equal(3, parts.Length);
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), Decode(parts[2]),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        using var header = JsonDocument.Parse(Decode(parts[0]));
        Assert.Equal("ES256", header.RootElement.GetProperty("alg").GetString());
        Assert.Equal("KEYID00001", header.RootElement.GetProperty("kid").GetString());
        using var claims = JsonDocument.Parse(Decode(parts[1]));
        Assert.Equal("TEAM000001", claims.RootElement.GetProperty("iss").GetString());
        Assert.Equal(token.Expires.ToUnixTimeSeconds(), claims.RootElement.GetProperty("exp").GetInt64());
        Assert.InRange(token.Expires.ToUnixTimeSeconds() - claims.RootElement.GetProperty("iat").GetInt64(), 1, 15_777_000);
        Assert.True(claims.RootElement.GetProperty("iat").GetInt64() <= Now.ToUnixTimeSeconds());
    }

    [Fact]
    public void AnotherIsSignedWellBeforeTheOldOneStopsWorking()
    {
        var token = new AppleToken("t", Now.AddDays(61));

        Assert.False(token.NeedsAnother(Now));
        Assert.True(token.NeedsAnother(Now.AddDays(2)));
        Assert.True(token.Works(Now.AddDays(60)));
        Assert.False(token.Works(Now.AddDays(61)));
    }

    [Fact]
    public void AKeyThatCantSignSaysWhatIsWrong()
    {
        var (pem, _) = NewKey();
        using var wrongCurve = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        Assert.Null(new AppleMusicKey("TEAM000001", "KEYID00001", pem).Problem());
        Assert.Contains("Team ID", new AppleMusicKey("TEAM", "KEYID00001", pem).Problem());
        Assert.Contains("Key ID", new AppleMusicKey("TEAM000001", "KEY-ID-001", pem).Problem());
        Assert.Contains(".p8", new AppleMusicKey("TEAM000001", "KEYID00001", "not a key").Problem());
        Assert.Contains(".p8", new AppleMusicKey("TEAM000001", "KEYID00001", wrongCurve.ExportPkcs8PrivateKeyPem()).Problem());
    }

    [Fact]
    public void IdsAreTidiedAndTheKeyIsNeverPrinted()
    {
        var key = AppleMusicKey.From(" team000001 ", "keyid00001\n", "\nsecret text\n");

        Assert.Equal("TEAM000001", key.TeamId);
        Assert.Equal("KEYID00001", key.KeyId);
        Assert.Equal("secret text", key.PrivateKey);
        Assert.DoesNotContain("secret", $"{key}");
    }
}
