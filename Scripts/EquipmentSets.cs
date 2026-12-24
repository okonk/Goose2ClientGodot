using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Goose2Client;

public sealed class EquipmentSetEntry
{
    public int SlotIndex;
    public string Key = "";
    public string DisplayName = "";
    public int GraphicId;
}

public sealed class EquipmentSet
{
    public string Name = "";
    public List<EquipmentSetEntry> Entries = new();
}

public static class EquipmentSets
{
    private static readonly Regex EnchantSuffix = new(@"\s*\+\d+\s*$");

    private const int LeftRingSlot = 11;
    private const int RightRingSlot = 12;

    public static string NormalizeKey(string title, string name, string surname)
    {
        return JoinParts(
            StripEnchantSuffix(title.Trim()),
            StripEnchantSuffix(name.Trim()),
            StripEnchantSuffix(surname.Trim()));
    }

    public static string NormalizeDisplay(string title, string name, string surname, int enchantLevel = 0)
    {
        var display = JoinParts(title.Trim(), name.Trim(), surname.Trim());
        return enchantLevel > 0
            ? (display.Length > 0 ? $"{display} +{enchantLevel}" : $"+{enchantLevel}")
            : display;
    }

    private static string StripEnchantSuffix(string part) => EnchantSuffix.Replace(part, "");

    private static string JoinParts(params string[] parts)
    {
        var kept = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part.Length > 0)
            {
                kept.Add(part);
            }
        }

        return string.Join(" ", kept);
    }

    public static ApplyPlan Plan(EquipmentSet set,
                                 IReadOnlyList<SlotSnapshot> equipped,
                                 IReadOnlyList<SlotSnapshot> inventory)
    {
        var plan = new ApplyPlan();
        var equippedConsumed = new bool[equipped.Count];
        var inventoryConsumed = new bool[inventory.Count];
        var pendingEquips = new List<ApplyCommand>();
        bool rightPendingEquip = false;
        bool leftPendingEquip = false;
        bool leftEntryUnsatisfied = false;
        bool rightClaimedLeftHole = false;

        var ordered = set.Entries
            .OrderBy(e => e.SlotIndex == RightRingSlot ? 0 : e.SlotIndex == LeftRingSlot ? 1 : 2)
            .ThenBy(e => e.SlotIndex)
            .ToList();

        foreach (var entry in ordered)
        {
            bool satisfied;
            if (entry.SlotIndex == LeftRingSlot || entry.SlotIndex == RightRingSlot)
            {
                int own = entry.SlotIndex;
                int other = own == LeftRingSlot ? RightRingSlot : LeftRingSlot;
                if (equipped[own].Key == entry.Key && !equippedConsumed[own])
                {
                    equippedConsumed[own] = true;
                    satisfied = true;
                }
                else if (equipped[other].Key == entry.Key && !equippedConsumed[other])
                {
                    equippedConsumed[other] = true;
                    satisfied = true;
                    if (entry.SlotIndex == RightRingSlot)
                    {
                        rightClaimedLeftHole = true;
                    }
                }
                else
                {
                    satisfied = false;
                }
            }
            else if (equipped[entry.SlotIndex].Key == entry.Key)
            {
                equippedConsumed[entry.SlotIndex] = true;
                satisfied = true;
            }
            else
            {
                satisfied = false;
            }

            if (entry.SlotIndex == LeftRingSlot && !satisfied)
            {
                leftEntryUnsatisfied = true;
            }

            if (!satisfied)
            {
                int found = -1;
                for (int i = 0; i < inventory.Count; i++)
                {
                    if (!inventoryConsumed[i] && inventory[i].Key == entry.Key)
                    {
                        found = i;
                        break;
                    }
                }

                if (found >= 0)
                {
                    inventoryConsumed[found] = true;
                    pendingEquips.Add(new ApplyCommand(found, ApplyCommandKind.Equip));
                    if (entry.SlotIndex == RightRingSlot)
                    {
                        rightPendingEquip = true;
                    }
                    else if (entry.SlotIndex == LeftRingSlot)
                    {
                        leftPendingEquip = true;
                    }
                }
                else
                {
                    plan.MissingNames.Add(entry.DisplayName);
                }
            }
        }

        // Workaround: the server's replace-left equip path can clobber the left ring when
        // the right ring slot is occupied, so unequip the right ring first, unless it already
        // satisfies a set entry (consumed cross-hole) and must stay worn.
        if (equipped[RightRingSlot].Key != null && !equippedConsumed[RightRingSlot] &&
            ((rightPendingEquip && (equipped[LeftRingSlot].Key != null || leftEntryUnsatisfied)) ||
             (rightClaimedLeftHole && leftPendingEquip)))
        {
            plan.Commands.Add(new ApplyCommand(RightRingSlot, ApplyCommandKind.Unequip));
        }

        var slotsInSet = new HashSet<int>(set.Entries.Count);
        foreach (var entry in set.Entries)
        {
            slotsInSet.Add(entry.SlotIndex);
        }

        for (int i = 0; i < equipped.Count; i++)
        {
            if (!slotsInSet.Contains(i) && equipped[i].Key != null && !equippedConsumed[i])
            {
                plan.Commands.Add(new ApplyCommand(i, ApplyCommandKind.Unequip));
            }
        }

        plan.Commands.AddRange(pendingEquips);
        return plan;
    }

    public static int FindIndex(List<EquipmentSet> sets, string name)
    {
        for (int i = 0; i < sets.Count; i++)
        {
            if (string.Equals(sets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public static SetSaveResult SaveOrUpdate(List<EquipmentSet> sets, string name, List<EquipmentSetEntry> entries)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 24)
        {
            return SetSaveResult.InvalidName;
        }

        if (entries.Count == 0)
        {
            return SetSaveResult.Empty;
        }

        int index = FindIndex(sets, trimmed);
        if (index >= 0)
        {
            sets[index] = new EquipmentSet { Name = trimmed, Entries = entries };
            return SetSaveResult.Replaced;
        }

        sets.Add(new EquipmentSet { Name = trimmed, Entries = entries });
        return SetSaveResult.Saved;
    }

    public static bool Delete(List<EquipmentSet> sets, string name)
    {
        int index = FindIndex(sets, name);
        if (index < 0)
        {
            return false;
        }

        sets.RemoveAt(index);
        return true;
    }
}

public enum SetSaveResult
{
    Saved,
    Replaced,
    InvalidName,
    Empty
}

public readonly record struct SlotSnapshot(int SlotIndex, string? Key, string DisplayName, int GraphicId);

public enum ApplyCommandKind
{
    Unequip,
    Equip
}

public readonly record struct ApplyCommand(int SlotIndex, ApplyCommandKind Kind);

public sealed class ApplyPlan
{
    public List<ApplyCommand> Commands = new();
    public List<string> MissingNames = new();
}
