using Ktv.Core.Ids;

namespace Ktv.Tests;

public class KtvIdTests
{
    [Fact]
    public void Compose_and_parse_roundtrip()
    {
        var id = KtvId.Compose("fmx", "12345");
        Assert.Equal("fmx.12345", id);
        Assert.True(KtvId.TryParse(id, out var key, out var local));
        Assert.Equal("fmx", key);
        Assert.Equal("12345", local);
    }

    [Fact]
    public void Local_id_may_contain_dots()
    {
        Assert.True(KtvId.TryParse("demo.film.1", out var key, out var local));
        Assert.Equal(("demo", "film.1"), (key, local));
    }

    [Theory]
    [InlineData("fmx:12345")] // двоеточие запрещено контрактом Reelo
    [InlineData("fmx.")]
    [InlineData(".123")]
    [InlineData("FMX.1")]
    [InlineData("fmx.12 3")]
    [InlineData("")]
    public void Rejects_invalid_ids(string id) => Assert.False(KtvId.TryParse(id, out _, out _));

    [Fact]
    public void Compose_rejects_too_long_and_colon()
    {
        Assert.Throws<ArgumentException>(() => KtvId.Compose("fmx", new string('1', 64)));
        Assert.Throws<ArgumentException>(() => KtvId.Compose("fmx", "a:b"));
        Assert.Throws<ArgumentException>(() => KtvId.Compose("Fmx", "1"));
    }
}
