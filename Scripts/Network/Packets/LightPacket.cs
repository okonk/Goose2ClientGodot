using System;

namespace Goose2Client.Network.Packets
{
    // Wire format: LGT<loginId>,<radius>,<intensity‰>,<rgba>[,<flicker‰>] — radius 0 means no light (server: P.Light).
    // flicker is optional for older servers.
    public class LightPacket : PacketHandler
    {
        public int LoginId { get; set; }
        public int Radius { get; set; }
        public float Intensity { get; set; }
        public uint Color { get; set; }
        public float Flicker { get; set; }

        public override string Prefix { get; } = "LGT";

        public override object Parse(PacketParser p)
        {
            var packet = new LightPacket
            {
                LoginId = p.GetInt32(),
                Radius = p.GetInt32(),
                Intensity = p.GetInt32() / 1000f,
                Color = (uint)p.GetInt64(),
            };
            if (p.HasMore)
                packet.Flicker = p.GetInt32() / 1000f;
            return packet;
        }
    }
}
