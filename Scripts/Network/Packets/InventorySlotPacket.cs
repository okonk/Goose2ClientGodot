using System;
using System.Collections.Generic;

namespace Goose2Client.Network.Packets
{
    public class InventorySlotPacket : PacketHandler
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

        /// <summary>Name of the currency Value is denominated in ("gold", "spirit", …).
        /// Appended after GraphicA, so an older server that does not send it leaves this null.</summary>
        public string? CurrencyName { get; set; }

        /// <summary>Comma-separated item stats the client cannot otherwise show, in wire
        /// order: haste, spell damage, spell crit, melee damage, melee crit, damage
        /// reduction, then percent/flat pairs for HP, MP and SP regeneration. Percentages
        /// are basis points. Appended after the currency name, so an older server leaves
        /// this null.</summary>
        public string? ExtraStats { get; set; }

        /// <summary>Total experience (current plus sold) the item gates on. Appended after the
        /// extra stats, so an older server leaves this 0.</summary>
        public long MinExperience { get; set; }

        /// <summary>True when this item instance is bound (bound on pickup/equip, or by an
        /// enchant). Appended after MinExperience, so an older server leaves this false.</summary>
        public bool IsBound { get; set; }

        public string? TitleColor { get; set; }
        public string? SurnameColor { get; set; }
        public int EnchantLevel { get; set; }
        public string? GlowColor { get; set; }

        public override string Prefix { get; } = "SIS";

        public override object Parse(PacketParser p)
        {
            p.Delimeter = '|';

            var pkt = new InventorySlotPacket();
            ReadFieldsInto(p, pkt);
            return pkt;
        }

        protected static void ReadFieldsInto(PacketParser p, InventorySlotPacket pkt)
        {
            pkt.SlotNumber = p.GetInt32() - 1;
            pkt.GraphicId = p.GetInt32();
            pkt.GraphicFile = p.GetInt32();
            pkt.Title = p.GetString();
            pkt.Name = p.GetString();
            pkt.Surname = p.GetString();
            pkt.StackSize = p.GetInt32();
            pkt.Value = p.GetInt32();
            pkt.Flags = (ItemFlags)p.GetInt32();
            pkt.Description = p.GetString();
            pkt.MinDamage = p.GetInt32();
            pkt.MaxDamage = p.GetInt32();
            pkt.Delay = p.GetInt32();
            pkt.MaterialType = (ItemMaterial)p.GetInt32();
            pkt.AC = p.GetInt32();
            pkt.HP = p.GetInt32();
            pkt.MP = p.GetInt32();
            pkt.SP = p.GetInt32();
            pkt.Strength = p.GetInt32();
            pkt.Stamina = p.GetInt32();
            pkt.Intelligence = p.GetInt32();
            pkt.Dexterity = p.GetInt32();
            pkt.FireResist = p.GetInt32();
            pkt.WaterResist = p.GetInt32();
            pkt.EarthResist = p.GetInt32();
            pkt.AirResist = p.GetInt32();
            pkt.SpiritResist = p.GetInt32();
            pkt.MinLevel = p.GetInt32();
            pkt.MaxLevel = p.GetInt32();
            pkt.ClassRestrictions1 = p.GetInt32();
            pkt.ClassRestrictions2 = p.GetInt32();
            pkt.ClassRestrictions3 = p.GetInt32();
            pkt.Access = p.GetInt32();
            pkt.Gender = p.GetInt32();
            pkt.SpellEffect = p.GetString();
            pkt.SpellEffectChance = p.GetInt32();
            pkt.SlotType = (ItemSlotType)p.GetInt32();
            pkt.UseType = (ItemUseType)p.GetInt32();
            pkt.NotSure = p.GetInt32();
            pkt.GraphicR = p.GetInt32();
            pkt.GraphicG = p.GetInt32();
            pkt.GraphicB = p.GetInt32();
            pkt.GraphicA = p.GetInt32();
            pkt.CurrencyName = p.LengthRemaining() > 0 ? p.GetString() : null;
            pkt.ExtraStats = p.LengthRemaining() > 0 ? p.GetString() : null;
            pkt.MinExperience = p.LengthRemaining() > 0 ? p.GetInt64() : 0;
            pkt.IsBound = p.LengthRemaining() > 0 ? p.GetInt32() == 1 : false;
            pkt.TitleColor = ReadOptionalColor(p);
            pkt.SurnameColor = ReadOptionalColor(p);
            pkt.EnchantLevel = p.LengthRemaining() > 0 ? p.GetInt32() : 0;
            pkt.GlowColor = ReadOptionalColor(p);
        }

        private static string? ReadOptionalColor(PacketParser p)
        {
            if (p.LengthRemaining() == 0)
                return null;

            var token = p.GetString();
            return token.Length == 0 ? null : token;
        }
    }
}
