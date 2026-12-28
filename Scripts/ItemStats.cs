using System;
using System.Globalization;
using Godot;
using Goose2Client.Network.Packets;

using static System.Globalization.CultureInfo;

namespace Goose2Client
{
    public class ItemStats
    {
        public int SlotNumber { get; set; }
        public int GraphicId { get; set; }
        public int GraphicFile { get; set; }
        public string Title { get; set; } = null!;
        public string Name { get; set; } = null!;
        public string Surname { get; set; } = null!;
        public int StackSize { get; set; }
        public int Value { get; set; }
        public ItemFlags Flags { get; set; }
        public string Description { get; set; } = null!;
        public int MinDamage { get; set; }
        public int MaxDamage { get; set; }
        public int Delay { get; set; }
        public ItemMaterial MaterialType { get; set; }
        public int AC { get; set; }
        public int HP { get; set; }
        public int MP { get; set; }
        public int SP { get; set; }
        public int Strength { get; set; }
        public int Stamina { get; set; }
        public int Intelligence { get; set; }
        public int Dexterity { get; set; }
        public int FireResist { get; set; }
        public int WaterResist { get; set; }
        public int EarthResist { get; set; }
        public int AirResist { get; set; }
        public int SpiritResist { get; set; }
        public int MinLevel { get; set; }
        public int MaxLevel { get; set; }
        public int ClassRestrictions1 { get; set; }
        public int ClassRestrictions2 { get; set; }
        public int ClassRestrictions3 { get; set; }
        public int Access { get; set; }
        public int Gender { get; set; }
        public string SpellEffect { get; set; } = null!;
        public int SpellEffectChance { get; set; }
        public ItemSlotType SlotType { get; set; }
        public ItemUseType UseType { get; set; }
        public int NotSure { get; set; }
        public int GraphicR { get; set; }
        public int GraphicG { get; set; }
        public int GraphicB { get; set; }
        public int GraphicA { get; set; }

        public Color? TitleColor { get; set; }
        public Color? SurnameColor { get; set; }
        public int EnchantLevel { get; set; }
        public Color? SentGlowColor { get; set; }

        public Color? GlowColor => ItemNameParts.Glow(SentGlowColor, TitleColor, SurnameColor);
        public string FullName => ItemNameParts.FullName(Title, Name, Surname, EnchantLevel);

        /// <summary>Currency Value is denominated in. Null on a map object, which carries no
        /// value, and on anything an older server sent.</summary>
        public string? CurrencyName { get; set; }

        public int[] ExtraStats { get; set; } = Array.Empty<int>();

        /// <summary>Total experience (current plus sold) needed to use the item; 0 when there is
        /// no gate. Never present on a map object or on an item from an older server.</summary>
        public long MinExperience { get; set; }

        /// <summary>True when this item instance is bound (bound on pickup/equip, or by an
        /// enchant). Never set on a map object or on an item from an older server.</summary>
        public bool IsBound { get; set; }

        public static ItemStats FromPacket(InventorySlotPacket packet)
        {
            return new ItemStats
            {
                SlotNumber = packet.SlotNumber,
                GraphicId = packet.GraphicId,
                GraphicFile = packet.GraphicFile,
                Title = packet.Title,
                Name = packet.Name,
                Surname = packet.Surname,
                StackSize = packet.StackSize,
                Value = packet.Value,
                Flags = packet.Flags,
                Description = packet.Description,
                MinDamage = packet.MinDamage,
                MaxDamage = packet.MaxDamage,
                Delay = packet.Delay,
                MaterialType = packet.MaterialType,
                AC = packet.AC,
                HP = packet.HP,
                MP = packet.MP,
                SP = packet.SP,
                Strength = packet.Strength,
                Stamina = packet.Stamina,
                Intelligence = packet.Intelligence,
                Dexterity = packet.Dexterity,
                FireResist = packet.FireResist,
                WaterResist = packet.WaterResist,
                EarthResist = packet.EarthResist,
                AirResist = packet.AirResist,
                SpiritResist = packet.SpiritResist,
                MinLevel = packet.MinLevel,
                MaxLevel = packet.MaxLevel,
                ClassRestrictions1 = packet.ClassRestrictions1,
                ClassRestrictions2 = packet.ClassRestrictions2,
                ClassRestrictions3 = packet.ClassRestrictions3,
                Access = packet.Access,
                Gender = packet.Gender,
                SpellEffect = packet.SpellEffect,
                SpellEffectChance = packet.SpellEffectChance,
                SlotType = packet.SlotType,
                UseType = packet.UseType,
                NotSure = packet.NotSure,
                GraphicR = packet.GraphicR,
                GraphicG = packet.GraphicG,
                GraphicB = packet.GraphicB,
                GraphicA = packet.GraphicA,
                CurrencyName = packet.CurrencyName,
                ExtraStats = ParseExtraStats(packet.ExtraStats),
                MinExperience = packet.MinExperience,
                IsBound = packet.IsBound,
                TitleColor = ItemNameParts.ParseColor(packet.TitleColor),
                SurnameColor = ItemNameParts.ParseColor(packet.SurnameColor),
                EnchantLevel = packet.EnchantLevel,
                SentGlowColor = ItemNameParts.ParseColor(packet.GlowColor),
            };
        }

        private static int[] ParseExtraStats(string? extraStats)
        {
            if (string.IsNullOrEmpty(extraStats)) return Array.Empty<int>();

            var parts = extraStats.Split(',');
            var values = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                int.TryParse(parts[i], NumberStyles.Integer, InvariantCulture, out values[i]);

            return values;
        }

        public static ItemStats FromPacket(MapObjectPacket packet)
        {
            return new ItemStats
            {
                GraphicId = packet.GraphicId,
                GraphicFile = packet.GraphicFile,
                Title = packet.Title,
                Name = packet.Name,
                Surname = packet.Surname,
                StackSize = packet.StackSize,
                MaterialType = packet.MaterialType,
                Flags = packet.Flags,
                GraphicR = packet.GraphicR,
                GraphicG = packet.GraphicG,
                GraphicB = packet.GraphicB,
                GraphicA = packet.GraphicA,
                TitleColor = ItemNameParts.ParseColor(packet.TitleColor),
                SurnameColor = ItemNameParts.ParseColor(packet.SurnameColor),
                EnchantLevel = packet.EnchantLevel,
                SentGlowColor = ItemNameParts.ParseColor(packet.GlowColor),
            };
        }
    }
}
