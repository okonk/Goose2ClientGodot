using System.Linq;
using Goose2Client;
using Goose2Client.Network;
using Goose2Client.Network.Packets;
using Xunit;

public class ItemStatsTests
{
    /// <summary>An SIS body: 43 fields, slot number first, everything else zeroed. The fields
    /// the server appends after GraphicA (currency name, extra stats, minimum experience,
    /// bound flag) go in <paramref name="trailing"/>.</summary>
    private static string InventorySlotBody(params string[] trailing)
    {
        var fields = Enumerable.Repeat("0", 43).ToArray();
        fields[0] = "1";
        return string.Join("|", fields.Concat(trailing));
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_currency_name()
    {
        var body = InventorySlotBody("spirit");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal("spirit", p.CurrencyName);
        Assert.Equal(0, p.GraphicA);
    }

    /// <summary>A server that predates the field must still parse, with every earlier field
    /// landing where it always did.</summary>
    [Fact]
    public void InventorySlot_without_a_currency_name_still_parses()
    {
        var body = InventorySlotBody();

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Null(p.CurrencyName);
        Assert.Equal(0, p.SlotNumber);
        Assert.Equal(0, p.GraphicA);
    }

    [Fact]
    public void VendorSlot_reads_the_trailing_currency_name()
    {
        var body = InventorySlotBody("credits");

        var p = (VendorSlotPacket)new VendorSlotPacket().Parse(new PacketParser("SVS" + body, "SVS"));

        Assert.Equal("credits", p.CurrencyName);
    }

    [Fact]
    public void FromPacket_copies_the_currency_name()
    {
        var s = ItemStats.FromPacket(new InventorySlotPacket { CurrencyName = "spirit" });

        Assert.Equal("spirit", s.CurrencyName);
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_extra_stats()
    {
        var body = InventorySlotBody("gold", "400");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal("gold", p.CurrencyName);
        Assert.Equal("400", p.ExtraStats);
    }

    [Fact]
    public void InventorySlot_without_extra_stats_parses()
    {
        var body = InventorySlotBody();

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Null(p.ExtraStats);
        Assert.Null(p.CurrencyName);
        Assert.Equal(0, p.SlotNumber);
        Assert.Equal(0, p.GraphicA);
    }

    [Fact]
    public void VendorSlot_reads_the_trailing_extra_stats()
    {
        var body = InventorySlotBody("credits", "120,30");

        var p = (VendorSlotPacket)new VendorSlotPacket().Parse(new PacketParser("SVS" + body, "SVS"));

        Assert.Equal("credits", p.CurrencyName);
        Assert.Equal("120,30", p.ExtraStats);
    }

    [Fact]
    public void FromPacket_copies_extra_stats()
    {
        var s = ItemStats.FromPacket(new InventorySlotPacket { ExtraStats = "0,800" });

        Assert.Equal(new[] { 0, 800 }, s.ExtraStats);
    }

    [Fact]
    public void FromPacket_ignores_entries_beyond_the_known_stats()
    {
        var entries = Enumerable.Range(0, 16).Select(i => i.ToString());
        var s = ItemStats.FromPacket(new InventorySlotPacket { ExtraStats = string.Join(",", entries) });

        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 }, s.ExtraStats);
    }

    [Fact]
    public void FromPacket_treats_malformed_entries_as_zero()
    {
        var s = ItemStats.FromPacket(new InventorySlotPacket { ExtraStats = "400,x" });

        Assert.Equal(new[] { 400, 0 }, s.ExtraStats);
    }

    [Fact]
    public void FromPacket_copies_extra_stats_from_a_vendor_slot_through_the_base_reference()
    {
        var body = InventorySlotBody("credits", "55,70");
        var v = (VendorSlotPacket)new VendorSlotPacket().Parse(new PacketParser("SVS" + body, "SVS"));

        var s = ItemStats.FromPacket((InventorySlotPacket)v);

        Assert.Equal(new[] { 55, 70 }, s.ExtraStats);
    }

