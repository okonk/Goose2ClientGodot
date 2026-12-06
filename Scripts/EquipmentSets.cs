using System.Collections.Generic;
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

    public static string NormalizeKey(string title, string name, string surname)
    {
        return JoinParts(
            StripEnchantSuffix(title.Trim()),
            StripEnchantSuffix(name.Trim()),
            StripEnchantSuffix(surname.Trim()));
    }

    public static string NormalizeDisplay(string title, string name, string surname)
    {
        return JoinParts(title.Trim(), name.Trim(), surname.Trim());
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
}