using Godot;
using Goose2Client;
using Xunit;

public class ItemNamePartsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("FFF")]
    [InlineData("GGGGGG")]
    [InlineData("#FFA21A")]
    [InlineData("FFA21A0")]
    [InlineData("FFA21 ")]
    public void ParseColor_rejects_invalid_input(string? rrggbb)
    {
        Assert.Null(ItemNameParts.ParseColor(rrggbb));
    }

    [Fact]
    public void ParseColor_accepts_exactly_six_hex_digits()
    {
        var color = ItemNameParts.ParseColor("FFA21A");

        Assert.NotNull(color);
        Assert.Equal(new Color(0xFF / 255f, 0xA2 / 255f, 0x1A / 255f), color.Value);
    }

    [Fact]
    public void Glow_without_a_sent_colour_prefers_the_title_colour_then_the_surname_colour()
    {
        var title = ItemNameParts.ParseColor("FFA21A");
        var surname = ItemNameParts.ParseColor("3FD6C6");

        Assert.Equal(title, ItemNameParts.Glow(null, title, surname));
        Assert.Equal(surname, ItemNameParts.Glow(null, null, surname));
        Assert.Null(ItemNameParts.Glow(null, null, null));
    }

    [Fact]
    public void Glow_uses_the_sent_colour_over_title_and_surname()
    {
        var sent = ItemNameParts.ParseColor("3FD6C6");
        var title = ItemNameParts.ParseColor("FFA21A");

        Assert.Equal(sent, ItemNameParts.Glow(sent, title, sent));
    }

    [Fact]
    public void Segments_lists_title_name_surname_and_enchant_in_order()
    {
        var stats = new ItemStats
        {
            Title = "Warlord",
            Name = "Sword",
            Surname = "of Doom",
            EnchantLevel = 7,
            TitleColor = ItemNameParts.ParseColor("FFA21A"),
            SurnameColor = ItemNameParts.ParseColor("3FD6C6"),
        };

        var segments = ItemNameParts.Segments(stats);

        Assert.Equal(4, segments.Count);
        Assert.Equal("Warlord", segments[0].Text);
        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), segments[0].Color);
        Assert.Equal("Sword", segments[1].Text);
        Assert.Null(segments[1].Color);
        Assert.Equal("of Doom", segments[2].Text);
        Assert.Equal(ItemNameParts.ParseColor("3FD6C6"), segments[2].Color);
        Assert.Equal("+7", segments[3].Text);
        Assert.Null(segments[3].Color);
    }

    [Fact]
    public void Segments_skips_empty_parts_and_omits_the_enchant_at_level_zero()
    {
        var stats = new ItemStats
        {
            Title = "",
            Name = "Potion",
            Surname = "",
            EnchantLevel = 0,
            TitleColor = ItemNameParts.ParseColor("FFA21A"),
        };

        var segments = ItemNameParts.Segments(stats);

        Assert.Single(segments);
        Assert.Equal("Potion", segments[0].Text);
        Assert.Null(segments[0].Color);
    }

    [Fact]
    public void FullName_joins_the_segments_with_single_spaces()
    {
        Assert.Equal("Warlord Sword of Doom +7", ItemNameParts.FullName("Warlord", "Sword", "of Doom", 7));
        Assert.Equal("Sword", ItemNameParts.FullName("", "Sword", "", 0));
        Assert.Equal("Sword +3", ItemNameParts.FullName(null, "Sword", null, 3));
    }
}