    [Fact]
    public void FromPacket_copies_core_fields()
    {
        var p = new InventorySlotPacket { SlotNumber = 5, GraphicId = 101, GraphicFile = 7,
            Name = "Sword", StackSize = 3, MaxDamage = 10, UseType = ItemUseType.Weapon };
        var s = ItemStats.FromPacket(p);
        Assert.Equal(5, s.SlotNumber);
        Assert.Equal(101, s.GraphicId);
        Assert.Equal("Sword", s.Name);
        Assert.Equal(3, s.StackSize);
        Assert.Equal(ItemUseType.Weapon, s.UseType);
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_min_experience()
    {
        var body = InventorySlotBody("gold", "400", "20000000");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal(20_000_000, p.MinExperience);
    }

    /// <summary>The server trims the extra-stats list to nothing when every stat is zero, so the
    /// empty field must not shift the experience that follows it.</summary>
    [Fact]
    public void InventorySlot_reads_min_experience_after_an_empty_extra_stats_field()
    {
        var body = InventorySlotBody("gold", "", "1500");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal("gold", p.CurrencyName);
        Assert.Equal("", p.ExtraStats);
        Assert.Equal(1500, p.MinExperience);
    }

    [Fact]
    public void InventorySlot_without_a_min_experience_reports_none()
    {
        var body = InventorySlotBody("gold", "400");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal(0, p.MinExperience);
    }

    [Fact]
    public void VendorSlot_reads_the_trailing_min_experience()
    {
        var body = InventorySlotBody("credits", "", "2000000000");

        var p = (VendorSlotPacket)new VendorSlotPacket().Parse(new PacketParser("SVS" + body, "SVS"));

        Assert.Equal(2_000_000_000, p.MinExperience);
    }

    [Fact]
    public void BankSlot_reads_the_trailing_fields()
    {
        var body = InventorySlotBody("gold", "400", "20000000");

        var p = (BankSlotPacket)new BankSlotPacket().Parse(new PacketParser("SBS" + body, "SBS"));

        Assert.Equal("gold", p.CurrencyName);
        Assert.Equal("400", p.ExtraStats);
        Assert.Equal(20_000_000, p.MinExperience);
    }

    [Fact]
    public void CombineBagSlot_reads_the_trailing_fields()
    {
        var body = InventorySlotBody("gold", "", "1500");

        var p = (CombineBagSlotPacket)new CombineBagSlotPacket().Parse(new PacketParser("SCS" + body, "SCS"));

        Assert.Equal("gold", p.CurrencyName);
        Assert.Equal(1500, p.MinExperience);
    }

    [Fact]
    public void FromPacket_copies_the_min_experience()
    {
        var s = ItemStats.FromPacket(new InventorySlotPacket { MinExperience = 20_000_000 });

        Assert.Equal(20_000_000, s.MinExperience);
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_bound_flag()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "1");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.True(p.IsBound);
    }

    [Fact]
    public void InventorySlot_without_a_bound_flag_reports_unbound()
    {
        var body = InventorySlotBody("gold", "400", "20000000");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.False(p.IsBound);
        Assert.Equal(20_000_000, p.MinExperience);
    }

