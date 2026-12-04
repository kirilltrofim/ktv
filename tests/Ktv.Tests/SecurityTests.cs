using System.Security.Cryptography;
using Ktv.Core.Security;
using Microsoft.Extensions.Time.Testing;

namespace Ktv.Tests;

public class SecurityTests
{
    private static KeyRing Ring(params (string Kid, byte[] Key)[] keys) =>
        new(keys.ToDictionary(k => k.Kid, k => k.Key), keys[0].Kid);

    [Fact]
    public void Seal_roundtrip()
    {
        var sealer = new Sealer(KeyRing.Parse(null, null));
        var sealedValue = sealer.Seal("token", "{\"secret\":1}");
        Assert.DoesNotContain("secret", sealedValue);
        Assert.Equal("{\"secret\":1}", sealer.Unseal("token", sealedValue));
    }

    [Fact]
    public void Wrong_purpose_or_tampering_fails()
    {
        var sealer = new Sealer(KeyRing.Parse(null, null));
        var s = sealer.Seal("token", "payload");
        Assert.Null(sealer.Unseal("link-session", s));
        var tampered = s[..^2] + (s[^2] == 'A' ? "B" : "A") + s[^1];
        Assert.Null(sealer.Unseal("token", tampered));
        Assert.Null(sealer.Unseal("token", "junk"));
        Assert.Null(sealer.Unseal("token", "nokid.AAAA"));
        Assert.Null(sealer.Unseal("token", null));
    }

    [Fact]
    public void Key_rotation_keeps_old_tokens_valid()
    {
        var k1 = RandomNumberGenerator.GetBytes(32);
        var k2 = RandomNumberGenerator.GetBytes(32);
        var old = new Sealer(Ring(("k1", k1))).Seal("token", "v1");
        var rotated = new Sealer(Ring(("k2", k2), ("k1", k1)));
        Assert.Equal("v1", rotated.Unseal("token", old));
        Assert.StartsWith("k2.", rotated.Seal("token", "v2"));
        var dropped = new Sealer(Ring(("k2", k2)));
        Assert.Null(dropped.Unseal("token", old));
    }

    [Fact]
    public void KeyRing_parses_env_format()
    {
        var ring = KeyRing.Parse($"{KeyRing.Generate("k2")};{KeyRing.Generate("k1")}", "k1");
        Assert.Equal("k1", ring.ActiveKid);
        Assert.False(ring.IsEphemeral);
        Assert.Throws<ArgumentException>(() => KeyRing.Parse("k1:" + Convert.ToBase64String(new byte[16]), null));
    }

    [Fact]
    public void Tokens_and_link_sessions()
    {
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-04T00:00:00Z"));
        var tokens = new ReeloTokens(new Sealer(KeyRing.Parse(null, null)), time);
        var token = tokens.Issue(new Dictionary<string, string> { ["fmx"] = "{\"d\":\"dev\",\"t\":\"tok\"}" });
        Assert.Equal("{\"d\":\"dev\",\"t\":\"tok\"}", tokens.Read(token)!["fmx"]);
        Assert.Null(tokens.Read(token + "x"));

        var session = tokens.SealLink("fmx", "state", TimeSpan.FromMinutes(15));
        Assert.True(session.Length <= 512);
        Assert.Null(tokens.Read(session)); // session не годится как токен
        Assert.False(tokens.ReadLink(session)!.IsExpired);
        time.Advance(TimeSpan.FromMinutes(16));
        Assert.True(tokens.ReadLink(session)!.IsExpired);
    }

    [Theory]
    [InlineData("https://h/api/v2/post/1?user_dev_id=abc&user_dev_token=SECRET123&x=1", "https://h/api/v2/post/1?user_dev_id=abc&user_dev_token=***&x=1")]
    [InlineData("/catalog?USER_DEV_TOKEN=SECRET123", "/catalog?USER_DEV_TOKEN=***")]
    [InlineData("https://h/a?access_token=SECRET123&refresh_token=R", "https://h/a?access_token=***&refresh_token=***")]
    [InlineData("https://h/a?page=2", "https://h/a?page=2")]
    public void MaskUrl_hides_secrets(string url, string expected) => Assert.Equal(expected, SecretMasker.MaskUrl(url));

    [Fact]
    public void MaskText_hides_bearer_and_pairs()
    {
        var masked = SecretMasker.MaskText("Authorization: Bearer k1.ABCDEF_secret and user_dev_token=SECRET123");
        Assert.DoesNotContain("ABCDEF_secret", masked);
        Assert.DoesNotContain("SECRET123", masked);
    }
}
