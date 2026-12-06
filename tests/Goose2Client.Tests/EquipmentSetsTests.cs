using Xunit;

namespace Goose2Client.Tests;

public class EquipmentSetsTests
{
    [Fact]
    public void NormalizeKey_TrailingEnchantSuffix_StrippedFromField()
    {
        Assert.Equal("Broad Sword", EquipmentSets.NormalizeKey("Broad", "Sword +3", ""));
        Assert.Equal("Broad Sword +3", EquipmentSets.NormalizeDisplay("Broad", "Sword +3", ""));
    }

    [Fact]
    public void NormalizeKey_SuffixOnSurnameField_StrippedPerField()
    {
        Assert.Equal("Broad Sword", EquipmentSets.NormalizeKey("Broad", "", "Sword +10"));
        Assert.Equal("Broad Sword +10", EquipmentSets.NormalizeDisplay("Broad", "", "Sword +10"));
    }

    [Fact]
    public void NormalizeKey_MidStringPlus_LeftUntouched()
    {
        Assert.Equal("Sword +3 of Ice", EquipmentSets.NormalizeKey("", "Sword +3 of Ice", ""));
        Assert.Equal("Sword +3 of Ice", EquipmentSets.NormalizeDisplay("", "Sword +3 of Ice", ""));
    }

    [Fact]
    public void Normalize_EmptyParts_DroppedAndResultTrimmed()
    {
        Assert.Equal("Broad Sword", EquipmentSets.NormalizeKey("  Broad  ", "   ", "Sword"));
        Assert.Equal("Broad Sword", EquipmentSets.NormalizeDisplay("  Broad ", "", " Sword "));
        Assert.Equal("", EquipmentSets.NormalizeKey("   ", "", "\t"));
        Assert.Equal("", EquipmentSets.NormalizeDisplay("", "", ""));
    }

    [Fact]
    public void NormalizeKey_SuffixOnlyPart_DroppedFromKeyKeptInDisplay()
    {
        Assert.Equal("Broad", EquipmentSets.NormalizeKey("Broad", "+7", ""));
        Assert.Equal("Broad +7", EquipmentSets.NormalizeDisplay("Broad", "+7", ""));
    }

    [Fact]
    public void Normalize_UnsuffixedName_RoundTripsIdentically()
    {
        Assert.Equal("Royal Shield", EquipmentSets.NormalizeKey("Royal", "Shield", ""));
        Assert.Equal("Royal Shield", EquipmentSets.NormalizeDisplay("Royal", "Shield", ""));
        Assert.Equal("Royal Shield", EquipmentSets.NormalizeKey("", "Royal Shield", ""));
        Assert.Equal("Royal Shield", EquipmentSets.NormalizeDisplay("", "Royal Shield", ""));
    }
}