    [Fact]
    public void BankSlot_reads_the_trailing_bound_flag()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "1");

        var p = (BankSlotPacket)new BankSlotPacket().Parse(new PacketParser("SBS" + body, "SBS"));

        Assert.True(p.IsBound);
    }

    [Fact]
    public void CombineBagSlot_reads_the_trailing_bound_flag()
    {
        var body = InventorySlotBody("gold", "", "1500", "1");

        var p = (CombineBagSlotPacket)new CombineBagSlotPacket().Parse(new PacketParser("SCS" + body, "SCS"));

        Assert.True(p.IsBound);
    }

    [Fact]
    public void FromPacket_copies_the_bound_flag()
    {
        var s = ItemStats.FromPacket(new InventorySlotPacket { IsBound = true });

        Assert.True(s.IsBound);
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_name_parts()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "0", "", "3FD6C6", "3");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.False(p.IsBound);
        Assert.Null(p.TitleColor);
        Assert.Equal("3FD6C6", p.SurnameColor);
        Assert.Equal(3, p.EnchantLevel);
    }

    [Fact]
    public void CombineBagSlot_reads_the_trailing_name_parts()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "0", "", "3FD6C6", "3");

        var p = (CombineBagSlotPacket)new CombineBagSlotPacket().Parse(new PacketParser("SCS" + body, "SCS"));

        Assert.False(p.IsBound);
        Assert.Null(p.TitleColor);
        Assert.Equal("3FD6C6", p.SurnameColor);
        Assert.Equal(3, p.EnchantLevel);
    }

    [Fact]
    public void CombineBagSlot_reads_a_set_title_colour()
    {
        var body = InventorySlotBody("gold", "", "1500", "1", "FFA21A", "3FD6C6", "5");

        var p = (CombineBagSlotPacket)new CombineBagSlotPacket().Parse(new PacketParser("SCS" + body, "SCS"));

        Assert.True(p.IsBound);
        Assert.Equal("FFA21A", p.TitleColor);
        Assert.Equal("3FD6C6", p.SurnameColor);
        Assert.Equal(5, p.EnchantLevel);
    }

    [Fact]
    public void CombineBagSlot_reads_the_trailing_glow_colour()
    {
        var body = InventorySlotBody("gold", "", "1500", "1", "4AA3FF", "FFA21A", "5", "FFA21A");

        var p = (CombineBagSlotPacket)new CombineBagSlotPacket().Parse(new PacketParser("SCS" + body, "SCS"));

        Assert.Equal("FFA21A", p.GlowColor);
        Assert.Equal(5, p.EnchantLevel);
    }

    [Fact]
    public void InventorySlot_reads_the_trailing_glow_colour()
    {
        var body = InventorySlotBody("gold", "", "1500", "1", "4AA3FF", "FFA21A", "5", "FFA21A");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal("FFA21A", p.GlowColor);
    }

    [Fact]
    public void Stats_use_the_sent_glow_colour_over_the_title_colour()
    {
        var body = InventorySlotBody("gold", "", "1500", "1", "4AA3FF", "FFA21A", "5", "FFA21A");
        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), ItemStats.FromPacket(p).GlowColor);
    }

    [Fact]
    public void Stats_from_an_older_server_glow_in_the_title_colour()
    {
        var body = InventorySlotBody("gold", "", "1500", "1", "4AA3FF", "FFA21A", "5");
        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.Equal(ItemNameParts.ParseColor("4AA3FF"), ItemStats.FromPacket(p).GlowColor);
    }

    [Fact]
    public void Map_object_stats_use_the_sent_glow_colour()
    {
        var p = (MapObjectPacket)new MapObjectPacket().Parse(new PacketParser("DOB10,0,0,0,5,6,,Sword,,1,0,0,0,*,4AA3FF,FFA21A,7,FFA21A", "DOB"));

        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), ItemStats.FromPacket(p).GlowColor);
    }

    /// <summary>A server that stops at the bound flag must still parse, with the new fields
    /// left at their defaults.</summary>
    [Fact]
    public void InventorySlot_ending_at_the_bound_flag_still_parses()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "1");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.True(p.IsBound);
        Assert.Null(p.TitleColor);
        Assert.Null(p.SurnameColor);
        Assert.Equal(0, p.EnchantLevel);
    }

    [Fact]
    public void InventorySlot_tail_truncated_after_the_title_colour_still_parses()
    {
        var body = InventorySlotBody("gold", "400", "20000000", "1", "FFA21A");

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));

        Assert.True(p.IsBound);
        Assert.Equal("FFA21A", p.TitleColor);
        Assert.Null(p.SurnameColor);
        Assert.Equal(0, p.EnchantLevel);
    }

    /// <summary>A custom item: both name parts empty, but the title colour still glows.</summary>
    [Fact]
    public void FromPacket_empty_names_with_a_title_colour_give_a_glow_and_one_uncoloured_segment()
    {
        var fields = Enumerable.Repeat("0", 43).ToArray();
        fields[0] = "1";
        fields[3] = "";
        fields[4] = "Custom";
        fields[5] = "";
        var body = string.Join("|", fields.Concat(new[] { "gold", "", "1500", "1", "FFA21A", "", "0" }));

        var p = (InventorySlotPacket)new InventorySlotPacket().Parse(new PacketParser("SIS" + body, "SIS"));
        var s = ItemStats.FromPacket(p);

        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), s.GlowColor);
        var segments = ItemNameParts.Segments(s);
        Assert.Single(segments);
        Assert.Equal("Custom", segments[0].Text);
        Assert.Null(segments[0].Color);
    }

    [Fact]
    public void FromPacket_copies_the_name_part_fields()
    {
        var p = new InventorySlotPacket
        {
            Title = "Warlord",
            Name = "Sword",
            Surname = "of Doom",
            TitleColor = "FFA21A",
            SurnameColor = "3FD6C6",
            EnchantLevel = 7,
        };
        var s = ItemStats.FromPacket(p);

        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), s.TitleColor);
        Assert.Equal(ItemNameParts.ParseColor("3FD6C6"), s.SurnameColor);
        Assert.Equal(7, s.EnchantLevel);
        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), s.GlowColor);
        Assert.Equal("Warlord Sword of Doom +7", s.FullName);
    }

    [Fact]
    public void FromPacket_copies_the_name_part_fields_from_a_map_object()
    {
        var s = ItemStats.FromPacket(new MapObjectPacket
        {
            Name = "Sword",
            TitleColor = "FFA21A",
            SurnameColor = "",
            EnchantLevel = 2,
        });

        Assert.Equal(ItemNameParts.ParseColor("FFA21A"), s.TitleColor);
        Assert.Null(s.SurnameColor);
        Assert.Equal(2, s.EnchantLevel);
        Assert.Equal("Sword +2", s.FullName);
    }
}
