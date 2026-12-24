using System.Collections.Generic;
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

    [Fact]
    public void NormalizeKey_SingleStringName_MatchesSplitParts()
    {
        Assert.Equal(
            EquipmentSets.NormalizeKey("", "Legendary Sword of the Bear +7", ""),
            EquipmentSets.NormalizeKey("Legendary", "Sword", "of the Bear"));
    }

    [Fact]
    public void NormalizeDisplay_SplitParts_EnchantLevel_AppendedAtEnd()
    {
        Assert.Equal("Legendary Sword of the Bear +7", EquipmentSets.NormalizeDisplay("Legendary", "Sword", "of the Bear", 7));
    }

    [Fact]
    public void Plan_MissingItem_ReportsMissingNameAndNoEquip()
    {
        var set = Set(Entry(5, "Ghost Blade", "Ghost Blade"));
        var equipped = EmptyEquipped();
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Contains("Ghost Blade", plan.MissingNames);
        Assert.Empty(plan.Commands);
    }

    [Fact]
    public void Plan_DuplicateRingKey_ConsumesWornRingEquipsOnlyOne()
    {
        var set = Set(
            Entry(11, "Twin Ring", "Twin Ring Left"),
            Entry(12, "Twin Ring", "Twin Ring Right"));
        var equipped = EmptyEquipped();
        equipped[11] = EquippedSlot(11, "Twin Ring");
        var inventory = EmptyInventory();
        inventory[4] = InventorySlot(4, "Twin Ring");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        var equip = Assert.Single(plan.Commands);
        Assert.Equal(ApplyCommandKind.Equip, equip.Kind);
        Assert.Equal(4, equip.SlotIndex);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_DuplicateRingKeyNotWorn_EquipsTwoDistinctInventorySlots()
    {
        var set = Set(
            Entry(11, "Twin Ring", "Twin Ring Left"),
            Entry(12, "Twin Ring", "Twin Ring Right"));
        var equipped = EmptyEquipped();
        var inventory = EmptyInventory();
        inventory[3] = InventorySlot(3, "Twin Ring");
        inventory[7] = InventorySlot(7, "Twin Ring");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(3, ApplyCommandKind.Equip),
                new ApplyCommand(7, ApplyCommandKind.Equip),
            },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_EquippedItemInOwnSlot_EmitsNoCommands()
    {
        var set = Set(Entry(5, "Steel Sword", "Steel Sword"));
        var equipped = EmptyEquipped();
        equipped[5] = EquippedSlot(5, "Steel Sword");
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Empty(plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_RingWornInOtherHole_SatisfiedNoCommands()
    {
        var set = Set(Entry(12, "Mystic Ring", "Mystic Ring"));
        var equipped = EmptyEquipped();
        equipped[11] = EquippedSlot(11, "Mystic Ring");
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Empty(plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_NonSetRingInRightHole_UnequipsThenEquipsBothRings()
    {
        var set = Set(
            Entry(11, "Left Ring", "Left Ring"),
            Entry(12, "Right Ring", "Right Ring"));
        var equipped = EmptyEquipped();
        equipped[12] = EquippedSlot(12, "Iron Ring");
        var inventory = EmptyInventory();
        inventory[2] = InventorySlot(2, "Right Ring");
        inventory[6] = InventorySlot(6, "Left Ring");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(12, ApplyCommandKind.Unequip),
                new ApplyCommand(2, ApplyCommandKind.Equip),
                new ApplyCommand(6, ApplyCommandKind.Equip),
            },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_BlockerMatrix_FiresOnlyWhenRightRingDisplacedAndLeftAtRisk()
    {
        ApplyPlan PlanWithRing(bool leftOccupied, bool hasLeftEntry)
        {
            var set = hasLeftEntry
                ? Set(Entry(12, "SetRight", "SetRight"), Entry(11, "SetLeft", "SetLeft"))
                : Set(Entry(12, "SetRight", "SetRight"));
            var equipped = EmptyEquipped();
            equipped[12] = EquippedSlot(12, "JunkRing");
            if (leftOccupied)
            {
                equipped[11] = EquippedSlot(11, "OtherRing");
            }
            var inventory = EmptyInventory();
            inventory[1] = InventorySlot(1, "SetRight");
            return EquipmentSets.Plan(set, equipped, inventory);
        }

        var unequipRight = new ApplyCommand(12, ApplyCommandKind.Unequip);
        var equipFromInventory = new ApplyCommand(1, ApplyCommandKind.Equip);

        Assert.Contains(unequipRight, PlanWithRing(leftOccupied: true, hasLeftEntry: false).Commands);
        Assert.Contains(unequipRight, PlanWithRing(leftOccupied: false, hasLeftEntry: true).Commands);

        var noBlocker = PlanWithRing(leftOccupied: false, hasLeftEntry: false);
        Assert.DoesNotContain(unequipRight, noBlocker.Commands);
        Assert.Contains(equipFromInventory, noBlocker.Commands);
    }

    [Fact]
    public void Plan_BothRingsEmpty_RightRingEquipsBeforeLeftRing()
    {
        var set = Set(
            Entry(11, "LeftRing", "LeftRing"),
            Entry(12, "RightRing", "RightRing"));
        var equipped = EmptyEquipped();
        var inventory = EmptyInventory();
        inventory[8] = InventorySlot(8, "RightRing");
        inventory[3] = InventorySlot(3, "LeftRing");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(8, ApplyCommandKind.Equip),
                new ApplyCommand(3, ApplyCommandKind.Equip),
            },
            plan.Commands);
    }

    [Fact]
    public void Plan_LoneLeftRingEntry_EquipsWithoutBlocker()
    {
        var set = Set(Entry(11, "LeftOnly", "LeftOnly"));
        var equipped = EmptyEquipped();
        var inventory = EmptyInventory();
        inventory[6] = InventorySlot(6, "LeftOnly");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        var equip = Assert.Single(plan.Commands);
        Assert.Equal(ApplyCommandKind.Equip, equip.Kind);
        Assert.Equal(6, equip.SlotIndex);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_CrossHoleRingClaim_BlockerFiresForPendingLeftEquip()
    {
        var set = Set(
            Entry(12, "Iron Ring", "Iron Ring"),
            Entry(11, "Gold Ring", "Gold Ring"));
        var equipped = EmptyEquipped();
        equipped[11] = EquippedSlot(11, "Iron Ring");
        equipped[12] = EquippedSlot(12, "Bronze Ring");
        var inventory = EmptyInventory();
        inventory[5] = InventorySlot(5, "Gold Ring");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(12, ApplyCommandKind.Unequip),
                new ApplyCommand(5, ApplyCommandKind.Equip),
            },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_LeftRingWornInRightHole_NotUnequippedWhenRightRingEquips()
    {
        var set = Set(
            Entry(11, "DesiredLeft", "DesiredLeft"),
            Entry(12, "DesiredRight", "DesiredRight"));
        var equipped = EmptyEquipped();
        equipped[11] = EquippedSlot(11, "JunkRing");
        equipped[12] = EquippedSlot(12, "DesiredLeft");
        var inventory = EmptyInventory();
        inventory[7] = InventorySlot(7, "DesiredRight");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.DoesNotContain(new ApplyCommand(12, ApplyCommandKind.Unequip), plan.Commands);
        Assert.Equal(
            new[] { new ApplyCommand(7, ApplyCommandKind.Equip) },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_LoneLeftRingEntry_BothHolesOccupied_UnequipsUntrackedRightThenEquips()
    {
        var set = Set(Entry(11, "Gold Ring", "Gold Ring"));
        var equipped = EmptyEquipped();
        equipped[11] = EquippedSlot(11, "Silver Ring");
        equipped[12] = EquippedSlot(12, "Bronze Ring");
        var inventory = EmptyInventory();
        inventory[9] = InventorySlot(9, "Gold Ring");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(12, ApplyCommandKind.Unequip),
                new ApplyCommand(9, ApplyCommandKind.Equip),
            },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_RightRingMissing_UnequipsUntrackedLeftRingNoEquip()
    {
        var set = Set(Entry(12, "RightGhost", "RightGhost"));
        var equipped = EmptyEquipped();
        equipped[12] = EquippedSlot(12, "JunkRing");
        equipped[11] = EquippedSlot(11, "OtherRing");
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[] { new ApplyCommand(11, ApplyCommandKind.Unequip) },
            plan.Commands);
        Assert.Contains("RightGhost", plan.MissingNames);
    }

    [Fact]
    public void Plan_SlotNotInSet_OccupiedSlotUnequipped()
    {
        var set = Set(Entry(5, "Steel Sword", "Steel Sword"));
        var equipped = EmptyEquipped();
        equipped[0] = EquippedSlot(0, "Old Helm");
        equipped[5] = EquippedSlot(5, "Steel Sword");
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[] { new ApplyCommand(0, ApplyCommandKind.Unequip) },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_SlotNotInSet_EmptySlotEmitsNoUnequip()
    {
        var set = Set(Entry(5, "Steel Sword", "Steel Sword"));
        var equipped = EmptyEquipped();
        equipped[5] = EquippedSlot(5, "Steel Sword");
        var inventory = EmptyInventory();

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Empty(plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void Plan_UnequipsEmitBeforeEquips()
    {
        var set = Set(Entry(5, "New Sword", "New Sword"));
        var equipped = EmptyEquipped();
        equipped[0] = EquippedSlot(0, "Old Helm");
        equipped[1] = EquippedSlot(1, "Old Shield");
        var inventory = EmptyInventory();
        inventory[3] = InventorySlot(3, "New Sword");

        var plan = EquipmentSets.Plan(set, equipped, inventory);

        Assert.Equal(
            new[]
            {
                new ApplyCommand(0, ApplyCommandKind.Unequip),
                new ApplyCommand(1, ApplyCommandKind.Unequip),
                new ApplyCommand(3, ApplyCommandKind.Equip),
            },
            plan.Commands);
        Assert.Empty(plan.MissingNames);
    }

    [Fact]
    public void SaveOrUpdate_ExistingNameDifferentCasing_ReplacesInPlaceKeepingNewCasing()
    {
        var kept = new EquipmentSet { Name = "Other" };
        var target = new EquipmentSet { Name = "old casing" };
        target.Entries.Add(Entry(1, "Old Item", "Old Item"));
        var sets = new List<EquipmentSet> { target, kept };
        var entries = new List<EquipmentSetEntry> { Entry(5, "New Item", "New Item") };

        var result = EquipmentSets.SaveOrUpdate(sets, "OLD CASING ", entries);

        Assert.Equal(SetSaveResult.Replaced, result);
        Assert.Equal(2, sets.Count);
        Assert.Same(kept, sets[1]);
        Assert.Equal("OLD CASING", sets[0].Name);
        Assert.Same(entries, sets[0].Entries);
    }

    [Fact]
    public void SaveOrUpdate_AbsentName_AppendsWithTrimmedName()
    {
        var sets = new List<EquipmentSet> { new EquipmentSet { Name = "Existing" } };
        var entries = new List<EquipmentSetEntry> { Entry(2, "Item", "Item") };

        var result = EquipmentSets.SaveOrUpdate(sets, "  New Set  ", entries);

        Assert.Equal(SetSaveResult.Saved, result);
        Assert.Equal(2, sets.Count);
        Assert.Equal("New Set", sets[1].Name);
        Assert.Same(entries, sets[1].Entries);
    }

    [Fact]
    public void SaveOrUpdate_EmptyOrWhitespaceName_InvalidNameAndListUnchanged()
    {
        var sets = new List<EquipmentSet> { new EquipmentSet { Name = "Existing" } };
        var entries = new List<EquipmentSetEntry> { Entry(2, "Item", "Item") };

        Assert.Equal(SetSaveResult.InvalidName, EquipmentSets.SaveOrUpdate(sets, "", entries));
        Assert.Equal(SetSaveResult.InvalidName, EquipmentSets.SaveOrUpdate(sets, "   ", entries));
        Assert.Equal("Existing", Assert.Single(sets).Name);
    }

    [Fact]
    public void SaveOrUpdate_NameOverTwentyFourChars_InvalidNameAndListUnchanged()
    {
        var sets = new List<EquipmentSet>();
        var entries = new List<EquipmentSetEntry> { Entry(2, "Item", "Item") };

        Assert.Equal(SetSaveResult.InvalidName, EquipmentSets.SaveOrUpdate(sets, "ABCDEFGHIJKLMNOPQRSTUVWXY", entries));
        Assert.Empty(sets);
    }

    [Fact]
    public void SaveOrUpdate_NameExactlyTwentyFourChars_Saved()
    {
        var sets = new List<EquipmentSet>();
        var entries = new List<EquipmentSetEntry> { Entry(2, "Item", "Item") };

        var result = EquipmentSets.SaveOrUpdate(sets, "ABCDEFGHIJKLMNOPQRSTUVWX", entries);

        Assert.Equal(SetSaveResult.Saved, result);
        Assert.Equal("ABCDEFGHIJKLMNOPQRSTUVWX", sets[0].Name);
    }

    [Fact]
    public void SaveOrUpdate_EmptyEntries_EmptyAndListUnchanged()
    {
        var sets = new List<EquipmentSet> { new EquipmentSet { Name = "Existing" } };

        var result = EquipmentSets.SaveOrUpdate(sets, "Valid Name", new List<EquipmentSetEntry>());

        Assert.Equal(SetSaveResult.Empty, result);
        Assert.Equal("Existing", Assert.Single(sets).Name);
    }

    [Fact]
    public void SaveOrUpdate_InvalidNameWithEmptyEntries_InvalidNameWins()
    {
        var sets = new List<EquipmentSet>();

        Assert.Equal(SetSaveResult.InvalidName, EquipmentSets.SaveOrUpdate(sets, "", new List<EquipmentSetEntry>()));
        Assert.Empty(sets);
    }

    [Fact]
    public void FindIndex_IgnoresCaseAndReturnsMinusOneWhenAbsent()
    {
        var sets = new List<EquipmentSet>
        {
            new EquipmentSet { Name = "First" },
            new EquipmentSet { Name = "Second" }
        };

        Assert.Equal(-1, EquipmentSets.FindIndex(sets, "Missing"));
        Assert.Equal(1, EquipmentSets.FindIndex(sets, "SECOND"));
    }

    [Fact]
    public void Delete_RemovesCaseInsensitiveMatchAndReturnsFalseWhenAbsent()
    {
        var kept = new EquipmentSet { Name = "Keep" };
        var target = new EquipmentSet { Name = "Drop" };
        var sets = new List<EquipmentSet> { kept, target };

        Assert.True(EquipmentSets.Delete(sets, "dROP"));
        Assert.Same(kept, Assert.Single(sets));

        Assert.False(EquipmentSets.Delete(sets, "dROP"));
        Assert.Same(kept, Assert.Single(sets));
    }

    private static SlotSnapshot EquippedSlot(int slot, string? key) => new(slot, key, key ?? "", 0);

    private static SlotSnapshot InventorySlot(int slot, string key) => new(slot, key, key, 0);

    private static List<SlotSnapshot> EmptyEquipped()
    {
        var slots = new List<SlotSnapshot>();
        for (int i = 0; i < 15; i++)
        {
            slots.Add(new SlotSnapshot(i, null, "", 0));
        }
        return slots;
    }

    private static List<SlotSnapshot> EmptyInventory()
    {
        var slots = new List<SlotSnapshot>();
        for (int i = 0; i < 30; i++)
        {
            slots.Add(new SlotSnapshot(i, null, "", 0));
        }
        return slots;
    }

    private static EquipmentSetEntry Entry(int slot, string key, string display) =>
        new EquipmentSetEntry { SlotIndex = slot, Key = key, DisplayName = display };

    private static EquipmentSet Set(params EquipmentSetEntry[] entries)
    {
        var set = new EquipmentSet { Name = "Test" };
        set.Entries.AddRange(entries);
        return set;
    }
}
