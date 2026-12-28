using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ZoneStylesTests
{
    [Theory]
    [InlineData("heal")]
    [InlineData("earthquake")]
    [InlineData("empower")]
    [InlineData("poison")]
    [InlineData("lava")]
    public void Known_styles_are_found(string name)
    {
        var style = ZoneStyles.Get(name);

        Assert.NotNull(style);
        Assert.NotSame(ZoneStyles.Default, style);
    }

    [Fact]
    public void Lookup_ignores_case()
    {
        Assert.Same(ZoneStyles.Get("heal"), ZoneStyles.Get("HeAl"));
    }

    [Fact]
    public void An_empty_name_has_no_style()
    {
        Assert.Null(ZoneStyles.Get(""));
        Assert.Null(ZoneStyles.Get(null));
    }

    [Fact]
    public void An_unknown_name_falls_back_to_the_default()
    {
        Assert.Same(ZoneStyles.Default, ZoneStyles.Get("sparkles"));
    }

    [Fact]
    public void A_known_style_draws_with_the_packet_sprite_when_it_has_none()
    {
        var look = ZoneStyles.Resolve("heal", 815015);

        Assert.Same(ZoneStyles.Get("heal"), look.Style);
        Assert.Equal(815015, look.TileAnimation);
    }

    [Fact]
    public void An_unknown_style_draws_the_default_outline_and_keeps_the_sprite()
    {
        var look = ZoneStyles.Resolve("sparkles", 815015);

        Assert.Same(ZoneStyles.Default, look.Style);
        Assert.Equal(815015, look.TileAnimation);
    }

    [Fact]
    public void No_style_with_a_sprite_draws_only_the_sprite()
    {
        var look = ZoneStyles.Resolve("", 815015);

        Assert.Null(look.Style);
        Assert.Equal(815015, look.TileAnimation);
    }

    [Fact]
    public void No_style_and_no_sprite_draws_the_default_outline()
    {
        var look = ZoneStyles.Resolve("", 0);

        Assert.Same(ZoneStyles.Default, look.Style);
        Assert.Equal(0, look.TileAnimation);
    }
}
