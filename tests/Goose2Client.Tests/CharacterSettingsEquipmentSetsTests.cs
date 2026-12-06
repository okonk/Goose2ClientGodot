using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace Goose2Client.Tests
{
    public class CharacterSettingsEquipmentSetsTests
    {
        [Fact]
        public void RoundTrip_EquipmentSets_PreservesAllFields()
        {
            var cs = new CharacterSettings
            {
                EquipmentSets = new List<EquipmentSet>
                {
                    new EquipmentSet
                    {
                        Name = "PvP Set",
                        Entries = new List<EquipmentSetEntry>
                        {
                            new EquipmentSetEntry { SlotIndex = 0, Key = "plate_helm", DisplayName = "Plate Helm", GraphicId = 12345 },
                            new EquipmentSetEntry { SlotIndex = 5, Key = "sword_of_flame", DisplayName = "Sword of Flame +3", GraphicId = -1 },
                        },
                    },
                    new EquipmentSet
                    {
                        Name = "Bossing",
                        Entries = new List<EquipmentSetEntry>
                        {
                            new EquipmentSetEntry { SlotIndex = 11, Key = "ring_of_energy", DisplayName = "Ring of Energy", GraphicId = 0 },
                            new EquipmentSetEntry { SlotIndex = 1, Key = "big_shield", DisplayName = "Big Shield", GraphicId = 999 },
                        },
                    },
                },
            };

            var json = JsonSerializer.Serialize(cs, CharacterSettings.JsonOptions);
            var back = JsonSerializer.Deserialize<CharacterSettings>(json, CharacterSettings.JsonOptions);

            Assert.Equal(2, back!.EquipmentSets.Count);

            Assert.Equal("PvP Set", back.EquipmentSets[0].Name);
            Assert.Equal(2, back.EquipmentSets[0].Entries.Count);
            Assert.Equal(0, back.EquipmentSets[0].Entries[0].SlotIndex);
            Assert.Equal("plate_helm", back.EquipmentSets[0].Entries[0].Key);
            Assert.Equal("Plate Helm", back.EquipmentSets[0].Entries[0].DisplayName);
            Assert.Equal(12345, back.EquipmentSets[0].Entries[0].GraphicId);
            Assert.Equal(5, back.EquipmentSets[0].Entries[1].SlotIndex);
            Assert.Equal("sword_of_flame", back.EquipmentSets[0].Entries[1].Key);
            Assert.Equal("Sword of Flame +3", back.EquipmentSets[0].Entries[1].DisplayName);
            Assert.Equal(-1, back.EquipmentSets[0].Entries[1].GraphicId);

            Assert.Equal("Bossing", back.EquipmentSets[1].Name);
            Assert.Equal(2, back.EquipmentSets[1].Entries.Count);
            Assert.Equal(11, back.EquipmentSets[1].Entries[0].SlotIndex);
            Assert.Equal("ring_of_energy", back.EquipmentSets[1].Entries[0].Key);
            Assert.Equal("Ring of Energy", back.EquipmentSets[1].Entries[0].DisplayName);
            Assert.Equal(0, back.EquipmentSets[1].Entries[0].GraphicId);
            Assert.Equal(1, back.EquipmentSets[1].Entries[1].SlotIndex);
            Assert.Equal("big_shield", back.EquipmentSets[1].Entries[1].Key);
            Assert.Equal("Big Shield", back.EquipmentSets[1].Entries[1].DisplayName);
            Assert.Equal(999, back.EquipmentSets[1].Entries[1].GraphicId);
        }

        [Fact]
        public void FromJson_LegacyFileWithoutEquipmentSets_ReturnsEmptyList()
        {
            const string legacyJson = """
                {
                    "Hotkeys": null,
                    "WindowSettings": null,
                    "Options": null,
                    "MountName": null
                }
                """;

            var result = CharacterSettings.FromJson(legacyJson);

            Assert.NotNull(result.EquipmentSets);
            Assert.Empty(result.EquipmentSets);
        }

        [Fact]
        public void FromJson_ExplicitNullEquipmentSets_ReturnsEmptyList()
        {
            const string json = "{\"EquipmentSets\": null}";

            var result = CharacterSettings.FromJson(json);

            Assert.NotNull(result.EquipmentSets);
            Assert.Empty(result.EquipmentSets);
        }
    }
}
