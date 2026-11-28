using System;

using Goose2Client.Network.Packets;

namespace Goose2Client
{
    public class SpellInfo
    {
        public int SlotNumber { get; set; }
        public string Name { get; set; } = null!;
        public SpellTargetType TargetType { get; set; }
        public int GraphicId { get; set; }
        public int GraphicFile { get; set; }
        public TimeSpan Cooldown { get; set; }
        public bool GroundTargetable { get; set; }
        public SpellShape Shape { get; set; }
        public int ShapeSize { get; set; }
        public string ZoneStyle { get; set; } = "";

        public static SpellInfo FromPacket(SpellbookSlotPacket packet)
        {
            return new SpellInfo
            {
                SlotNumber = packet.SlotNumber,
                Name = packet.Name,
                TargetType = packet.TargetType,
                GraphicId = packet.GraphicId,
                GraphicFile = packet.GraphicFile,
                Cooldown = TimeSpan.FromMilliseconds(packet.Cooldown),
                GroundTargetable = packet.GroundTargetable,
                Shape = packet.Shape,
                ShapeSize = packet.ShapeSize,
                ZoneStyle = packet.ZoneStyle ?? "",
            };
        }
    }
}
